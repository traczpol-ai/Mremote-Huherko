using System;
using System.Linq;
using System.Security;
using HuherkoRemote.Tools;

namespace HuherkoRemote.Security.Authentication
{
    /// <param name="cryptographyProvider">Decrypts the cipher text with the password being tried.</param>
    /// <param name="cipherText">A value encrypted with the password being looked for.</param>
    /// <param name="authenticationRequestor">Asks for another password; null when there is nobody to ask.</param>
    /// <param name="isExpectedContent">
    /// Tells whether the decrypted text is what was encrypted. Needed for a cipher without
    /// authentication, such as the legacy AES-CBC, where about 1 in 256 wrong passwords decrypts to
    /// nonsense without an error. Null accepts anything that decrypts.
    /// </param>
    public class PasswordAuthenticator(ICryptographyProvider cryptographyProvider,
                                 string cipherText,
                                 Func<Optional<SecureString>>? authenticationRequestor,
                                 Predicate<string>? isExpectedContent = null) : IAuthenticator
    {
        private readonly ICryptographyProvider _cryptographyProvider = cryptographyProvider.ThrowIfNull(nameof(cryptographyProvider));
        private readonly string _cipherText = cipherText.ThrowIfNullOrEmpty(nameof(cipherText));
        // Null when there is nobody to ask: only the given password is tried then.
        private readonly Func<Optional<SecureString>>? _authenticationRequestor = authenticationRequestor;
        private readonly Predicate<string>? _isExpectedContent = isExpectedContent;

        /// <summary>
        /// How many times to ask for another password when the given one is wrong. Every answer is
        /// tried, including the last one.
        /// </summary>
        public int MaxAttempts { get; set; } = 3;
        public SecureString? LastAuthenticatedPassword { get; private set; }

        public bool Authenticate(SecureString password)
        {
            int timesAsked = 0;
            while (true)
            {
                if (IsCorrect(password))
                {
                    LastAuthenticatedPassword = password;
                    return true;
                }

                if (_authenticationRequestor is null || timesAsked >= MaxAttempts)
                    return false;

                timesAsked++;
                Optional<SecureString> providedPassword = _authenticationRequestor();
                if (!providedPassword.Any())
                    return false;

                password = providedPassword.First();
                if (password == null || password.Length == 0)
                    return false;
            }
        }

        private bool IsCorrect(SecureString password)
        {
            try
            {
                string content = _cryptographyProvider.Decrypt(_cipherText, password);
                return _isExpectedContent is null || _isExpectedContent(content);
            }
            catch
            {
                return false;
            }
        }
    }
}