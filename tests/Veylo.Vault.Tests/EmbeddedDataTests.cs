using System.Reflection;

namespace Veylo.Vault.Tests;

public class EmbeddedDataTests
{
    [Fact]
    public void Public_suffix_list_is_embedded_with_every_rule()
    {
        using var stream = Assembly.Load("Veylo.Vault").GetManifestResourceStream("public_suffixes.txt");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);

        var rules = 0;
        while (reader.ReadLine() is { } line)
        {
            Assert.NotEmpty(line);
            rules++;
        }

        Assert.Equal(10133, rules);
    }
}
