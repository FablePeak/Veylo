using System.Globalization;
using System.Reflection;

namespace Veylo.Updates;

/// <summary>A version such as 1.2.3 or 1.2.3-beta.1, ordered as Semantic Versioning orders them.</summary>
public sealed record AppVersion(int Major, int Minor, int Patch, string Preview = "") : IComparable<AppVersion>
{
    /// <summary>What this build was stamped with, without the commit that may follow a "+".</summary>
    public static AppVersion Current { get; } =
        Parse(typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion)
        ?? new(0, 0, 0);

    /// <summary>Reads a version or a release's tag, which has a "v" before it; null when it is neither.</summary>
    public static AppVersion? Parse(string? text)
    {
        if (text is null) return null;
        var version = text.Split('+')[0];
        if (version.StartsWith('v')) version = version[1..];
        var dash = version.IndexOf('-', StringComparison.Ordinal);
        var preview = dash < 0 ? "" : version[(dash + 1)..];
        var numbers = (dash < 0 ? version : version[..dash]).Split('.');
        return numbers.Length == 3 && (dash < 0 || preview.Length > 0)
            && Number(numbers[0]) is { } major && Number(numbers[1]) is { } minor && Number(numbers[2]) is { } patch
            ? new(major, minor, patch, preview)
            : null;
    }

    static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        var order = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (order != 0 || Preview == other.Preview) return order;
        // The finished version comes after its previews.
        if (Preview.Length == 0) return 1;
        if (other.Preview.Length == 0) return -1;

        var (mine, theirs) = (Preview.Split('.'), other.Preview.Split('.'));
        for (var i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
        {
            order = (Number(mine[i]), Number(theirs[i])) switch
            {
                ({ } a, { } b) => a.CompareTo(b),
                ({ }, null) => -1,
                (null, { }) => 1,
                _ => string.CompareOrdinal(mine[i], theirs[i]),
            };
            if (order != 0) return order;
        }

        return mine.Length.CompareTo(theirs.Length);
    }

    public override string ToString() => $"{Major}.{Minor}.{Patch}{(Preview.Length > 0 ? "-" + Preview : "")}";
}
