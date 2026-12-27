using System.Text;

namespace Veylo.Vault;

/// <summary>RFC 4180: quoted fields, doubled quotes, line breaks inside quotes, CRLF, LF or CR.</summary>
public static class Csv
{
    public static List<IReadOnlyList<string>> Parse(string text)
    {
        List<IReadOnlyList<string>> rows = [];
        List<string> row = [];
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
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
                case '\r' or '\n':
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    row.Add(field.ToString());
                    rows.Add(row);
                    row = [];
                    field.Clear();
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (quoted) throw new ImportException(ImportError.Unsupported);
        if (field.Length > 0 || row.Count > 0 || text.EndsWith('"'))
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    public static string Write(IEnumerable<IReadOnlyList<string>> rows) =>
        string.Join('\n', rows.Select(row => string.Join(',', row.Select(Escape)))) + "\n";

    private static string Escape(string value) =>
        value.AsSpan().IndexOfAny(",\"\n\r") < 0 ? value : "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
