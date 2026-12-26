using System.Runtime.Versioning;
using System.Security.Cryptography;
using Veylo.Vault;

namespace Veylo.Desktop;

/// <summary>DPAPI: what it seals opens only for this Windows user on this computer.</summary>
[SupportedOSPlatform("windows")]
sealed class DpapiProtector : IDataProtector
{
    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);

    public byte[]? Unprotect(byte[] data)
    {
        try
        {
            return ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
