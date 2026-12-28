using AwAUI;
using AwAUI.UI;
using Veylo.Search;

namespace Veylo.Views;

/// <summary>What the lists mark, and whether for a dark window. Null for <paramref name="For"/>: nothing is searched for.</summary>
public sealed record SearchLook(ISearchMatch? For, bool Dark)
{
    // The marks are painted over the text and take no variable of the style sheet. Each has the color of the ground and
    // of the letters, so that a muted text, a selected row and the high contrast theme all stay readable.
    static readonly (Color Ground, Color Letters) Light = (Color.FromRgb(0xFF, 0xDF, 0x85), Color.FromRgb(0x12, 0x15, 0x1F));
    static readonly (Color Ground, Color Letters) Night = (Color.FromRgb(0x7A, 0x5F, 0x14), Color.FromRgb(0xFF, 0xF6, 0xDC));

    public static IReadOnlyList<TextHighlightSpan>? Spans(IReadOnlyList<TextMark> marks, bool dark)
    {
        if (marks.Count == 0) return null;
        var (ground, letters) = dark ? Night : Light;
        var spans = new TextHighlightSpan[marks.Count];
        for (var i = 0; i < spans.Length; i++) spans[i] = new TextHighlightSpan(marks[i].Start, marks[i].End, ground, letters);
        return spans;
    }
}
