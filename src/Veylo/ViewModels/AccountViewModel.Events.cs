using System.Globalization;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>One line of an event log.</summary>
public sealed record EventRow(int Index, string When, string Who, string What, string Where);

public sealed partial class AccountViewModel
{
    public static readonly IReadOnlyList<int> EventDays = [1, 7, 30];

    public IReadOnlyList<Grouping> Organizations => Session.Organizations;

    public string? Organization { get; private set; }

    public int Days { get; private set; } = 7;

    /// <summary>The shown organization's events; null until read.</summary>
    public IReadOnlyList<EventRow>? Events { get; private set; }

    public bool LoadingEvents { get; private set; }

    public async Task ShowEventsAsync(string? organizationId, int days)
    {
        Organization = organizationId;
        Days = days;
        Events = null;
        Problem = "";
        if (organizationId is null)
        {
            Touch();
            return;
        }

        LoadingEvents = true;
        Touch();
        IReadOnlyList<EventRow>? rows = null;
        var problem = "";
        try
        {
            var (events, names) = await Session.EventsAsync(organizationId, days);
            rows = [.. events.OrderByDescending(e => e.Date, StringComparer.Ordinal).Select((e, index) => Row(index, e, names))];
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 400 or 401 or 403 or 404 })
        {
            problem = T.EventLogNotAllowed;
        }
        catch (Exception error) when (IsExpected(error))
        {
            problem = Describe(error);
        }

        // Another organization or period was chosen meanwhile.
        if (IsGone || Organization != organizationId || Days != days) return;
        Events = rows;
        Problem = problem;
        LoadingEvents = false;
        Touch();
    }

    EventRow Row(int index, OrgEvent e, IReadOnlyDictionary<string, string> names)
    {
        var who = e.ActingUserId is { } user && names.TryGetValue(user, out var name) ? name
            : e.MemberId is { } member && names.TryGetValue(member, out var other) ? other : "";
        var when = DateTimeOffset.TryParse(e.Date, CultureInfo.InvariantCulture, out var at)
            ? at.ToLocalTime().ToString("g", T.Culture)
            : e.Date;
        var item = e.CipherId is { } cipher && Session.Items.FirstOrDefault(i => i.Id == cipher) is { } found ? found.Name : "";
        var what = item.Length > 0 ? $"{T.EventName(e.Type)}: {item}" : T.EventName(e.Type);
        return new EventRow(index, when, who, what, e.IpAddress ?? "");
    }
}
