using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Tests;

public sealed class AuthenticatorMatchTests
{
    static VaultItem Login(string id, string name, string? username = null, string? website = null) => new()
    {
        Id = id,
        AccountId = "one",
        Kind = ItemKind.Login,
        Name = name,
        Username = username,
        Uris = website is null ? [] : [website],
    };

    static AuthenticatorAccount Account(string issuer, string name) => new(issuer, name, "otpauth://totp/made-up");

    [Fact]
    public void The_only_login_with_the_site_and_the_user_name_is_sure()
    {
        VaultItem[] logins =
        [
            Login("name", "Other", "alex@example.com"),
            Login("both", "Work mail", "ALEX@example.com", "https://accounts.google.com/signin"),
            Login("none", "Shop", "sam"),
        ];

        var (candidates, sure) = AuthenticatorMatch.Find(Account("Google", "alex@example.com"), logins);

        Assert.Equal("both", sure?.Id);
        Assert.Equal(["both", "name"], candidates.Select(item => item.Id));
    }

    [Fact]
    public void Two_equal_logins_are_offered_and_none_is_chosen()
    {
        var (candidates, sure) = AuthenticatorMatch.Find(
            Account("Example", "alex"), [Login("a", "Example", "alex"), Login("b", "example", "alex")]);

        Assert.Null(sure);
        Assert.Equal(2, candidates.Count);
    }

    [Fact]
    public void The_site_alone_is_not_sure()
    {
        var (candidates, sure) = AuthenticatorMatch.Find(Account("Example", "sam"), [Login("a", "Example (work)", "alex"), Login("b", "Example", "kim")]);

        Assert.Null(sure);
        Assert.Equal(["b", "a"], candidates.Select(item => item.Id));
    }

    [Fact]
    public void An_account_without_names_matches_nothing()
    {
        var (candidates, sure) = AuthenticatorMatch.Find(Account("", ""), [Login("a", "", ""), Login("b", "Example")]);

        Assert.Null(sure);
        Assert.Empty(candidates);
    }
}
