using System.Runtime.Versioning;
using Veylo.Desktop;

namespace Veylo.Tests;

/// <summary>The PIN's secret, sealed by Windows itself: these run on Windows only, as the app does.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiProtectorTests
{
    static readonly byte[] Secret = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];

    [Fact]
    public void What_is_sealed_opens_again_and_does_not_show_the_secret()
    {
        var protector = new DpapiProtector();

        var blob = protector.Protect(Secret);

        Assert.True(blob.AsSpan().IndexOf(Secret) < 0);
        Assert.Equal(Secret, protector.Unprotect(blob));
    }

    [Fact]
    public void Changed_or_foreign_data_gives_nothing_instead_of_an_error()
    {
        var protector = new DpapiProtector();
        var blob = protector.Protect(Secret);
        blob[^1] ^= 1;

        Assert.Null(protector.Unprotect(blob));
        Assert.Null(protector.Unprotect([1, 2, 3]));
        Assert.Null(protector.Unprotect([]));
    }
}
