using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace mRemoteNG.Security
{
    /// <summary>
    /// CVE-2023-30367 mitigation modelled on KeePass 2's in-memory protection: a secret held encrypted in RAM with
    /// CryptProtectMemory (same-process key), decrypted only for the moment a caller reads it. A memory dump then
    /// shows ciphertext for every stored password instead of plain text from startup. Plain copies that callers
    /// take (to connect, save or show) are short-lived managed strings and cannot be wiped; that is the known limit.
    /// Instances are immutable, so sharing one between cloned connections is safe.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class ProtectedMemoryString
    {
        // CryptProtectMemory works on whole 16-byte blocks.
        private const int BlockSize = 16;
        // Key is per process: nothing else, not even the same user, can decrypt the bytes.
        private const uint SameProcess = 0x00;

        private readonly byte[] _cipher;
        private readonly int _charCount;

        private ProtectedMemoryString(byte[] cipher, int charCount)
        {
            _cipher = cipher;
            _charCount = charCount;
        }

        /// <summary>Encrypts <paramref name="value"/>; null stays null so "not set" and "" remain distinct.</summary>
        public static ProtectedMemoryString? Protect(string? value)
        {
            if (value == null)
                return null;

            int byteCount = value.Length * sizeof(char);
            // Round up to a whole block; an empty string still needs one block for the API.
            int padded = Math.Max(BlockSize, (byteCount + BlockSize - 1) / BlockSize * BlockSize);
            // Pinned so the GC never copies the plain bytes elsewhere before they are encrypted in place.
            byte[] buffer = GC.AllocateArray<byte>(padded, pinned: true);
            MemoryMarshal.AsBytes(value.AsSpan()).CopyTo(buffer);
            if (!CryptProtectMemory(buffer, (uint)padded, SameProcess))
            {
                Array.Clear(buffer);
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CryptProtectMemory failed");
            }
            return new ProtectedMemoryString(buffer, value.Length);
        }

        /// <summary>Returns the plain value; null when <paramref name="secret"/> is null.</summary>
        public static string? Reveal(ProtectedMemoryString? secret) => secret?.Reveal();

        /// <summary>Decrypts into a pinned scratch buffer, builds the string, then wipes the scratch.</summary>
        public string Reveal()
        {
            byte[] scratch = GC.AllocateArray<byte>(_cipher.Length, pinned: true);
            try
            {
                Buffer.BlockCopy(_cipher, 0, scratch, 0, _cipher.Length);
                if (!CryptUnprotectMemory(scratch, (uint)scratch.Length, SameProcess))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "CryptUnprotectMemory failed");
                return new string(MemoryMarshal.Cast<byte, char>(scratch.AsSpan(0, _charCount * sizeof(char))));
            }
            finally
            {
                // Wipe the decrypted bytes whatever happens.
                Array.Clear(scratch);
            }
        }

        /// <summary>True when the protected value equals <paramref name="value"/> (null-aware).</summary>
        public static bool ValueEquals(ProtectedMemoryString? secret, string? value)
        {
            // Cheap checks first so most setters avoid a decrypt.
            if (secret == null || value == null)
                return secret == null && value == null;
            if (secret._charCount != value.Length)
                return false;
            return string.Equals(secret.Reveal(), value, StringComparison.Ordinal);
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectMemory(byte[] pData, uint cbData, uint dwFlags);

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectMemory(byte[] pData, uint cbData, uint dwFlags);
    }
}
