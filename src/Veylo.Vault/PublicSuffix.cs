using System.Text;

namespace Veylo.Vault;

/// <summary>
/// The part of a host that one owner registered (login.example.co.uk gives example.co.uk), by the Public Suffix List
/// with its private section: alice.github.io and bob.github.io belong to different people.
/// </summary>
public static class PublicSuffix
{
    /// <summary>One rule per line, sorted bytewise, searched in place.</summary>
    private static readonly Lazy<byte[]> s_rules = new(Load);

    /// <summary>Null for an IP address, a single name (localhost) or a public suffix itself.</summary>
    public static string? BaseDomain(string host)
    {
        if (host.Contains(':'))
        {
            return null;
        }

        var labels = host.ToLowerInvariant().Split('.');
        if (labels.Length < 2 || labels.Any(label => label.Length == 0) || labels[^1].All(char.IsDigit))
        {
            return null;
        }

        // The longest rule wins. With none, the last label is the suffix.
        var suffixStart = labels.Length - 1;
        for (var index = 0; index < labels.Length; index++)
        {
            var candidate = string.Join('.', labels[index..]);
            if (Contains("!" + candidate))
            {
                suffixStart = index + 1;
                break;
            }

            if (Contains(candidate) || (index + 1 < labels.Length && Contains("*." + string.Join('.', labels[(index + 1)..]))))
            {
                suffixStart = index;
                break;
            }
        }

        return suffixStart > 0 ? string.Join('.', labels[(suffixStart - 1)..]) : null;
    }

    private static bool Contains(string rule)
    {
        ReadOnlySpan<byte> rules = s_rules.Value;
        var wanted = Encoding.UTF8.GetBytes(rule);
        var low = 0;
        var high = rules.Length; // Always at the start of a line.
        while (low < high)
        {
            var start = (low + high) / 2;
            while (start > low && rules[start - 1] != (byte)'\n')
            {
                start--;
            }

            var end = start;
            while (end < high && rules[end] != (byte)'\n')
            {
                end++;
            }

            var comparison = rules[start..end].SequenceCompareTo(wanted);
            if (comparison == 0)
            {
                return true;
            }

            if (comparison < 0)
            {
                low = end + 1;
            }
            else
            {
                high = start;
            }
        }

        return false;
    }

    private static byte[] Load()
    {
        using var stream = typeof(PublicSuffix).Assembly.GetManifestResourceStream("public_suffixes.txt")
            ?? throw new InvalidOperationException("The public suffix list is not embedded.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
