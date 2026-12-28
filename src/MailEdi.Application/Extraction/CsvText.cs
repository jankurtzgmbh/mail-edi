using System.Text;

using MailEdi.Application.Documents;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Splits CSV text with quoted cells into rows. Empty rows are left out. A quoted cell that is not closed, or goes on
/// after its closing quote, throws <see cref="DocumentException"/>: rows would be lost in it without a trace.
/// </summary>
public static class CsvText
{
    public static IReadOnlyList<TableRow> Parse(string text, char delimiter)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<TableRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var closed = false;
        var line = 1;
        var rowStart = 1;

        void EndRow()
        {
            cells.Add(cell.ToString().Trim());
            cell.Clear();
            closed = false;
            if (cells.Any(c => c.Length > 0))
            {
                rows.Add(new(rowStart, cells.ToList()));
            }

            cells.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
            }

            if (quoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append(text[++i]);
                }
                else if (i + 1 == text.Length || text[i + 1] == delimiter || char.IsWhiteSpace(text[i + 1]))
                {
                    quoted = false;
                    closed = true;
                }
                else
                {
                    throw new DocumentException($"Line {line}: text after a closing quote.");
                }
            }
            else if (c == '"' && cell.Length == 0 && !closed)
            {
                quoted = true;
            }
            else if (c == delimiter)
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                closed = false;
            }
            else if (c == '\n')
            {
                EndRow();
                rowStart = line;
            }
            else if (closed && !char.IsWhiteSpace(c))
            {
                throw new DocumentException($"Line {line}: text after a closing quote.");
            }
            else if (c != '\r' && !closed)
            {
                cell.Append(c);
            }
        }

        if (quoted)
        {
            throw new DocumentException($"Line {rowStart}: a quoted cell is not closed.");
        }

        EndRow();
        return rows;
    }
}
