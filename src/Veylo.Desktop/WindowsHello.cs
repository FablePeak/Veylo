using Veylo.Vault;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;

namespace Veylo.Desktop;

/// <summary>Windows owns the per-enrollment private key and handles all user interaction.</summary>
internal sealed class WindowsHello : IHelloCredential
{
    public async Task<bool> AvailableAsync() => await KeyCredentialManager.IsSupportedAsync();

    public async Task CreateAsync(string name)
    {
        var result = await KeyCredentialManager.RequestCreateAsync(name, KeyCredentialCreationOption.FailIfExists);
        Check(result.Status);
    }

    public async Task<byte[]> SignAsync(string name, byte[] challenge)
    {
        var opened = await KeyCredentialManager.OpenAsync(name);
        Check(opened.Status);
        var signed = await opened.Credential.RequestSignAsync(CryptographicBuffer.CreateFromByteArray(challenge));
        Check(signed.Status);
        CryptographicBuffer.CopyToByteArray(signed.Result, out var bytes);
        return bytes;
    }

    public async Task DeleteAsync(string name) => await KeyCredentialManager.DeleteAsync(name);

    static void Check(KeyCredentialStatus status)
    {
        if (status == KeyCredentialStatus.UserCanceled) throw new OperationCanceledException();
        if (status != KeyCredentialStatus.Success) throw new InvalidOperationException(status.ToString());
    }
}
