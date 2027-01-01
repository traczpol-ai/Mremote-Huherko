using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Security
{
    /// <summary>
    /// The passwords kept in the options: the SQL server's, the update proxy's and the default
    /// credentials'. They used to be encrypted with <see cref="LegacyRijndaelCryptographyProvider"/>
    /// under <see cref="Runtime.EncryptionKey"/>, which is always the public default key, so
    /// anyone who could read user.config could decrypt them. Installed builds now protect them
    /// with DPAPI for the current Windows user, which suits user.config, kept per user and per
    /// machine anyway. The old form is still read: values saved by an earlier version, and the
    /// ones an administrator put in the registry before it could take them protected with DPAPI
    /// for the machine. The settings of portable builds travel with the executable to other machines
    /// and users, so there the master password of the connection list protects them, see
    /// <see cref="OptionPasswordKeys"/>. As long as no list is open, a new password is only kept in memory.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class OptionPasswords
    {
        private const string DpapiPrefix = "dpapi:";

        /// <summary>Ties a protected value to this use, so DPAPI data made for anything else does not open here.</summary>
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("mRemoteNG option password");

        private const string ComputerDpapiPrefix = "dpapi-machine:";

        /// <summary>
        /// The same for a password in the registry. The script in the documentation of the registry
        /// settings passes these bytes too, so changing them breaks the values made with it.
        /// </summary>
        private static readonly byte[] RegistryEntropy = Encoding.UTF8.GetBytes("mRemoteNG registry password");

        /// <summary>The registry values already reported in this session, so each is reported once.</summary>
        private static readonly HashSet<string> ReportedRegistryValues = new(StringComparer.Ordinal);

        private const string KeyPrefix = "master:";

        /// <summary>Stands for a password that is only in memory. In a later session it reads as none.</summary>
        private const string SessionPrefix = "session:";

        private static readonly Lock Gate = new();

        /// <summary>The passwords of stored values that cannot be read, or not yet.</summary>
        private static readonly Dictionary<string, string> InMemory = new(StringComparer.Ordinal);

        // Of the open list. The keys are only derived from it when a password is there to be protected.
        private static SecureString? _masterPassword;

        /// <summary>Replaced by tests.</summary>
        internal static Func<bool> IsPortable { get; set; } = () => Runtime.IsPortableEdition;

        internal static OptionPasswordKeys Keys { get; set; } = NewKeys();

        internal static OptionPasswordKeys NewKeys() => new(
            () => Properties.OptionsSecurityPage.Default.OptionPasswordKeys,
            value =>
            {
                Properties.OptionsSecurityPage.Default.OptionPasswordKeys = value;
                Properties.OptionsSecurityPage.Default.Save();
            });

        /// <summary>As when the program starts, for tests.</summary>
        internal static void ForgetSession()
        {
            lock (Gate)
            {
                InMemory.Clear();
                _masterPassword = null;
                Keys = NewKeys();
            }
        }

        public static string Protect(string plainText) => Protect(plainText, IsPortable());

        /// <param name="stored">
        /// What the options hold now. If it cannot be read yet, a page shows no password, and saving that page must not delete it.
        /// </param>
        public static string Protect(string plainText, string stored) =>
            string.IsNullOrEmpty(plainText) && IsLocked(stored) ? stored : Protect(plainText);

        internal static string Protect(string plainText, bool portable)
        {
            if (string.IsNullOrEmpty(plainText)) return "";
            if (portable) return WithKey(plainText);

            try
            {
                byte[] protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.CurrentUser);
                return DpapiPrefix + Convert.ToBase64String(protectedBytes);
            }
            catch (CryptographicException)
            {
                // DPAPI is not available in every logon session (a key-based SSH session, for one).
                // Saving the options must not fail on that: the old form, as before.
                return OldForm(plainText);
            }
        }

        private static string WithKey(string plainText)
        {
            lock (Gate)
            {
                if (!Keys.IsOpen && _masterPassword != null)
                    Keys.Attach(_masterPassword.ConvertToUnsecureString());
                if (Keys.IsOpen) return KeyPrefix + Keys.Protect(plainText);

                string token = SessionPrefix + Guid.NewGuid().ToString("N");
                InMemory[token] = plainText;
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.OptionPasswordOnlyInMemory);
                return token;
            }
        }

        /// <summary>Whether the value holds a password that only the master password of another list, or of one not yet open, can open.</summary>
        public static bool IsLocked(string stored)
        {
            if (stored?.StartsWith(KeyPrefix, StringComparison.Ordinal) != true) return false;
            lock (Gate)
                return !InMemory.ContainsKey(stored) && !Keys.CanOpen(stored[KeyPrefix.Length..]);
        }

        /// <summary>For a password that is needed to open the list: tries its master password.</summary>
        internal static bool Unlock(string stored, SecureString masterPassword)
        {
            lock (Gate)
                Keys.Open(masterPassword.ConvertToUnsecureString());
            return !IsLocked(stored);
        }

        /// <summary>The user typed the password, because the stored one cannot be read.</summary>
        internal static void UseInThisSession(string stored, string plainText)
        {
            lock (Gate)
                InMemory[stored] = plainText;
        }

        /// <summary>
        /// A list was opened. Its master password protects the passwords in the options from now on, also those that were
        /// stored under the public key or are only in memory. Never throws.
        /// </summary>
        internal static void UseMasterPassword(SecureString masterPassword, MessageCollector messageCollector)
        {
            if (!IsPortable()) return;

            try
            {
                lock (Gate)
                {
                    // A shared list is loaded again after each change of another user. The derivation of the key is slow on purpose.
                    bool isKnown = Keys.IsOpen && _masterPassword?.ConvertToUnsecureString() == masterPassword.ConvertToUnsecureString();
                    SecureString? former = _masterPassword;
                    _masterPassword = masterPassword.Copy();
                    if (!isKnown && Keys.IsEmpty && StoredPasswords().All(stored => string.IsNullOrEmpty((string)stored.Settings[stored.Name]))) return;
                    if (!isKnown)
                    {
                        Keys.Attach(masterPassword.ConvertToUnsecureString());
                        // The other list that was open in this session gets the keys of this one too.
                        if (former != null) Keys.Attach(former.ConvertToUnsecureString());
                    }
                }

                bool isLocked = false;
                foreach ((ApplicationSettingsBase settings, string name) in StoredPasswords())
                {
                    string stored = (string)settings[name];
                    SaveIfChanged(settings, name, MoveToKey(stored));
                    isLocked |= IsLocked(stored);
                }

                if (isLocked) messageCollector.AddMessage(MessageClass.WarningMsg, Language.OptionPasswordsOfAnotherList);
            }
            catch (Exception ex)
            {
                messageCollector.AddExceptionMessage("Protecting the passwords kept in the options failed", ex);
            }
        }

        /// <summary>The master password of the open list is changed.</summary>
        internal static void ChangeMasterPassword(SecureString former, SecureString masterPassword)
        {
            if (!IsPortable()) return;
            lock (Gate)
            {
                if (!Keys.IsEmpty) Keys.Replace(former.ConvertToUnsecureString(), masterPassword.ConvertToUnsecureString());
                _masterPassword = masterPassword.Copy();
            }
        }

        private static string MoveToKey(string stored)
        {
            // Protected for a Windows user or a computer, for example by an administrator, or under a key already
            if (string.IsNullOrEmpty(stored) || IsProtected(stored) || IsProtectedForAComputer(stored) || IsLocked(stored)) return stored;
            lock (Gate)
                if (stored.StartsWith(KeyPrefix, StringComparison.Ordinal) && !InMemory.ContainsKey(stored)) return stored;

            try
            {
                return Protect(Unprotect(stored), portable: true);
            }
            catch (EncryptionException)
            {
                // Not readable as the old form either: left for whoever reads it to report.
                return stored;
            }
        }

        private static (ApplicationSettingsBase Settings, string Name)[] StoredPasswords() =>
        [
            (Properties.OptionsDBsPage.Default, nameof(Properties.OptionsDBsPage.SQLPass)),
            (Properties.OptionsUpdatesPage.Default, nameof(Properties.OptionsUpdatesPage.UpdateProxyAuthPass)),
            (Properties.OptionsCredentialsPage.Default, nameof(Properties.OptionsCredentialsPage.DefaultPassword))
        ];

        private static string OldForm(string plainText) =>
            new LegacyRijndaelCryptographyProvider().Encrypt(plainText, Runtime.EncryptionKey);

        /// <summary>
        /// The password in clear. A value protected for another user, on another machine or by a list that is not
        /// open reads as no password at all; a value in the old form that cannot be decrypted throws, as before.
        /// </summary>
        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return "";
            lock (Gate)
            {
                if (InMemory.TryGetValue(stored, out string? typed)) return typed;
                if (stored.StartsWith(KeyPrefix, StringComparison.Ordinal)) return Keys.Unprotect(stored[KeyPrefix.Length..]) ?? "";
                if (stored.StartsWith(SessionPrefix, StringComparison.Ordinal)) return "";
            }

            if (IsProtectedForAComputer(stored))
                return UnprotectDpapi(stored.Substring(ComputerDpapiPrefix.Length), RegistryEntropy, DataProtectionScope.LocalMachine);
            if (!IsProtected(stored)) return new LegacyRijndaelCryptographyProvider().Decrypt(stored, Runtime.EncryptionKey);

            return UnprotectDpapi(stored.Substring(DpapiPrefix.Length), Entropy, DataProtectionScope.CurrentUser);
        }

        private static string UnprotectDpapi(string base64, byte[] entropy, DataProtectionScope scope)
        {
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(base64), entropy, scope));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return "";
            }
        }

        internal static bool IsProtected(string stored) => stored.StartsWith(DpapiPrefix, StringComparison.Ordinal);

        internal static bool IsProtectedForAComputer(string stored) => stored.StartsWith(ComputerDpapiPrefix, StringComparison.Ordinal);

        /// <summary>
        /// A password for the registry settings of this computer, protected with DPAPI for the
        /// machine: any user of this computer can read it, but the value copied to another
        /// computer, in a registry export for one, does not open there. The default key of the old
        /// form is public, so that form protected nothing.
        /// </summary>
        public static string ProtectForThisComputer(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return "";

            byte[] protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), RegistryEntropy, DataProtectionScope.LocalMachine);
            return ComputerDpapiPrefix + Convert.ToBase64String(protectedBytes);
        }

        /// <summary>
        /// The form a password set in the registry is kept in the options, or null when it cannot
        /// be used: a value protected on another computer, or one that is not encrypted at all, as
        /// plain-text passwords never were taken. A value in the old form is still taken, with a
        /// warning, so the policies already deployed keep working until they are generated again.
        /// </summary>
        public static string FromRegistry(string stored, string valueName, MessageCollector messageCollector)
        {
            if (string.IsNullOrEmpty(stored)) return null;

            if (IsProtectedForAComputer(stored))
            {
                if (Unprotect(stored) != "") return stored;

                ReportOnce(messageCollector, valueName, string.Format(Language.RegistryPasswordOtherComputer, valueName));
                return null;
            }

            if (!HasTheLegacyForm(stored)) return null;

            try
            {
                new LegacyRijndaelCryptographyProvider().Decrypt(stored, Runtime.EncryptionKey);
            }
            catch (EncryptionException)
            {
                return null;
            }

            ReportOnce(messageCollector, valueName, string.Format(Language.RegistryPasswordOldForm, valueName));
            return stored;
        }

        /// <summary>
        /// The old form is the base64 of a 16-byte IV followed by whole AES blocks. Base64 decoding
        /// skips spaces, so without this check a short value typed in clear can decode, and decrypt
        /// to nothing, as if it were one.
        /// </summary>
        private static bool HasTheLegacyForm(string stored)
        {
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(stored);
            }
            catch (FormatException)
            {
                return false;
            }

            return bytes.Length >= 32 && bytes.Length % 16 == 0;
        }

        private static void ReportOnce(MessageCollector messageCollector, string valueName, string message)
        {
            lock (ReportedRegistryValues)
            {
                if (!ReportedRegistryValues.Add(valueName)) return;
            }

            messageCollector.AddMessage(MessageClass.WarningMsg, message);
        }

        internal static void ForgetReportedRegistryValues()
        {
            lock (ReportedRegistryValues)
                ReportedRegistryValues.Clear();
        }

        /// <summary>
        /// Moves the passwords an earlier version saved in the old form over to DPAPI, and saves
        /// them. Where DPAPI is not available they stay in the old form, and the move is tried again
        /// at the next start. A value the registry sets is put back later in the start, in the old
        /// form the registry holds it in. Never throws: any other failure is reported, and the
        /// passwords stay readable.
        /// </summary>
        public static void ProtectStoredPasswords(MessageCollector messageCollector)
        {
            // There, this waits for the master password.
            if (IsPortable()) return;

            try
            {
                foreach ((ApplicationSettingsBase settings, string name) in StoredPasswords())
                    SaveIfChanged(settings, name, Reprotect((string)settings[name]));
            }
            catch (Exception ex)
            {
                messageCollector.AddExceptionMessage("Protecting the passwords kept in the options failed", ex);
            }
        }

        /// <summary>The DPAPI form of a value in the old form; anything else as it is.</summary>
        internal static string Reprotect(string stored)
        {
            // A value protected for this computer comes from the registry, which keeps setting it.
            if (string.IsNullOrEmpty(stored) || IsProtected(stored) || IsProtectedForAComputer(stored)) return stored;

            try
            {
                // Where DPAPI is not available the value stays as it is, rather than saved anew in the old form.
                string moved = Protect(Unprotect(stored), portable: false);
                return IsProtected(moved) ? moved : stored;
            }
            catch (EncryptionException)
            {
                // Not readable as the old form either: left for whoever reads it to report.
                return stored;
            }
        }

        private static void SaveIfChanged(ApplicationSettingsBase settings, string name, string value)
        {
            if ((string)settings[name] == value) return;
            settings[name] = value;
            settings.Save();
        }
    }
}
