using System;
using System.Linq;
using System.Security;
using mRemoteNG.Tools;

namespace mRemoteNG.Security.Authentication
{
    public class PasswordAuthenticator(ICryptographyProvider cryptographyProvider,
                                 string cipherText,
                                 Func<Optional<SecureString>>? authenticationRequestor) : IAuthenticator
    {
        private readonly ICryptographyProvider _cryptographyProvider = cryptographyProvider.ThrowIfNull(nameof(cryptographyProvider));
        private readonly string _cipherText = cipherText.ThrowIfNullOrEmpty(nameof(cipherText));
        // Null when there is nobody to ask: only the given password is tried then.
        private readonly Func<Optional<SecureString>>? _authenticationRequestor = authenticationRequestor;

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
                try
                {
                    _cryptographyProvider.Decrypt(_cipherText, password);
                    LastAuthenticatedPassword = password;
                    return true;
                }
                catch
                {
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
        }
    }
}