using System.Reflection;
using System.Text.Json;

namespace Veylo.Crypto.Tests;

public class EmbeddedDataTests
{
    [Fact]
    public void Wordlist_is_embedded_with_every_line()
    {
        using var stream = Assembly.Load("Veylo.Crypto").GetManifestResourceStream("eff_large_wordlist.txt");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);

        var words = 0;
        while (reader.ReadLine() is { } line)
        {
            Assert.NotEmpty(line);
            words++;
        }

        Assert.Equal(7776, words);
    }

    [Fact]
    public void V2_fixture_is_embedded()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VaultV2.json");
        Assert.NotNull(stream);
        using var document = JsonDocument.Parse(stream);

        Assert.True(document.RootElement.TryGetProperty("userKey", out _));
        Assert.True(document.RootElement.TryGetProperty("accountKeys", out _));
    }
}
