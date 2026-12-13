using System.Security;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using NUnit.Framework;

namespace mRemoteNGTests.TestHelpers
{
    public static class LegacyPasswordHelpers
    {
        /// <summary>
        /// A wrong password that decrypts the value without an error. The legacy provider has no
        /// integrity check: about one wrong password in 256 leaves a valid padding, so trying
        /// 20,000 leaves a chance of about e^-78 of finding none.
        /// </summary>
        public static SecureString WrongPasswordThatDecrypts(string cipherText)
        {
            LegacyRijndaelCryptographyProvider provider = new();
            for (int i = 0; i < 20_000; i++)
            {
                SecureString candidate = $"wrong password {i}".ConvertToSecureString();
                try
                {
                    provider.Decrypt(cipherText, candidate);
                    return candidate;
                }
                catch (EncryptionException)
                {
                    // A padding that is not valid, the usual answer to a wrong password.
                }
            }

            Assert.Fail("No wrong password decrypted the value.");
            return null;
        }
    }
}
