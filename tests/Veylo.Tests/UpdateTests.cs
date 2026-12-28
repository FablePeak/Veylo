using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Bridge;
using Veylo.Services;
using Veylo.State;
using Veylo.Updates;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.ViewModels;

namespace Veylo.Tests;

public sealed class AppVersionTests
{
    [Fact]
    public void Versions_are_ordered_as_semantic_versioning_orders_them()
    {
        string[] order =
        [
            "0.1.0-alpha", "0.1.0-alpha.1", "0.1.0-alpha.beta", "0.1.0-beta.2", "0.1.0-beta.11", "0.1.0", "0.1.1", "0.2.0",
            "0.10.0", "1.0.0",
        ];
        var versions = order.Select(text => AppVersion.Parse(text)!).ToList();
        Assert.Equal(order, versions.OrderDescending().Reverse().Select(version => version.ToString()));
        Assert.Equal(0, AppVersion.Parse("v1.2.3")!.CompareTo(AppVersion.Parse("1.2.3+commit")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.3-")]
    [InlineData("-1.2.3")]
    [InlineData("nightly")]
    public void Other_texts_are_no_version(string? text) => Assert.Null(AppVersion.Parse(text));
}

/// <summary>Replacing a program that runs.</summary>
public sealed class ProgramFilesTests : IDisposable
{
    readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    string Program => Path.Combine(_folder.Path, "Veylo.Desktop.exe");

    [Fact]
    public void A_program_that_runs_is_replaced_and_its_old_file_goes_later()
    {
        File.WriteAllText(Program, "old");
        // Windows holds the file of a running program this way.
        using (new FileStream(Program, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            ProgramFiles.Replace(Program, "new"u8);
            Assert.Equal("new", File.ReadAllText(Program));
        }

        ProgramFiles.RemoveOld(Program);
        Assert.Equal([Program], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void The_program_stays_when_it_cannot_be_replaced()
    {
        File.WriteAllText(Program, "old");
        using (new FileStream(Program, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => ProgramFiles.Replace(Program, "new"u8));
        }

        Assert.Equal("old", File.ReadAllText(Program));
        Assert.Equal([Program], Directory.GetFiles(_folder.Path));
    }
}

/// <summary>Looking for a newer version, downloading it and putting it in place.</summary>
public sealed class UpdateTests : IDisposable
{
    static readonly byte[] NewProgram = Encoding.UTF8.GetBytes("made-up program " + new string('x', 600_000));

    readonly TemporaryFolder _folder = new();
    readonly ManualTime _time = new();
    readonly FakeGitHub _github = new();
    readonly FakeProgram _program = new();
    PageHost? _page;

    public void Dispose()
    {
        _page?.Dispose();
        _folder.Dispose();
    }

    PageHost Page()
    {
        var app = new AppModel(new AppServices
        {
            Sessions = new()
            {
                Store = new AccountStore(_folder.Path, new MemorySecretStore(), new FakeProtector()),
                MakeClient = (_, _) => throw new InvalidOperationException("These tests make no request."),
            },
            Time = _time,
            Settings = new SettingsStore(_folder.Path, new FakeProtector()),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
            Clipboard = new FakeClipboard(),
            Updates = new UpdateFeed(_github),
            Program = _program,
        });
        app.Start();
        return _page = new PageHost(app);
    }

    PageHost About()
    {
        var page = Page();
        page.OpenSettings(SettingsSection.About);
        return page;
    }

    static string Status(PageHost page) => page.ById("update-status").TextContent;

    [Fact]
    public void A_newer_version_is_named_and_installed_only_when_asked()
    {
        var page = About();
        Assert.False(page.Has("update-status"));
        Assert.False(page.Has("update-install"));

        page.Click("update-check");
        page.WaitFor(() => page.Has("update-install"));
        Assert.Equal("Version 9.0.0 is available.", Status(page));
        Assert.Equal([UpdateFeed.Latest], _github.Asked);
        Assert.Null(_program.Contents);

        page.Click("update-install");
        page.WaitFor(() => _program.Restarts == 1);
        Assert.Equal(NewProgram, _program.Contents);
        Assert.Equal(2, _github.Asked.Count);
        Assert.IsType<UpdateState.Restarting>(page.App.Update);
        Assert.True(page.IsDisabled("update-check"));
    }

    [Theory]
    [InlineData("v0.0.1")]
    [InlineData("current")]
    public void The_same_or_an_older_version_is_not_offered(string tag)
    {
        _github.Tag = tag == "current" ? "v" + AppVersion.Current : tag;
        var page = About();
        page.Click("update-check");
        page.WaitFor(() => page.App.Update is UpdateState.UpToDate);
        Assert.Equal("This is the latest version.", Status(page));
        Assert.False(page.Has("update-install"));
    }

    [Fact]
    public void A_download_that_is_another_file_is_not_put_in_place()
    {
        _github.Program = [.. NewProgram[..^1], (byte)'y'];
        var page = About();
        page.Click("update-check");
        page.WaitFor(() => page.Has("update-install"));
        page.Click("update-install");
        page.WaitFor(() => page.App.Update is UpdateState.Failed);

        Assert.Equal("The download is not the file the release names. Nothing was changed.", Status(page));
        Assert.Null(_program.Contents);
        Assert.Equal(0, _program.Restarts);
        // It can be tried again, or fetched by hand.
        Assert.True(page.Has("update-install"));
        Assert.True(page.Has("update-page"));
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_said_so_and_nothing_restarts()
    {
        _program.Refuses = true;
        var page = About();
        page.Click("update-check");
        page.WaitFor(() => page.Has("update-install"));
        page.Click("update-install");
        page.WaitFor(() => page.App.Update is UpdateState.Failed);

        Assert.StartsWith("Veylo cannot write to its own folder.", Status(page));
        Assert.Equal(0, _program.Restarts);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, UpdateProblem.NoRelease)]
    [InlineData(HttpStatusCode.Forbidden, UpdateProblem.NoConnection)]
    public async Task An_answer_without_a_release_is_a_problem(HttpStatusCode code, UpdateProblem problem)
    {
        _github.Code = code;
        var error = await Assert.ThrowsAsync<UpdateException>(() => new UpdateFeed(_github).CheckAsync(new(0, 1, 0)));
        Assert.Equal(problem, error.Problem);
    }

    [Theory]
    [InlineData("https://example.com/Veylo.exe", "sha256:00")]
    [InlineData("https://github.com/someone/else/releases/download/v9.0.0/Veylo-9.0.0-win-x64.exe", "sha256:00")]
    [InlineData(null, null)]
    [InlineData(null, "md5:00")]
    public async Task A_program_from_elsewhere_or_without_its_hash_is_refused(string? address, string? digest)
    {
        _github.Address = address ?? _github.Address;
        _github.Digest = digest;
        var error = await Assert.ThrowsAsync<UpdateException>(() => new UpdateFeed(_github).CheckAsync(new(0, 1, 0)));
        Assert.Equal(UpdateProblem.BadDownload, error.Problem);
    }

    [Fact]
    public void It_looks_by_itself_once_a_day_and_keeps_quiet_about_a_failure()
    {
        _github.Code = HttpStatusCode.NotFound;
        var page = Page();
        Assert.Empty(_github.Asked);

        _time.Advance(TimeSpan.FromSeconds(10));
        page.WaitFor(() => _github.Asked.Count == 1);
        page.Settle();
        Assert.IsType<UpdateState.Unknown>(page.App.Update);

        _github.Code = HttpStatusCode.OK;
        _time.Advance(TimeSpan.FromDays(1));
        page.WaitFor(() => page.App.Update is UpdateState.Available);
        Assert.Null(_program.Contents);
    }

    [Fact]
    public void Turned_off_it_asks_nothing_by_itself_and_stays_off()
    {
        var page = About();
        page.Click("update-daily");
        Assert.False(page.App.ChecksForUpdates);
        Assert.False(new SettingsStore(_folder.Path, new FakeProtector()).Load().CheckForUpdates);

        _time.Advance(TimeSpan.FromDays(2));
        page.Settle();
        Assert.Empty(_github.Asked);
    }

    [Fact]
    public void The_demo_asks_nothing_and_says_so()
    {
        var app = new AppModel(new AppServices { DemoSources = [new FakeVaultSource()], Time = _time });
        app.Start();
        var page = _page = new PageHost(app);
        page.OpenSettings(SettingsSection.About);
        Assert.True(page.IsDisabled("update-check"));
        Assert.Contains("The demo makes no network call", page.Text);
    }

    [Fact]
    public void The_vault_page_points_to_a_newer_version()
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [new FakeVaultSource()], Time = _time, Updates = new UpdateFeed(_github), Program = _program,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        var page = _page = new PageHost(app);
        Assert.False(page.Has("update-available"));

        _ = app.CheckForUpdatesAsync();
        page.WaitFor(() => page.Has("update-available"));
        Assert.Contains("Update to 9.0.0", page.ById("update-available").TextContent);

        page.Click("update-available");
        Assert.True(page.Has("update-install"));
    }

    sealed class FakeProgram : IProgram
    {
        public byte[]? Contents { get; private set; }

        public int Restarts { get; private set; }

        public bool Refuses { get; set; }

        public void Replace(byte[] contents)
        {
            if (Refuses) throw new UnauthorizedAccessException();
            Contents = contents;
        }

        public void Restart() => Restarts++;
    }

    sealed class FakeGitHub : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;

        public string Tag { get; set; } = "v9.0.0";

        public string Address { get; set; } = "https://github.com/FablePeak/Veylo/releases/download/v9.0.0/Veylo-9.0.0-win-x64.exe";

        public string? Digest { get; set; } = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(NewProgram));

        public byte[] Program { get; set; } = NewProgram;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add(request.RequestUri!);
            // Nothing that tells users or versions apart goes out.
            Assert.Equal("Veylo", request.Headers.UserAgent.ToString());
            Assert.Single(request.Headers);
            var release = new JsonObject
            {
                ["tag_name"] = Tag,
                ["assets"] = new JsonArray(
                    new JsonObject { ["name"] = "Veylo-9.0.0-win-x64.zip" },
                    new JsonObject
                    {
                        ["name"] = "Veylo-9.0.0-win-x64.exe", ["browser_download_url"] = Address, ["size"] = Program.Length,
                        ["digest"] = Digest,
                    }),
            };
            return Task.FromResult(new HttpResponseMessage(Code)
            {
                Content = request.RequestUri == UpdateFeed.Latest
                    ? new StringContent(release.ToJsonString())
                    : new ByteArrayContent(Program),
            });
        }
    }
}
