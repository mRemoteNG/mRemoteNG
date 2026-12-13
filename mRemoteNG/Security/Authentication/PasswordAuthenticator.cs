using System;
using System.Linq;
using System.Security;
using mRemoteNG.Tools;

namespace mRemoteNG.Security.Authentication
{
    /// <param name="acceptsPlainText">
    /// Whether the decrypted value is the one expected, for a provider without an integrity check:
    /// the legacy CBC one decrypts about one value in 256 under a wrong password without an error.
    /// </param>
    public class PasswordAuthenticator(ICryptographyProvider cryptographyProvider,
                                 string cipherText,
                                 Func<Optional<SecureString>> authenticationRequestor,
                                 Func<string, bool>? acceptsPlainText) : IAuthenticator
    {
        private readonly ICryptographyProvider _cryptographyProvider = cryptographyProvider.ThrowIfNull(nameof(cryptographyProvider));
        private readonly string _cipherText = cipherText.ThrowIfNullOrEmpty(nameof(cipherText));
        private readonly Func<Optional<SecureString>> _authenticationRequestor = authenticationRequestor.ThrowIfNull(nameof(authenticationRequestor));
        private readonly Func<string, bool>? _acceptsPlainText = acceptsPlainText;

        public PasswordAuthenticator(ICryptographyProvider cryptographyProvider,
                                     string cipherText,
                                     Func<Optional<SecureString>> authenticationRequestor)
            : this(cryptographyProvider, cipherText, authenticationRequestor, null)
        {
        }

        public int MaxAttempts { get; set; } = 3;
        public SecureString? LastAuthenticatedPassword { get; private set; }

        public bool Authenticate(SecureString password)
        {
            bool authenticated = false;
            int attempts = 0;
            while (!authenticated && attempts < MaxAttempts)
            {
                if (Opens(password))
                {
                    authenticated = true;
                    LastAuthenticatedPassword = password;
                }
                else
                {
                    Optional<SecureString> providedPassword = _authenticationRequestor();
                    if (!providedPassword.Any())
                        return false;

                    password = providedPassword.First();
                    if (password == null || password.Length == 0) break;
                }

                attempts++;
            }

            return authenticated;
        }

        private bool Opens(SecureString password)
        {
            string plainText;
            try
            {
                plainText = _cryptographyProvider.Decrypt(_cipherText, password);
            }
            catch
            {
                return false;
            }

            return _acceptsPlainText?.Invoke(plainText) ?? true;
        }
    }
}