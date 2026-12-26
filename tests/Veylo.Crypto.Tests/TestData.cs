namespace Veylo.Crypto.Tests;

internal static class TestData
{
    /// <summary>The bytes <paramref name="start"/>, start + 1, … wrapping at 256.</summary>
    public static byte[] Ascending(int start, int count) =>
        [.. Enumerable.Range(start, count).Select(i => (byte)i)];

    public static TError AssertFails<TError>(Action action)
        where TError : CryptoError
    {
        var exception = Assert.Throws<CryptoException>(action);
        return Assert.IsType<TError>(exception.Error);
    }

    public static TError AssertFails<TError>(Func<object?> function)
        where TError : CryptoError =>
        AssertFails<TError>(() => { function(); });
}
