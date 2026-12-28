namespace Veylo.Vault.Tests;

/// <summary>The tests of upstream <c>SearchFiltersTests</c>.</summary>
public sealed class SearchFiltersTests
{
    static SearchToken Type(ItemKind kind) => new SearchToken.OfType(kind);

    static SearchToken Folder(string name) => new SearchToken.Folder(name);

    static SearchToken Vault(string name) => new SearchToken.InVault(name);

    static readonly SearchToken Favorites = new SearchToken.Favorites();

    static readonly SearchToken HasCode = new SearchToken.HasCode();

    [Fact]
    public void Reads_tokens()
    {
        Assert.Equal(Type(ItemKind.Card), SearchToken.Read("type:card"));
        Assert.Equal(Type(ItemKind.Login), SearchToken.Read("TYPE:Logins"));
        Assert.Equal(Type(ItemKind.SshKey), SearchToken.Read("type:ssh-key"));
        Assert.Equal(Favorites, SearchToken.Read("is:fav"));
        Assert.Equal(HasCode, SearchToken.Read("has:otp"));
        Assert.Equal(HasCode, SearchToken.Read("has:2fa"));
        Assert.Equal(new SearchToken.HasPasskey(), SearchToken.Read("has:passkey"));
        Assert.Equal(new SearchToken.HasIssue(), SearchToken.Read("is:weak"));
        Assert.Equal(new SearchToken.HasIssue(), SearchToken.Read("is:reused"));
        Assert.Equal(Folder("Work"), SearchToken.Read("folder:Work"));
        Assert.Equal(Folder("Work"), SearchToken.Read("#Work"));
        Assert.Equal(Folder("Home Office"), SearchToken.Read("folder:\"Home Office\""));
        Assert.Equal(Vault("personal"), SearchToken.Read("vault:personal"));
        Assert.Equal(Vault("Northwind"), SearchToken.Read("in:Northwind"));
    }

    [Theory]
    [InlineData("github")]
    [InlineData("type:spaceship")]
    [InlineData("folder:")]
    [InlineData("#")]
    [InlineData("https://example.com")]
    [InlineData("is:nothing")]
    public void Plain_words_stay_text(string word) => Assert.Null(SearchToken.Read(word));

    [Fact]
    public void The_canonical_text_reads_back()
    {
        SearchToken[] all =
        [
            Type(ItemKind.Login), Type(ItemKind.Card), Type(ItemKind.Identity), Type(ItemKind.Note),
            Type(ItemKind.SshKey), Type(ItemKind.BankAccount), Type(ItemKind.DriversLicense), Type(ItemKind.Passport),
            Folder("Home Office"), Vault("Northwind"), Favorites, HasCode, new SearchToken.HasPasskey(),
            new SearchToken.HasIssue(),
        ];

        foreach (var token in all)
        {
            var word = Assert.Single(SearchToken.Words(token.Text));
            Assert.Equal(token, SearchToken.Read(word));
        }
    }

    [Fact]
    public void Splits_quoted_words()
    {
        Assert.Equal(["folder:\"Home Office\"", "bank"], SearchToken.Words("folder:\"Home Office\" bank"));
        Assert.Equal(["a", "b"], SearchToken.Words("  a   b "));
    }

    [Fact]
    public void Extracts_only_finished_tokens()
    {
        // The last word is still being typed: it stays text.
        var (tokens, text) = SearchToken.Extract("type:car");
        Assert.Empty(tokens);
        Assert.Equal("type:car", text);

        (tokens, text) = SearchToken.Extract("type:card ");
        Assert.Equal([Type(ItemKind.Card)], tokens);
        Assert.Equal("", text);

        (tokens, text) = SearchToken.Extract("git type:card has:otp hub");
        Assert.Equal([Type(ItemKind.Card), HasCode], tokens);
        Assert.Equal("git hub", text);

        (tokens, text) = SearchToken.Extract("bank ");
        Assert.Empty(tokens);
        Assert.Equal("bank ", text);

        // A quote that is not closed is not a token yet.
        Assert.Empty(SearchToken.Extract("folder:\"Home ").Tokens);

        // On Enter the last word counts too.
        (tokens, text) = SearchToken.Extract("is:fav", finishedOnly: false);
        Assert.Equal([Favorites], tokens);
        Assert.Equal("", text);

        // A token the caller turns down stays where it was typed.
        (tokens, text) = SearchToken.Extract(
            "a #Nowhere type:note b ", accepts: token => token != Folder("Nowhere"));
        Assert.Equal([Type(ItemKind.Note)], tokens);
        Assert.Equal("a #Nowhere b ", text);
    }

    [Fact]
    public void Filters_go_on_and_off()
    {
        var filters = new SearchFilters();
        Assert.True(filters.IsEmpty);
        Assert.Equal(0, filters.Count);

        filters = filters.With(Type(ItemKind.Note)).With(Favorites).With(Folder("Work")).With(Vault("x"));
        Assert.Equal(3, filters.Count);
        Assert.Equal([Type(ItemKind.Note), Folder("Work"), Favorites], filters.Tokens);

        // One type at a time: the newer one wins.
        filters = filters.With(Type(ItemKind.Card));
        Assert.Equal(ItemKind.Card, filters.Type);

        filters = filters.Without(Favorites).Without(Type(ItemKind.Card)).Without(Folder("Work"));
        Assert.True(filters.IsEmpty);
    }

    [Fact]
    public void Are_kept_in_the_settings_file()
    {
        using var folder = new TemporaryFolder();
        var store = new SettingsStore(folder.Path, new FakeProtector());
        Assert.True(store.Load().Filters.IsEmpty);
        var filters = new SearchFilters { Type = ItemKind.SshKey, Folder = "Work/Servers", HasCode = true, HasIssue = true };

        store.Save(store.Load() with { Filters = filters, SearchVault = "personal", RecentItems = ["a", "b"] });
        var saved = store.Load();

        Assert.Equal(filters, saved.Filters);
        Assert.Equal("personal", saved.SearchVault);
        Assert.Equal(["a", "b"], saved.RecentItems);
    }

    [Fact]
    public void A_folder_filter_counts_its_subfolders()
    {
        var filters = new SearchFilters { Folder = "Work" };
        bool Matches(string? folder) =>
            filters.Matches(new VaultItem { Id = "1", Name = "n", FolderName = folder }, _ => false);

        Assert.True(Matches("Work"));
        Assert.True(Matches("Work/Servers"));
        Assert.False(Matches("Workshop"));
        Assert.False(Matches(null));
    }
}
