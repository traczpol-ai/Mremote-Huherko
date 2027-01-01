using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using HuherkoRemote.Resources.Language;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace HuherkoRemote.Security.SymmetricEncryption
{
    /// <summary>
    /// The cryptography of a connections file in format 3.0. The key is derived once for the whole
    /// file with PBKDF2-HMAC-SHA256 from the UTF-8 password and the salt written on the root element,
    /// and every value is encrypted with an AEAD cipher under that key and a random nonce. A value is
    /// the nonce followed by the cipher text and its tag, in base64; a connections file authenticates no
    /// additional data. <see cref="AeadCryptographyProvider"/>, which still reads the earlier formats,
    /// derives a key with PBKDF2-HMAC-SHA1 for every value instead.
    /// </summary>
    /// <remarks>
    /// An instance keeps the key of the last password it was given, so that the values of one file
    /// cost one derivation. The key is zeroed when another one replaces it and by
    /// <see cref="Dispose"/>; nothing is kept beyond the instance.
    /// </remarks>
    public sealed class DerivedKeyCryptographyProvider : ICryptographyProvider, IDisposable
    {
        /// <summary>The value of the KdfAlgorithm attribute of a connections file.</summary>
        public const string KdfAlgorithmName = "Pbkdf2Sha256";

        /// <summary>The lowest iteration count format 3.0 is written or read with.</summary>
        public const int MinimumIterations = 600_000;

        /// <summary>The iteration count a connections file is saved with.</summary>
        public const int DefaultIterations = MinimumIterations;

        /// <summary>
        /// The highest iteration count accepted. The count is read from the file before the file can
        /// be authenticated, so without a limit a changed file could keep the application deriving a
        /// key for as long as it likes.
        /// </summary>
        public const int MaximumIterations = 5_000_000;

        public const int SaltSizeInBytes = 16;

        internal const int MacSizeInBytes = 16;
        private const int KeySizeInBytes = 32;

        private readonly IAeadBlockCipher _aeadBlockCipher;
        private readonly byte[] _salt;
        private readonly byte[] _fingerprintKey = RandomNumberGenerator.GetBytes(KeySizeInBytes);
        private readonly object _lock = new();
        private int _iterations;
        private byte[]? _key;
        private byte[]? _keyPasswordFingerprint;

        public DerivedKeyCryptographyProvider(byte[] salt, int iterations = DefaultIterations)
            : this(new GcmBlockCipher(new AesEngine()), salt, iterations)
        {
        }

        public DerivedKeyCryptographyProvider(IAeadBlockCipher aeadBlockCipher, byte[] salt, int iterations = DefaultIterations)
        {
            _aeadBlockCipher = aeadBlockCipher ?? throw new ArgumentNullException(nameof(aeadBlockCipher));
            ArgumentNullException.ThrowIfNull(salt);
            if (salt.Length != SaltSizeInBytes)
                throw new ArgumentException($"The salt must be {SaltSizeInBytes} bytes long.", nameof(salt));

            _salt = (byte[])salt.Clone();
            _iterations = CheckedIterations(iterations);
        }

        /// <summary>A new random salt, for a file that is about to be written.</summary>
        public static byte[] NewSalt() => RandomNumberGenerator.GetBytes(SaltSizeInBytes);

        /// <summary>The size of the random nonce at the start of every value.</summary>
        // CCM takes a nonce of 7 to 13 bytes, and the length left for the message shrinks as it grows.
        internal static int NonceSizeInBytes(BlockCipherModes mode) => mode == BlockCipherModes.CCM ? 11 : 12;

        /// <summary>A copy of the salt, so the caller cannot change the one the key comes from.</summary>
        public byte[] GetSalt() => (byte[])_salt.Clone();

        /// <summary>The number of keys this instance has derived.</summary>
        internal int KeyDerivationCount { get; private set; }

        public int BlockSizeInBytes => _aeadBlockCipher.GetBlockSize();

        public BlockCipherEngines CipherEngine =>
            Enum.Parse<BlockCipherEngines>(_aeadBlockCipher.AlgorithmName.Split('/')[0]);

        public BlockCipherModes CipherMode =>
            Enum.Parse<BlockCipherModes>(_aeadBlockCipher.AlgorithmName.Split('/')[1]);

        public int KeyDerivationIterations
        {
            get => _iterations;
            set
            {
                lock (_lock)
                {
                    int iterations = CheckedIterations(value);
                    if (iterations == _iterations) return;
                    ForgetKey();
                    _iterations = iterations;
                }
            }
        }

        public string Encrypt(string plainText, SecureString encryptionKey) => Encrypt(plainText, encryptionKey, null);

        /// <param name="associatedData">Is not part of the result, but has to be the same to decrypt it.</param>
        internal string Encrypt(string plainText, SecureString encryptionKey, byte[]? associatedData)
        {
            if (string.IsNullOrEmpty(plainText))
                return "";

            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeInBytes(CipherMode));
            byte[] message = Encoding.UTF8.GetBytes(plainText);
            try
            {
                lock (_lock)
                {
                    _aeadBlockCipher.Init(true, new AeadParameters(new KeyParameter(KeyFor(encryptionKey)), MacSizeInBytes * 8, nonce, associatedData));
                    byte[] cipherText = new byte[_aeadBlockCipher.GetOutputSize(message.Length)];
                    int length = _aeadBlockCipher.ProcessBytes(message, 0, message.Length, cipherText, 0);
                    _aeadBlockCipher.DoFinal(cipherText, length);

                    byte[] output = new byte[nonce.Length + cipherText.Length];
                    Buffer.BlockCopy(nonce, 0, output, 0, nonce.Length);
                    Buffer.BlockCopy(cipherText, 0, output, nonce.Length, cipherText.Length);
                    return Convert.ToBase64String(output);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(message);
            }
        }

        public string Decrypt(string cipherText, SecureString decryptionKey) => Decrypt(cipherText, decryptionKey, null);

        internal string Decrypt(string cipherText, SecureString decryptionKey, byte[]? associatedData)
        {
            if (string.IsNullOrEmpty(cipherText))
                return "";

            byte[] input;
            try
            {
                input = Convert.FromBase64String(cipherText);
            }
            catch (FormatException ex)
            {
                throw new EncryptionException(Language.ErrorDecryptionFailed, ex);
            }

            int nonceSize = NonceSizeInBytes(CipherMode);
            if (input.Length < nonceSize + MacSizeInBytes)
                throw new EncryptionException(Language.ErrorDecryptionFailed);

            byte[] nonce = new byte[nonceSize];
            Buffer.BlockCopy(input, 0, nonce, 0, nonce.Length);

            lock (_lock)
            {
                _aeadBlockCipher.Init(false, new AeadParameters(new KeyParameter(KeyFor(decryptionKey)), MacSizeInBytes * 8, nonce, associatedData));

                int cipherTextLength = input.Length - nonce.Length;
                byte[] plainText = new byte[_aeadBlockCipher.GetOutputSize(cipherTextLength)];
                try
                {
                    int length = _aeadBlockCipher.ProcessBytes(input, nonce.Length, cipherTextLength, plainText, 0);
                    length += _aeadBlockCipher.DoFinal(plainText, length);
                    return Encoding.UTF8.GetString(plainText, 0, length);
                }
                catch (InvalidCipherTextException ex)
                {
                    // A wrong password, a value made under another salt, or a value that was changed.
                    throw new EncryptionException(Language.ErrorDecryptionFailed, ex);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plainText);
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
                ForgetKey();
        }

        internal static byte[] DeriveKey(byte[] password, byte[] salt, int iterations) =>
            Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, KeySizeInBytes);

        private static int CheckedIterations(int iterations)
        {
            if (iterations < MinimumIterations || iterations > MaximumIterations)
                throw new ArgumentOutOfRangeException(nameof(iterations), iterations,
                    $"The iteration count must be between {MinimumIterations} and {MaximumIterations}.");
            return iterations;
        }

        // The caller holds the lock.
        private byte[] KeyFor(SecureString password)
        {
            if (password == null || password.Length == 0)
                throw new ArgumentException("A password is needed to derive the key.", nameof(password));

            byte[] passwordBytes = Utf8BytesOf(password);
            try
            {
                // Tells whether this is the password of the kept key, without keeping the password.
                byte[] fingerprint = HMACSHA256.HashData(_fingerprintKey, passwordBytes);
                if (_key != null && CryptographicOperations.FixedTimeEquals(fingerprint, _keyPasswordFingerprint))
                    return _key;

                ForgetKey();
                _key = DeriveKey(passwordBytes, _salt, _iterations);
                _keyPasswordFingerprint = fingerprint;
                KeyDerivationCount++;
                return _key;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passwordBytes);
            }
        }

        private void ForgetKey()
        {
            if (_key != null)
                CryptographicOperations.ZeroMemory(_key);
            _key = null;
            _keyPasswordFingerprint = null;
        }

        // Goes from the SecureString to the bytes without making a string of the password.
        private static byte[] Utf8BytesOf(SecureString password)
        {
            char[] characters = new char[password.Length];
            IntPtr unmanaged = IntPtr.Zero;
            try
            {
                unmanaged = Marshal.SecureStringToGlobalAllocUnicode(password);
                Marshal.Copy(unmanaged, characters, 0, characters.Length);
                return Encoding.UTF8.GetBytes(characters);
            }
            finally
            {
                Array.Clear(characters);
                if (unmanaged != IntPtr.Zero)
                    Marshal.ZeroFreeGlobalAllocUnicode(unmanaged);
            }
        }
    }
}
