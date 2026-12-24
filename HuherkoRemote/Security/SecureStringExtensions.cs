using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;

namespace HuherkoRemote.Security
{
    public static class SecureStringExtensions
    {
        /// <summary>
        /// Reads the protected text into an ordinary string, for functions that take nothing else.
        /// The unmanaged copy that this needs is overwritten before it is freed.
        /// </summary>
        public static string ConvertToUnsecureString(this SecureString securePassword)
        {
            ArgumentNullException.ThrowIfNull(securePassword);

            IntPtr characters = Marshal.SecureStringToBSTR(securePassword);
            try
            {
                // With the length, because a BSTR may contain null characters.
                return Marshal.PtrToStringUni(characters, securePassword.Length);
            }
            finally
            {
                Marshal.ZeroFreeBSTR(characters);
            }
        }

        public static SecureString ConvertToSecureString(this string unsecuredPassword)
        {
            if (unsecuredPassword == null)
                throw new ArgumentNullException(nameof(unsecuredPassword));

            SecureString secureString = new();
            foreach (char character in unsecuredPassword.ToCharArray())
                secureString.AppendChar(character);
            return secureString;
        }

        public static bool IsBase64String(this string s)
        {
            s = s.Trim();
            return (s.Length % 4 == 0) && Regex.IsMatch(s, @"^[a-zA-Z0-9\+/]*={0,3}$", RegexOptions.None);
        }
    }
}