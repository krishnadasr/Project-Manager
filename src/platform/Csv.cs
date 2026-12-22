using System.Text;

namespace Platform;

/// <summary>CSV writing and reading, RFC 4180, safe to open in a spreadsheet.</summary>
public static class Csv
{
    /// <summary>One cell: quoted, and a leading = + - @ is defused with ' so a spreadsheet never runs it as a formula.</summary>
    /// <param name="value">The raw value.</param>
    public static string Cell(string? value)
    {
        var v = value is { Length: > 0 } && "=+-@\t\r".Contains(value[0]) ? "'" + value : value ?? "";
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>Takes back the ' that <see cref="Cell"/> added, so our own export imports unchanged.</summary>
    /// <param name="value">A cell from a file.</param>
    public static string Unescape(string value) => value.Length > 1 && value[0] == '\'' && "=+-@".Contains(value[1]) ? value[1..] : value;

    /// <summary>One line, with the line break.</summary>
    /// <param name="cells">Raw values.</param>
    public static string Line(IEnumerable<string?> cells) => string.Join(',', cells.Select(Cell)) + "\r\n";

    /// <summary>UTF-8 with a byte-order mark, so Excel reads accents right.</summary>
    /// <param name="text">The CSV text.</param>
    public static byte[] Bytes(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];

    /// <summary>Parses CSV text into rows (quotes, doubled quotes, line breaks inside quotes). The separator is a comma, or a semicolon when the first line has more of those. Blank lines are skipped.</summary>
    /// <param name="text">The file's text.</param>
    public static List<string[]> Parse(string text)
    {
        text = text.TrimStart('\uFEFF');
        var first = text.AsSpan(0, text.IndexOf('\n') is var n and >= 0 ? n : text.Length);
        var separator = first.Count(';') > first.Count(',') ? ';' : ',';
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        void EndRow()
        {
            row.Add(cell.ToString());
            cell.Clear();
            if (row.Any(c => c.Length > 0))
            {
                rows.Add([.. row]);
            }

            row.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == separator)
            {
                row.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                EndRow();
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        EndRow();
        return rows;
    }
}
