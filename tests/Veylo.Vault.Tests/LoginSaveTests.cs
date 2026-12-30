namespace Veylo.Vault.Tests;

public class LoginSaveTests
{
    static VaultItem Login(string id, string? user, string password, string site = "https://www.amazon.com") => new()
    {
        Id = id,
        Name = "Amazon " + id,
        Username = user,
        Password = password,
        Uris = [site],
    };

    static LoginSaveDecision Decide(
        string password, VaultItem[] items, string user = "", string? current = null) =>
        LoginSaveRules.Decide("www.amazon.com", user, password, current, items);

    static LoginSaveDecision.Update UpdateOf(params VaultItem[] logins) => new([.. logins.Select(LoginUpdateTarget.Of)]);

    // Amazon's change-password form shows no username, so the update was dropped without a word.
    [Fact]
    public void A_change_form_without_a_username_updates_the_login_with_the_old_password()
    {
        VaultItem[] items = [Login("a", "me@example.com", "old"), Login("b", "kid@example.com", "other")];
        Assert.Equal(UpdateOf(items[0]), Decide("new", items, current: "old"));
    }

    [Fact]
    public void A_change_form_updates_the_only_login_even_when_its_saved_password_was_stale()
    {
        var only = Login("a", "me@example.com", "older");
        Assert.Equal(UpdateOf(only), Decide("new", [only], current: "old"));
    }

    [Fact]
    public void An_old_password_that_two_logins_have_does_not_pick_the_first()
    {
        VaultItem[] owners = [Login("a", "alice", "old"), Login("b", "bob", "old")];
        Assert.Equal(UpdateOf(owners), Decide("new", [.. owners, Login("c", "carol", "other")], current: "old"));
    }

    [Fact]
    public void Two_logins_of_one_username_are_both_offered()
    {
        var work = Login("shared", "me", "old") with { AccountId = "work" };
        var home = Login("shared", "ME", "other") with { AccountId = "home" };
        VaultItem[] items = [work, home, Login("c", "you", "old")];

        Assert.Equal(UpdateOf(work, home), Decide("new", items, user: "me"));
        // The old password says which.
        Assert.Equal(UpdateOf(home), Decide("new", items, user: "me", current: "other"));
        Assert.Equal(new LoginSaveDecision.Unchanged(), Decide("old", items, user: "me"));
    }

    [Fact]
    public void A_login_is_only_the_one_that_was_meant_while_nothing_in_it_changed()
    {
        var login = Login("a", "me", "old") with { AccountId = "work", Revised = DateTimeOffset.UnixEpoch };
        var target = LoginUpdateTarget.Of(login);

        Assert.True(target.Matches(login with { Notes = "seen again by a sync" }));
        Assert.False(target.Matches(login with { AccountId = "home" }));
        Assert.False(target.Matches(login with { Revised = DateTimeOffset.UnixEpoch.AddSeconds(1) }));
        Assert.False(target.Matches(login with { Name = "Other" }));
        Assert.False(target.Matches(login with { Username = "you" }));
        Assert.False(target.Matches(login with { IsDeleted = true }));
        Assert.False(target.Matches(login with { Archived = DateTimeOffset.UnixEpoch }));
        Assert.DoesNotContain("Amazon", target.ToString());
    }

    [Fact]
    public void A_change_form_with_several_logins_and_no_match_stays_quiet()
    {
        VaultItem[] items = [Login("a", "me@example.com", "x"), Login("b", "kid@example.com", "y")];
        Assert.Equal(new LoginSaveDecision.Ignore(), Decide("new", items, current: "old"));
    }

    [Fact]
    public void A_change_form_already_saved_is_unchanged() =>
        Assert.Equal(new LoginSaveDecision.Unchanged(), Decide("new", [Login("a", "me@example.com", "new")], current: "old"));

    [Fact]
    public void A_change_form_with_a_username_uses_that_login()
    {
        VaultItem[] items = [Login("a", "me@example.com", "old"), Login("b", "kid@example.com", "old")];
        Assert.Equal(UpdateOf(items[1]), Decide("new", items, user: "kid@example.com", current: "old"));
    }

    [Fact]
    public void A_password_only_step_on_a_known_site_is_ignored() =>
        Assert.Equal(new LoginSaveDecision.Ignore(), Decide("typed", [Login("a", "me@example.com", "saved")]));

    [Fact]
    public void A_username_and_a_new_password_update()
    {
        var login = Login("a", "me@example.com", "old");
        Assert.Equal(UpdateOf(login), Decide("new", [login], user: "ME@example.com"));
    }

    [Fact]
    public void An_unknown_username_adds() =>
        Assert.Equal(
            new LoginSaveDecision.Add(), Decide("pw", [Login("a", "me@example.com", "old")], user: "new@example.com"));

    [Fact]
    public void Other_sites_do_not_count() =>
        Assert.Equal(
            new LoginSaveDecision.Add(),
            Decide("new", [Login("a", "me", "old", "https://ebay.com")], current: "old"));

    // A login offered by base domain is known on another subdomain, but is never the one to overwrite.
    [Fact]
    public void A_login_of_another_subdomain_is_known_but_not_updated()
    {
        VaultItem[] items = [Login("a", "me@example.com", "x", "https://login.amazon.com")];
        Assert.Equal(new LoginSaveDecision.Unchanged(), Decide("x", items, user: "me@example.com"));
        Assert.Equal(new LoginSaveDecision.Add(), Decide("y", items, user: "me@example.com"));
    }

    [Fact]
    public void The_search_of_the_browser()
    {
        VaultItem[] items =
        [
            Login("a", "me@example.com", "x", "https://shop.example"),
            Login("b", "kid@other.test", "x"),
            Login("c", "x", "x") with { IsDeleted = true },
        ];
        string[] Found(string text, bool code = false) =>
            [.. LoginSaveRules.Search(text, code, items).Select(item => item.Id)];

        Assert.Equal(["a", "b"], Found("amazon"));
        Assert.Equal(["b"], Found("AMAZON kid"));
        Assert.Equal(["a"], Found("shop.example"));
        Assert.Empty(Found("  "));
        // A code field wants logins with a code.
        Assert.Empty(Found("amazon", code: true));
    }

    static VaultItem Signs(string id, string? user, string value) => new()
    {
        Id = id,
        Name = "Amazon " + id,
        Username = user,
        Uris = ["https://www.amazon.com"],
        CustomFields = [new CustomField("sign in with", value, CustomFieldKind.Text)],
    };

    [Theory]
    [InlineData("Google", SignInProvider.Google)]
    [InlineData(" sign in with Apple ", SignInProvider.Apple)]
    [InlineData("github", SignInProvider.GitHub)]
    [InlineData("Twitter", SignInProvider.X)]
    [InlineData("My Company SSO", null)]
    [InlineData("", null)]
    public void A_field_value_names_a_provider(string value, SignInProvider? expected) =>
        Assert.Equal(expected, SignInProviders.FromFieldValue(value));

    [Fact]
    public void Only_the_twelve_providers_are_known_and_each_reads_back()
    {
        var providers = Enum.GetValues<SignInProvider>();
        Assert.Equal(12, providers.Length);
        foreach (var provider in providers)
        {
            Assert.Equal(provider, SignInProviders.FromFieldValue(provider.DisplayName()));
            Assert.Equal(provider, SignInProviders.FromId(provider.Id()));
        }

        Assert.Null(SignInProviders.FromId("Google"));
        Assert.Null(SignInProviders.FromId("myspace"));
    }

    [Fact]
    public void An_email_is_one_short_address()
    {
        Assert.True(SignInProviders.IsEmail("me@gmail.com"));
        Assert.False(SignInProviders.IsEmail("me @gmail.com"));
        Assert.False(SignInProviders.IsEmail("not-an-email"));
        Assert.False(SignInProviders.IsEmail(new string('a', 250) + "@x.io"));
    }

    [Fact]
    public void A_sign_in_with_is_remembered_once_and_gets_its_missing_email()
    {
        LoginSaveDecision Remember(string user, params VaultItem[] items) =>
            LoginSaveRules.Decide("www.amazon.com", user, SignInProvider.Google, items);

        Assert.Equal(new LoginSaveDecision.Add(), Remember("me@example.com"));
        Assert.Equal(new LoginSaveDecision.Unchanged(), Remember("", Signs("a", "me@example.com", "Google")));
        Assert.Equal(new LoginSaveDecision.Unchanged(), Remember("ME@example.com", Signs("a", "me@example.com", "Google")));
        Assert.Equal(new LoginSaveDecision.Add(), Remember("kid@example.com", Signs("a", "me@example.com", "Google")));
        Assert.Equal(new LoginSaveDecision.Add(), Remember("me@example.com", Signs("a", "me@example.com", "Apple")));
        VaultItem[] bare = [Signs("a", null, "Google"), Signs("b", "", "Google"), Signs("c", "kid@example.com", "Google")];
        Assert.Equal(UpdateOf(bare[0]), Remember("me@example.com", bare[0]));
        Assert.Equal(UpdateOf(bare[0], bare[1]), Remember("me@example.com", bare));
    }

    [Fact]
    public void A_typed_password_never_replaces_a_sign_in_with()
    {
        VaultItem[] items = [Signs("a", "me@example.com", "Google")];
        Assert.Equal(new LoginSaveDecision.Add(), Decide("pw", items, user: "me@example.com"));
        Assert.Equal("a", Assert.Single(LoginSaveRules.Logins("amazon.com", null, items)).Id);
    }
}
