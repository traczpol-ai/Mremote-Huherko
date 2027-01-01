using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HuherkoRemote.Security
{
    /// <summary>
    /// The random keys of the passwords in the options of the portable edition, which has no Windows account to rely on. Each is
    /// stored encrypted with AES-256-GCM under a key that PBKDF2 derives from the master password of a connection list. There are
    /// several if different lists were open: a password can be read as soon as one list is open whose master password opens its key.
    /// </summary>
    /// <param name="read">Gets the stored keys.</param>
    /// <param name="write">Stores them.</param>
    [SupportedOSPlatform("windows")]
    internal sealed class OptionPasswordKeys(Func<string> read, Action<string> write)
    {
        internal const int Iterations = 600_000;
        private const int MaxIterations = 10_000_000;
        private const int KeySize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const string Purpose = "HuherkoRemote option password 1|";

        private readonly Dictionary<string, byte[]> _open = [];
        private string _current = "";

        /// <param name="Data">The key, encrypted.</param>
        /// <param name="IsFormer">The master password was changed afterwards, but maybe the list could not be saved with the new one.</param>
        private sealed record Entry(string Id, string Data, bool IsFormer = false);

        private sealed record Ring(string Salt, int Iterations, List<Entry> Entries);

        /// <summary>Whether a new password can be encrypted.</summary>
        public bool IsOpen => _current.Length > 0;

        public bool IsEmpty => string.IsNullOrEmpty(read());

        /// <summary>Opens the keys that belong to the master password.</summary>
        /// <returns>False if there are none.</returns>
        public bool Open(string masterPassword)
        {
            Ring ring = Read();
            byte[] wrapper = Derive(masterPassword, ring);
            try
            {
                return OpenWith(wrapper, ring).Count > 0;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapper);
            }
        }

        /// <summary>
        /// After a list was opened: its master password opens all keys from now on that are open. Without any, a new one is made.
        /// </summary>
        public void Attach(string masterPassword)
        {
            Ring ring = Read();
            byte[] wrapper = Derive(masterPassword, ring);
            try
            {
                List<Entry> opened = OpenWith(wrapper, ring);
                if (_open.Count == 0) _current = Add(RandomNumberGenerator.GetBytes(KeySize));

                // What this master password does not open and was replaced by one that does is not needed any more.
                List<Entry> entries = ring.Entries.Where(entry => !entry.IsFormer || opened.Contains(entry) || !_open.ContainsKey(entry.Id))
                                                  .Select(entry => entry with { IsFormer = entry.IsFormer && !opened.Contains(entry) }).ToList();
                entries.AddRange(_open.Where(key => opened.All(entry => entry.Id != key.Key)).Select(key => new Entry(key.Key, Encrypt(wrapper, key.Value, key.Key))));
                Write(ring with { Entries = entries });
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapper);
            }
        }

        /// <summary>
        /// The master password of the open list becomes another one. Until a list was opened with it, the former one still opens
        /// the keys too, because the list may not get saved.
        /// </summary>
        public void Replace(string former, string masterPassword)
        {
            Ring ring = Read();
            byte[] wrapper = Derive(former, ring);
            try
            {
                List<Entry> opened = OpenWith(wrapper, ring);
                if (opened.Count == 0) return;
                Write(ring with { Entries = ring.Entries.Select(entry => opened.Contains(entry) ? entry with { IsFormer = true } : entry).ToList() });
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapper);
            }

            ring = Read();
            wrapper = Derive(masterPassword, ring);
            try
            {
                List<Entry> opened = OpenWith(wrapper, ring);
                ring.Entries.AddRange(_open.Where(key => opened.All(entry => entry.Id != key.Key)).Select(key => new Entry(key.Key, Encrypt(wrapper, key.Value, key.Key))));
                Write(ring);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapper);
            }
        }

        /// <returns>The identifier of the key, a colon and the encrypted password.</returns>
        public string Protect(string plainText) =>
            $"{_current}:{Encrypt(_open[_current], Encoding.UTF8.GetBytes(plainText), _current)}";

        /// <returns>Null if the key is not open or the value was changed.</returns>
        public string? Unprotect(string value)
        {
            string id = value.Split(':')[0];
            byte[]? plain = _open.TryGetValue(id, out byte[]? key) && id.Length < value.Length ? Decrypt(key, value[(id.Length + 1)..], id) : null;
            return plain == null ? null : Encoding.UTF8.GetString(plain);
        }

        public bool CanOpen(string value) => _open.ContainsKey(value.Split(':')[0]);

        private List<Entry> OpenWith(byte[] wrapper, Ring ring)
        {
            List<Entry> opened = [];
            foreach (Entry entry in ring.Entries)
            {
                if (Decrypt(wrapper, entry.Data, entry.Id) is not { } key) continue;
                _open[entry.Id] = key;
                _current = entry.Id;
                opened.Add(entry);
            }

            return opened;
        }

        private string Add(byte[] key)
        {
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            _open[id] = key;
            return id;
        }

        private static byte[] Derive(string masterPassword, Ring ring) =>
            Rfc2898DeriveBytes.Pbkdf2(masterPassword, Convert.FromBase64String(ring.Salt), ring.Iterations, HashAlgorithmName.SHA256, KeySize);

        private static string Encrypt(byte[] key, byte[] plain, string id)
        {
            byte[] data = new byte[NonceSize + TagSize + plain.Length];
            RandomNumberGenerator.Fill(data.AsSpan(0, NonceSize));
            using AesGcm cipher = new(key, TagSize);
            cipher.Encrypt(data.AsSpan(0, NonceSize), plain, data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(Purpose + id));
            return Convert.ToBase64String(data);
        }

        private static byte[]? Decrypt(byte[] key, string base64, string id)
        {
            try
            {
                byte[] data = Convert.FromBase64String(base64);
                if (data.Length < NonceSize + TagSize) return null;
                byte[] plain = new byte[data.Length - NonceSize - TagSize];
                using AesGcm cipher = new(key, TagSize);
                cipher.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain, Encoding.UTF8.GetBytes(Purpose + id));
                return plain;
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return null;
            }
        }

        private Ring Read()
        {
            try
            {
                string stored = read();
                Ring? ring = string.IsNullOrEmpty(stored) ? null : JsonSerializer.Deserialize<Ring>(stored);
                // A changed file must neither weaken the derivation nor make it endless.
                if (ring is { Iterations: >= Iterations and <= MaxIterations, Entries: not null, Salt: not null } && Convert.FromBase64String(ring.Salt).Length >= 16)
                    return ring;
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                // As without keys: the passwords under them are lost, the other options are not.
            }

            return new Ring(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), Iterations, []);
        }

        private void Write(Ring ring) => write(JsonSerializer.Serialize(ring));
    }
}
