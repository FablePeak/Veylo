using Veylo.Search;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>Which Sends the Sends page lists.</summary>
public enum SendFilter
{
    All,
    Text,
    File,
    Password,
    Expiring,
    Expired,
}

public enum SendSort
{
    DeletesSoonest,
    DeletesLatest,
    NameAscending,
    NameDescending,
    FewestViews,
    MostViews,
}

public static class SendList
{
    public static IReadOnlyList<SendItem> Of(
        IEnumerable<SendItem> sends, string search, SendFilter filter, SendSort sort, DateTimeOffset now, StringComparer names)
    {
        var words = TextFold.Words(search);
        var shown = sends.Where(send => Matches(send, filter, now) && HasEvery(send, words));
        return
        [
            .. sort switch
            {
                // A Send without a date is not about to be deleted: it goes last.
                SendSort.DeletesSoonest => shown.OrderBy(send => send.DeletionDate ?? DateTimeOffset.MaxValue),
                SendSort.DeletesLatest => shown.OrderByDescending(send => send.DeletionDate ?? DateTimeOffset.MaxValue),
                SendSort.NameAscending => shown.OrderBy(send => send.Name, names),
                SendSort.NameDescending => shown.OrderByDescending(send => send.Name, names),
                SendSort.FewestViews => shown.OrderBy(send => send.AccessCount).ThenBy(send => send.Name, names),
                SendSort.MostViews => shown.OrderByDescending(send => send.AccessCount).ThenBy(send => send.Name, names),
                _ => shown,
            },
        ];
    }

    /// <summary>True when the link no longer opens because of its date or its views.</summary>
    public static bool IsOver(SendItem send, DateTimeOffset now) => send.IsExpired(now) || send.IsUsedUp;

    public static bool Includes(SendItem send, string search, SendFilter filter, DateTimeOffset now) =>
        Matches(send, filter, now) && HasEvery(send, TextFold.Words(search));

    /// <summary>
    /// The parts of the name that the search found. The list shows no other text of a Send, so a match in one marks
    /// nothing.
    /// </summary>
    public static IReadOnlyList<TextMark> Marks(SendItem send, string search) =>
        TextMark.Find(send.Name, TextFold.Words(search));

    static bool Matches(SendItem send, SendFilter filter, DateTimeOffset now) => filter switch
    {
        SendFilter.All => true,
        SendFilter.Text => send.Kind == SendKind.Text,
        SendFilter.File => send.Kind == SendKind.File,
        SendFilter.Password => send.HasPassword,
        SendFilter.Expiring => !send.Disabled && !IsOver(send, now),
        SendFilter.Expired => IsOver(send, now),
        _ => false,
    };

    static bool HasEvery(SendItem send, string[] words)
    {
        if (words.Length == 0) return true;
        var text = TextFold.Fold(string.Join(' ', send.Name, send.Notes, send.Text, send.FileName));
        return words.All(word => text.Contains(word, StringComparison.Ordinal));
    }
}
