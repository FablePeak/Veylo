namespace Veylo.Crypto.Tests;

public sealed class EncryptedFileTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(65535)]
    [InlineData(65536)]
    [InlineData(65537)]
    [InlineData(131071)]
    [InlineData(131072)]
    [InlineData(131073)]
    [InlineData(524291)]
    public async Task Streams_and_arrays_are_interoperable(int length)
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)(i % 251);
        using var input = new MemoryStream(bytes);
        using var encrypted = new MemoryStream();
        Assert.Equal(length, await EncryptedFile.SealAsync(input, encrypted, key, length));
        Assert.True(bytes.AsSpan().SequenceEqual(EncArrayBuffer.Decrypt(encrypted.ToArray(), key)));

        using var fromArray = new MemoryStream(EncArrayBuffer.Encrypt(bytes, key));
        await using var opened = await EncryptedFile.OpenAsync(fromArray, key);
        using var output = new MemoryStream();
        await opened.CopyToAsync(output);
        Assert.True(bytes.AsSpan().SequenceEqual(output.ToArray()));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(17)]
    [InlineData(49)]
    [InlineData(150000)]
    public async Task No_plaintext_stream_is_returned_when_authentication_fails(int index)
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        var file = EncArrayBuffer.Encrypt(new byte[150000], key);
        file[index] ^= 1;
        using var source = new MemoryStream(file);
        var error = await Assert.ThrowsAsync<CryptoException>(() => EncryptedFile.OpenAsync(source, key));
        Assert.IsType<CryptoError.MacMismatch>(error.Error);
    }

    [Fact]
    public async Task The_stream_limit_is_enforced_and_cancellation_stops_work()
    {
        using var key = SymmetricKeyPair.FromCombined(TestData.Ascending(0, 64));
        using var input = new MemoryStream(new byte[131073]);
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<FileTooLargeException>(() => EncryptedFile.SealAsync(input, output, key, 131072));
        input.Position = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            EncryptedFile.SealAsync(input, output, key, input.Length, new CancellationToken(true)));
    }
}
