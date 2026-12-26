using Veylo.Updates;

namespace Veylo.State;

/// <summary>What is known about a newer version.</summary>
public closed record UpdateState
{
    private UpdateState()
    {
    }

    /// <summary>Nothing was asked yet.</summary>
    public sealed record Unknown : UpdateState;

    public sealed record Checking : UpdateState;

    /// <summary>The version that runs is the latest.</summary>
    public sealed record UpToDate : UpdateState;

    public sealed record Available(UpdateRelease Release) : UpdateState;

    public sealed record Downloading(UpdateRelease Release, int Percent) : UpdateState;

    /// <summary>The new version is in place and starts as soon as this one has closed.</summary>
    public sealed record Restarting(UpdateRelease Release) : UpdateState;

    /// <param name="Release">The version that could not be installed; null when looking for one failed.</param>
    public sealed record Failed(UpdateProblem Problem, UpdateRelease? Release) : UpdateState;
}

/// <summary>Looks for a newer version, and installs it when the user asks for that.</summary>
public sealed partial class AppModel
{
    static readonly TimeSpan FirstUpdateCheck = TimeSpan.FromSeconds(10);
    static readonly TimeSpan UpdateCheckEvery = TimeSpan.FromDays(1);

    ITimer? _updateWatch;
    bool _lookingForUpdate;

    public UpdateState Update { get; private set; } = new UpdateState.Unknown();

    /// <summary>The newer version that can be installed now, if one is known.</summary>
    public UpdateRelease? NewVersion => Update switch
    {
        UpdateState.Available available => available.Release,
        UpdateState.Failed failed => failed.Release,
        UpdateState.Unknown or UpdateState.Checking or UpdateState.UpToDate or UpdateState.Downloading
            or UpdateState.Restarting => null,
    };

    /// <summary>False in the demo, which makes no network call.</summary>
    public bool CanUpdate => _services is { Updates: not null, Program: not null };

    /// <summary>Whether the app looks for a newer version by itself. It never installs one by itself.</summary>
    public bool ChecksForUpdates => _settings.CheckForUpdates;

    public void SetChecksForUpdates(bool check)
    {
        Change(_settings with { CheckForUpdates = check });
        if (check) _ = LookForUpdateAsync(quietly: true);
    }

    void StartUpdateWatch(SynchronizationContext? ui)
    {
        if (!CanUpdate) return;
        _updateWatch = _services.Time.CreateTimer(
            _ => Run(ui, () => { if (ChecksForUpdates) _ = LookForUpdateAsync(quietly: true); }),
            null, FirstUpdateCheck, UpdateCheckEvery);
    }

    /// <summary>Asks GitHub for the latest release and says what came of it.</summary>
    public Task CheckForUpdatesAsync() => LookForUpdateAsync(quietly: false);

    /// <param name="quietly">Only a newer version is worth a word; being offline is not.</param>
    async Task LookForUpdateAsync(bool quietly)
    {
        if (_services.Updates is not { } feed || !CanUpdate || _lookingForUpdate
            || Update is UpdateState.Downloading or UpdateState.Restarting)
        {
            return;
        }

        _lookingForUpdate = true;
        if (!quietly) Tell(new UpdateState.Checking());
        try
        {
            var release = await feed.CheckAsync(AppVersion.Current);
            if (release is not null) Tell(new UpdateState.Available(release));
            else if (!quietly) Tell(new UpdateState.UpToDate());
        }
        catch (UpdateException error)
        {
            if (!quietly || Update is UpdateState.Checking) Tell(new UpdateState.Failed(error.Problem, null));
        }
        finally
        {
            _lookingForUpdate = false;
        }
    }

    /// <summary>Downloads and checks the newer version, puts it in the place of this one and starts it.</summary>
    public async Task InstallUpdateAsync()
    {
        if (NewVersion is not { } release || _services is not { Updates: { } feed, Program: { } program }) return;
        Tell(new UpdateState.Downloading(release, 0));
        try
        {
            var contents = await feed.DownloadAsync(release, percent => Tell(new UpdateState.Downloading(release, percent)));
            await Task.Run(() => program.Replace(contents));
        }
        catch (UpdateException error)
        {
            Tell(new UpdateState.Failed(error.Problem, release));
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Tell(new UpdateState.Failed(UpdateProblem.NotReplaced, release));
            return;
        }

        Tell(new UpdateState.Restarting(release));
        program.Restart();
    }

    void Tell(UpdateState update)
    {
        Update = update;
        Touch();
    }
}
