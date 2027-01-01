using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Messages;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>
    /// Keeps master passwords so that Windows Hello can unlock them on this computer. Each is encrypted with AES-256-GCM, under a
    /// key that comes from the signature of a random challenge. Only the key in Windows Hello makes that signature, so the check of
    /// the user cannot be left out. Around it is DPAPI, for this user. The master password itself still opens the list everywhere.
    /// </summary>
    /// <param name="filePath">Where the encrypted master passwords are kept.</param>
    [SupportedOSPlatform("windows")]
    internal sealed class HelloUnlock(IWindowsHello hello, string filePath)
    {
        private const int ChallengeSize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("HuherkoRemote master password 1");

        public bool IsAvailable => hello.IsAvailable;

        public bool Has(ConnectionListIdentity list) => Read().ContainsKey(IdOf(list));

        /// <returns>The master password, or null if it has to be typed.</returns>
        public SecureString Unlock(ConnectionListIdentity list)
        {
            if (!Read().TryGetValue(IdOf(list), out string stored)) return null;

            byte[] content = null, key = null, password = null;
            try
            {
                content = ProtectedData.Unprotect(Convert.FromBase64String(stored), Purpose, DataProtectionScope.CurrentUser);
                if (content.Length < ChallengeSize + NonceSize + TagSize) throw new CryptographicException("The entry is too short.");

                HelloSignature signature = hello.Sign(content[..ChallengeSize], false);
                if (signature.Status == HelloStatus.Refused) return null;
                if (signature.Status == HelloStatus.KeyMissing) throw new CryptographicException("The key in Windows Hello is gone.");

                key = KeyFrom(signature.Value, content[..ChallengeSize]);
                ReadOnlySpan<byte> rest = content.AsSpan(ChallengeSize);
                password = new byte[rest.Length - NonceSize - TagSize];
                using AesGcm cipher = new(key, TagSize);
                cipher.Decrypt(rest[..NonceSize], rest[(NonceSize + TagSize)..], rest.Slice(NonceSize, TagSize), password, Encoding.UTF8.GetBytes(list.Key));
                return Encoding.UTF8.GetString(password).ConvertToSecureString();
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                // It can never be read again. The master password is asked for, and Windows Hello is offered anew.
                Runtime.MessageCollector.AddExceptionMessage("Windows Hello could not unlock the master password", ex, MessageClass.WarningMsg);
                Forget(list);
                return null;
            }
            finally
            {
                Clear(content, key, password);
            }
        }

        /// <returns>False if the user was not recognized or it is not possible.</returns>
        public bool Enroll(ConnectionListIdentity list, SecureString masterPassword)
        {
            byte[] challenge = RandomNumberGenerator.GetBytes(ChallengeSize);
            HelloSignature signature = hello.Sign(challenge, true);
            if (signature.Status != HelloStatus.Signed) return false;

            byte[] password = Encoding.UTF8.GetBytes(masterPassword.ConvertToUnsecureString());
            byte[] key = KeyFrom(signature.Value, challenge);
            byte[] content = new byte[ChallengeSize + NonceSize + TagSize + password.Length];
            try
            {
                challenge.CopyTo(content, 0);
                Span<byte> rest = content.AsSpan(ChallengeSize);
                RandomNumberGenerator.Fill(rest[..NonceSize]);
                using AesGcm cipher = new(key, TagSize);
                cipher.Encrypt(rest[..NonceSize], password, rest[(NonceSize + TagSize)..], rest.Slice(NonceSize, TagSize), Encoding.UTF8.GetBytes(list.Key));

                Dictionary<string, string> entries = Read();
                entries[IdOf(list)] = Convert.ToBase64String(ProtectedData.Protect(content, Purpose, DataProtectionScope.CurrentUser));
                Write(entries);
                return true;
            }
            finally
            {
                Clear(content, key, password);
            }
        }

        public void Forget(ConnectionListIdentity list)
        {
            Dictionary<string, string> entries = Read();
            if (entries.Remove(IdOf(list))) Write(entries);
        }

        public void ForgetAll()
        {
            if (File.Exists(filePath)) File.Delete(filePath);
        }

        // The signature is a secret that is random enough, so no slow derivation is needed.
        private static byte[] KeyFrom(byte[] signature, byte[] challenge) => HKDF.DeriveKey(HashAlgorithmName.SHA256, signature, 32, challenge, Purpose);

        private static string IdOf(ConnectionListIdentity list) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(list.Key)));

        private Dictionary<string, string> Read()
        {
            if (!File.Exists(filePath)) return [];
            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(filePath)) ?? [];
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                Runtime.MessageCollector.AddExceptionMessage($"{filePath} could not be read", ex, MessageClass.WarningMsg);
                return [];
            }
        }

        private void Write(Dictionary<string, string> entries) => AtomicFile.WriteAllText(filePath, JsonSerializer.Serialize(entries));

        private static void Clear(params byte[][] secrets)
        {
            foreach (byte[] secret in secrets)
                if (secret != null) CryptographicOperations.ZeroMemory(secret);
        }
    }
}
