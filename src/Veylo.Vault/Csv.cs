using System.Buffers;
using System.Text;

namespace Veylo.Vault;

/// <summary>RFC 4180: quoted fields, doubled quotes, line breaks inside quotes, CRLF, LF or CR.</summary>
public static class Csv
{
    public static List<IReadOnlyList<string>> Parse(string text) => [.. Rows(text)];

    /// <summary>The rows one by one. Text that is not CSV is refused when its row is reached.</summary>
    /// <exception cref="ImportException">A quote is not closed, or stands inside a field.</exception>
    public static IEnumerable<IReadOnlyList<string>> Rows(string text)
    {
        List<string> row = [];
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            // Up to the next character that means something.
            var rest = text.AsSpan(i);
            var plain = quoted ? rest.IndexOf('"') : rest.IndexOfAny("\",\r\n");
            if (plain < 0) plain = rest.Length;
            if (plain > 0)
            {
                field.Append(rest[..plain]);
                i += plain - 1;
                continue;
            }

            var c = text[i];
            if (quoted)
            {
                if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    if (i + 1 < text.Length && text[i + 1] is not (',' or '\r' or '\n'))
                    {
                        throw new ImportException(ImportError.Unsupported);
                    }

                    quoted = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    if (field.Length != 0) throw new ImportException(ImportError.Unsupported);
                    quoted = true;
                    break;
                case ',':
                    row.Add(field.ToString());
                    field.Clear();
                    break;
                default:
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    row.Add(field.ToString());
                    field.Clear();
                    yield return row;
                    row = [with(capacity: row.Count)];
                    break;
            }
        }

        if (quoted) throw new ImportException(ImportError.Unsupported);
        if (field.Length > 0 || row.Count > 0 || text.EndsWith('"'))
        {
            row.Add(field.ToString());
            yield return row;
        }
    }

    public static void Write(IReadOnlyList<string> row, IBufferWriter<byte> file)
    {
        for (var i = 0; i < row.Count; i++)
        {
            if (i > 0) file.Write(","u8);
            Encoding.UTF8.GetBytes(Escape(row[i]), file);
        }

        file.Write("\n"u8);
    }

    private static string Escape(string value) =>
        value.AsSpan().IndexOfAny(",\"\n\r") < 0 ? value : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
