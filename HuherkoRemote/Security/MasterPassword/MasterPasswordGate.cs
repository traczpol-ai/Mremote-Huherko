using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Config.Settings.Registry;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Dialogs;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>
    /// Sees to it that every connection list has a master password, that it is asked for whenever a list is opened, and that nothing
    /// is saved under the default key, which is public. Windows Hello can take the place of typing it on this computer.
    /// <para>
    /// The connections of a user profile are encrypted with the password of the profile, which is asked for before. They need no
    /// other one.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class MasterPasswordGate(IMasterPasswordWindows windows, HelloUnlock hello, Func<bool> isDpapiEnforced)
    {
        // The lists that could not get a master password. Without this, every reload of a shared list would ask again.
        private readonly HashSet<string> _withoutPassword = [];

        public HelloUnlock Hello { get; } = hello;

        /// <summary>The one the application starts with.</summary>
        public static MasterPasswordGate ForApplication() => new(new MasterPasswordWindows(),
            new HelloUnlock(new WindowsHello(), Path.Combine(SettingsFileInfo.SettingsPath, "windows-hello.json")), () => OptRegistrySecurityPage.IsDpapiEnforced);

        /// <param name="known">The master password of the same list if it is open already, or null.</param>
        public MasterPasswordRequest Request(ConnectionListIdentity list, SecureString known) =>
            new(windows, OptionsSecurityPage.Default.UseWindowsHello ? Hello : null, list, known);

        /// <summary>
        /// In the portable edition, the master password of the list also protects the password of the database login, which is needed
        /// before the list can say whether the master password is right.
        /// </summary>
        /// <returns>The master password that was typed, or null if it was not needed or is another one now.</returns>
        /// <exception cref="MasterPasswordRequiredException">The user cancelled.</exception>
        public SecureString UnlockDatabaseLogin(ConnectionListIdentity list)
        {
            const int attempts = 3;
            string stored = OptionsDBsPage.Default.SQLPass;
            string user = OptionsDBsPage.Default.SQLUser;
            if (string.IsNullOrEmpty(user) || !OptionPasswords.IsLocked(stored)) return null;

            for (int i = 0; i < attempts; i++)
            {
                if (windows.AskExisting(list) is not { Length: > 0 } typed) break;
                if (OptionPasswords.Unlock(stored, typed)) return typed;
            }

            // Somebody else has changed the master password, or the program last had another list open.
            if (windows.AskDatabaseLogin(list, user) is not { Length: > 0 } password)
                throw new MasterPasswordRequiredException(Language.DatabaseLoginNeeded);
            OptionPasswords.UseInThisSession(stored, password.ConvertToUnsecureString());
            return null;
        }

        /// <summary>
        /// Whether the list may be saved. A file for which an administrator chose DPAPI has no master password, and does not use the
        /// default key either.
        /// </summary>
        public bool IsProtected(ConnectionTreeModel connections, bool isDatabase) => HasPassword(RootOf(connections)) || (!isDatabase && isDpapiEnforced());

        /// <summary>Asks for a master password if the loaded list has none, and saves the list with it.</summary>
        /// <returns>The path of the copy that was made, or null if the list was not changed.</returns>
        /// <exception cref="MasterPasswordRequiredException">The user does not want to set one. Nothing was changed.</exception>
        public string Protect(ConnectionTreeModel connections, ConnectionListIdentity list, IConnectionListStorage storage)
        {
            RootNodeInfo root = RootOf(connections);
            if (IsProtected(connections, list.IsDatabase))
            {
                root.RequiresPassword = HasPassword(root);
                return null;
            }

            if (_withoutPassword.Contains(list.Key)) return null;
            if (storage.IsReadOnly)
            {
                _withoutPassword.Add(list.Key);
                windows.WarnReadOnly(list);
                return null;
            }

            SecureString password = AskNew(() => windows.AskNew(list, false))
                                    ?? throw new MasterPasswordRequiredException(Language.MasterPasswordRequired);
            root.PasswordString = password.ConvertToUnsecureString();
            root.RequiresPassword = true;
            try
            {
                return storage.Save(connections, password);
            }
            catch (Exception ex) when (ex is not MasterPasswordRequiredException)
            {
                // The connections stay usable, and the next save uses the master password.
                _withoutPassword.Add(list.Key);
                Runtime.MessageCollector.AddExceptionStackTrace("The connection list could not be saved with the master password", ex);
                windows.ShowNotSaved(list, ex);
                return null;
            }
        }

        /// <summary>After the protected list was opened.</summary>
        public void ShowProtected(ConnectionListIdentity list, string copy)
        {
            if (!windows.ShowProtected(list, copy)) return;
            try
            {
                File.Delete(copy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage($"{copy} could not be deleted", ex, MessageClass.WarningMsg, false);
            }
        }

        /// <returns>False if the user does not want to set one. The list must not be made then.</returns>
        public bool SetForNewList(RootNodeInfo root, ConnectionListIdentity list)
        {
            if (!list.IsDatabase && isDpapiEnforced()) return true;
            if (AskNew(() => windows.AskNew(list, true)) is not { } password) return false;

            root.PasswordString = password.ConvertToUnsecureString();
            root.RequiresPassword = true;
            return true;
        }

        /// <summary>For the option "Password protect" of the root node, which cannot be turned off any more.</summary>
        public void Change(RootNodeInfo root, ConnectionListIdentity list)
        {
            if (AskNew(() => windows.AskChanged(list)) is not { } password) return;

            // It would unlock the former one.
            Hello.Forget(list);
            using (SecureString former = root.PasswordString.ConvertToSecureString())
                OptionPasswords.ChangeMasterPassword(former, password);
            root.PasswordString = password.ConvertToUnsecureString();
        }

        /// <summary>After the master password was typed or set.</summary>
        public void OfferHello(ConnectionListIdentity list, SecureString masterPassword)
        {
            if (!OptionsSecurityPage.Default.UseWindowsHello || !Hello.IsAvailable || Hello.Has(list)) return;

            switch (windows.OfferHello())
            {
                case HelloAnswer.Yes:
                    if (!Hello.Enroll(list, masterPassword)) windows.ShowHelloFailed();
                    break;
                case HelloAnswer.Never:
                    OptionsSecurityPage.Default.UseWindowsHello = false;
                    OptionsSecurityPage.Default.Save();
                    break;
            }
        }

        internal static RootNodeInfo RootOf(ConnectionTreeModel connections) => connections.RootNodes.OfType<RootNodeInfo>().First(node => node.Type == RootNodeType.Connection);

        internal static bool HasPassword(RootNodeInfo root) => root.PasswordString != root.DefaultPassword;

        private SecureString AskNew(Func<SecureString> ask)
        {
            while (true)
            {
                SecureString password = ask();
                if (password == null || password.Length == 0) return null;
                if (password.ConvertToUnsecureString() != new RootNodeInfo(RootNodeType.Connection).DefaultPassword) return password;
                windows.RefuseDefault();
            }
        }
    }

    /// <summary>Gives the loader of one list its master password: the known one, then Windows Hello, then whatever is typed.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class MasterPasswordRequest(IMasterPasswordWindows windows, HelloUnlock hello, ConnectionListIdentity list, SecureString known)
    {
        private bool _isKnownTried = known == null;
        private bool _isHelloTried = hello == null;
        private bool _isHelloWrong;

        /// <summary>Whether the last answer was typed.</summary>
        public bool WasTyped { get; private set; }

        public Optional<SecureString> Ask()
        {
            if (!_isKnownTried)
            {
                _isKnownTried = true;
                return known;
            }

            if (!_isHelloTried)
            {
                _isHelloTried = true;
                if (hello.Has(list) && hello.IsAvailable && hello.Unlock(list) is { } unlocked)
                {
                    _isHelloWrong = true;
                    return unlocked;
                }
            }

            WasTyped = true;
            return windows.AskExisting(list) is { } typed ? typed : Optional<SecureString>.Empty;
        }

        /// <summary>After the list was opened. If Windows Hello had another master password, that one is out of date.</summary>
        public void Complete()
        {
            if (WasTyped && _isHelloWrong) hello.Forget(list);
        }
    }
}
