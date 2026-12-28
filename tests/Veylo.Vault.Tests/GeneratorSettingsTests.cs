using Veylo.Crypto;

namespace Veylo.Vault.Tests;

public sealed class GeneratorSettingsTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void The_generator_is_kept_as_it_was_last_set()
    {
        var store = new SettingsStore(_folder.Path, new FakeProtector());
        var generator = new GeneratorSettings
        {
            Mode = GeneratorMode.Username,
            Password = new PasswordGenerator { Length = 33, Symbols = false, MinNumbers = 4 },
            Passphrase = new PassphraseGenerator { Words = 9, Separator = ".", Capitalize = true },
            Username = new UsernameGenerator { Kind = UsernameKind.CatchAll, Domain = "example.com", Email = "a@example.com" },
            Pin = new PinGenerator { Length = 8, AvoidPatterns = false },
        };

        Assert.True(store.Save(store.Load() with { Generator = generator }));

        Assert.Equal(generator, new SettingsStore(_folder.Path, new FakeProtector()).Load().Generator);
    }

    [Fact]
    public void An_edited_file_cannot_ask_for_absurd_values()
    {
        var store = new SettingsStore(_folder.Path, new FakeProtector());
        store.Load();
        var path = Path.Combine(_folder.Path, "settings.json");
        var damaged = System.Text.Encoding.UTF8.GetString(SealedFile.Read(path, new FakeProtector())!).TrimEnd().TrimEnd('}') + """
            ,"generator":{"mode":"pin",
              "password":{"length":100000,"minNumbers":2000000000,"minSpecial":-5},
              "passphrase":{"words":1000,"separator":"abcdefgh"},
              "username":{"email":null,"domain":null},
              "pin":null}}
            """;
        File.WriteAllText(path, damaged);

        var read = new SettingsStore(_folder.Path, new FakeProtector()).Load().Generator;

        Assert.Equal(GeneratorMode.Pin, read.Mode);
        Assert.Equal((128, 9, 0), (read.Password.Length, read.Password.MinNumbers, read.Password.MinSpecial));
        Assert.Equal((20, "abc"), (read.Passphrase.Words, read.Passphrase.Separator));
        Assert.Equal(("", ""), (read.Username.Email, read.Username.Domain));
        Assert.Equal(6, read.Pin.Length);
    }
}
