namespace Veylo.Views;

static class ToolTipFor
{
    /// <summary>The whole name for a heading that may cut it off: nothing for one that always fits in two lines.</summary>
    public static string? Heading(string name) => name.Length > 20 ? name : null;
}
