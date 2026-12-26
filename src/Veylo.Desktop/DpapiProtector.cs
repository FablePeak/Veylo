using System.Runtime.InteropServices;
using Veylo.Vault;

namespace Veylo.Desktop;

/// <summary>DPAPI: what it seals opens only for this Windows user on this computer.</summary>
sealed partial class DpapiProtector : IDataProtector
{
    const uint NoPrompt = 0x1;

    public byte[] Protect(byte[] data) =>
        Run(data, protect: true) ?? throw new System.Security.Cryptography.CryptographicException(
            Marshal.GetLastPInvokeError());

    public byte[]? Unprotect(byte[] data) => Run(data, protect: false);

    static byte[]? Run(byte[] data, bool protect)
    {
        var pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        var output = default(Blob);
        try
        {
            var input = new Blob(data.Length, pinned.AddrOfPinnedObject());
            var done = protect
                ? CryptProtectData(in input, 0, 0, 0, 0, NoPrompt, out output)
                : CryptUnprotectData(in input, 0, 0, 0, 0, NoPrompt, out output);
            if (!done) return null;
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, output.Length);
            // What the system allocated held the secret too.
            for (var i = 0; i < output.Length; i++) Marshal.WriteByte(output.Data, i, 0);
            return result;
        }
        finally
        {
            if (output.Data != 0) LocalFree(output.Data);
            pinned.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly struct Blob(int length, nint data)
    {
        public readonly int Length = length;
        public readonly nint Data = data;
    }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(
        in Blob input, nint description, nint entropy, nint reserved, nint prompt, uint flags, out Blob output);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(
        in Blob input, nint description, nint entropy, nint reserved, nint prompt, uint flags, out Blob output);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
