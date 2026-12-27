namespace Veylo.Vault;

/// <summary>A named credential held by Windows Hello. The caller must clear returned signatures.</summary>
public interface IHelloCredential
{
    Task<bool> AvailableAsync();
    Task CreateAsync(string name);
    Task<byte[]> SignAsync(string name, byte[] challenge);
    Task DeleteAsync(string name);
}
