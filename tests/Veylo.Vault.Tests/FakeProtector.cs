namespace Veylo.Vault.Tests;

/// <summary>Stands in for DPAPI: what one instance seals, only one with the same name opens.</summary>
internal sealed class FakeProtector(string computer = "this") : IDataProtector
{
    private readonly byte[] _mark = System.Text.Encoding.UTF8.GetBytes("sealed on " + computer + ":");

    /// <summary>Set to stand for the program being stopped while the key is being opened.</summary>
    public bool Stops { get; set; }

    public byte[] Protect(byte[] data) => [.. _mark, .. data.Select(value => (byte)(value ^ 0x5A))];

    public byte[]? Unprotect(byte[] data)
    {
        if (Stops) throw new InvalidOperationException("Stopped.");
        return data.AsSpan().StartsWith(_mark) ? [.. data.Skip(_mark.Length).Select(value => (byte)(value ^ 0x5A))] : null;
    }
}
