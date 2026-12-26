using System.Text.Json;

namespace Veylo.Crypto.Tests;

/// <summary>Upstream PasswordGeneratorTests (in CryptoVectorTests.swift) and GeneratorTests.swift.</summary>
public class GeneratorTests
{
    private const string Symbols = "!@#$%^&*-_=+?";

    [Fact]
    public void Respects_length_and_classes()
    {
        var generator = new PasswordGenerator { Length = 32 };
        for (var i = 0; i < 200; i++)
        {
            var password = generator.Generate();

            Assert.Equal(32, password.Length);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, c => Symbols.Contains(c));
            Assert.DoesNotContain(password, c => "0O1lI".Contains(c));
        }
    }

    [Fact]
    public void Digits_only()
    {
        var generator = new PasswordGenerator { Uppercase = false, Lowercase = false, Symbols = false, Length = 6 };

        Assert.All(generator.Generate(), c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Fact]
    public void Uniform_is_unbiased()
    {
        var counts = new int[7];
        for (var i = 0; i < 70_000; i++)
        {
            counts[PasswordGenerator.Uniform(7)]++;
        }

        Assert.All(counts, count => Assert.InRange(count, 9_401, 10_599));
    }

    [Fact]
    public void Word_list_is_the_eff_list()
    {
        var list = PassphraseGenerator.WordList;

        Assert.Equal(7776, list.Count);
        Assert.Equal(7776, list.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("abacus", list[0]);
        Assert.All(list, word => Assert.All(word, c => Assert.True(char.IsLower(c) || c == '-')));
    }

    [Fact]
    public void Passphrase_shape()
    {
        var generator = new PassphraseGenerator { Words = 6 };
        Assert.True(generator.Generate().Split('-').Length >= 6); // EFF has a few hyphenated words

        generator.Separator = ".";
        generator.Capitalize = true;
        generator.IncludeNumber = true;
        generator.Words = 4;
        var passphrase = generator.Generate();

        Assert.Equal(1, passphrase.Count(char.IsDigit));
        Assert.All(passphrase.Split('.'), word => Assert.True(char.IsUpper(word[0])));
        Assert.Equal(6 * Math.Log2(7776), new PassphraseGenerator().EntropyBits, 0.01);
        generator.Words = 99;
        Assert.True(generator.Generate().Split('.').Length >= 20);
    }

    [Fact]
    public void Password_minimums()
    {
        var generator = new PasswordGenerator { Length = 12, MinNumbers = 4, MinSpecial = 3 };
        for (var i = 0; i < 200; i++)
        {
            var password = generator.Generate();

            Assert.Equal(12, password.Length);
            Assert.True(password.Count(char.IsDigit) >= 4);
            Assert.True(password.Count(c => Symbols.Contains(c)) >= 3);
            Assert.Contains(password, char.IsUpper);
            Assert.Contains(password, char.IsLower);
        }

        generator.Length = 2;
        Assert.Equal(9, generator.Generate().Length); // minimums win over a too-short length (4 + 3 + A–Z + a–z)
        generator.Length = 500;
        Assert.Equal(128, generator.Generate().Length);
    }

    [Fact]
    public void Old_settings_still_decode()
    {
        const string old = """{"length":32,"uppercase":true,"lowercase":true,"digits":false,"symbols":true,"avoidAmbiguous":false}""";

        var generator = JsonSerializer.Deserialize(old, GeneratorJsonContext.Default.PasswordGenerator);

        Assert.NotNull(generator);
        Assert.Equal(32, generator.Length);
        Assert.False(generator.Digits);
        Assert.Equal(1, generator.MinNumbers);
        Assert.Equal(1, generator.MinSpecial);
    }

    [Fact]
    public void Usernames()
    {
        var generator = new UsernameGenerator();
        Assert.Contains(generator.Generate(), PassphraseGenerator.WordList);

        generator.Capitalize = true;
        generator.IncludeNumber = true;
        var word = generator.Generate();
        Assert.NotNull(word);
        Assert.True(char.IsUpper(word[0]));
        Assert.All(word[^4..], c => Assert.True(char.IsAsciiDigit(c)));

        generator.Kind = UsernameKind.PlusAddressed;
        generator.Email = "usagi+old@chiikawa.test";
        var plus = generator.Generate();
        Assert.NotNull(plus);
        Assert.StartsWith("usagi+", plus, StringComparison.Ordinal);
        Assert.EndsWith("@chiikawa.test", plus, StringComparison.Ordinal);
        Assert.Equal("usagi+".Length + 8 + "@chiikawa.test".Length, plus.Length);

        generator.Email = "nope";
        Assert.Null(generator.Generate());
        generator.Kind = UsernameKind.CatchAll;
        generator.Domain = "@mail.example";
        Assert.EndsWith("@mail.example", generator.Generate(), StringComparison.Ordinal);
        generator.Domain = "localhost";
        Assert.Null(generator.Generate());
    }

    [Fact]
    public void A_pin_is_digits_of_the_chosen_length()
    {
        var generator = new PinGenerator();
        Assert.Equal(6, generator.Length);
        Assert.True(generator.AvoidPatterns);
        foreach (var length in new[] { 4, 6, 8, 16 })
        {
            generator.Length = length;
            var pin = generator.Generate();
            Assert.Equal(length, pin.Length);
            Assert.All(pin, c => Assert.True(char.IsAsciiDigit(c)));
        }

        generator.Length = 2;
        Assert.Equal(4, generator.Generate().Length); // clamped
        generator.Length = 40;
        Assert.Equal(16, generator.Generate().Length);
    }

    [Fact]
    public void A_pin_avoids_easy_patterns()
    {
        Assert.True(PinGenerator.HasPattern([1, 2, 3, 9]));
        Assert.True(PinGenerator.HasPattern([5, 9, 8, 7]));
        Assert.True(PinGenerator.HasPattern([0, 4, 4, 4]));
        Assert.False(PinGenerator.HasPattern([1, 3, 5, 7]));
        Assert.False(PinGenerator.HasPattern([9, 0, 1, 5])); // no wrap-around

        var generator = new PinGenerator { Length = 8 };
        for (var i = 0; i < 500; i++)
        {
            Assert.False(PinGenerator.HasPattern([.. generator.Generate().Select(c => c - '0')]));
        }
    }

    [Fact]
    public void Pin_settings_decode_from_older_or_partial_json()
    {
        var generator = JsonSerializer.Deserialize("""{"length":8}""", GeneratorJsonContext.Default.PinGenerator);

        Assert.NotNull(generator);
        Assert.Equal(8, generator.Length);
        Assert.True(generator.AvoidPatterns);
    }

    [Fact]
    public void Username_settings_keep_upstream_names()
    {
        var json = JsonSerializer.Serialize(
            new UsernameGenerator { Kind = UsernameKind.CatchAll }, GeneratorJsonContext.Default.UsernameGenerator);

        Assert.Contains("\"kind\":\"catchAll\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("entropy", JsonSerializer.Serialize(new PasswordGenerator(), GeneratorJsonContext.Default.PasswordGenerator), StringComparison.OrdinalIgnoreCase);
    }
}
