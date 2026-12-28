using MailEdi.Application.Documents;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads labelled values and the item table from the lines of a PDF.</summary>
public static class PdfContentReader
{
    // Text starting this close to the left edge of a column header belongs to that column.
    private const double LeftAlignTolerance = 3;

    public static IReadOnlyList<OrderLine> Read(
        string fileName,
        IReadOnlyList<PdfLine> pdf,
        ItemSource source,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(source);
        ReadLabels(fileName, pdf, source, values, issues);
        var table = Table(pdf, source, issues);
        if (table.Count == 0)
        {
            issues.Add(new(IssueCode.ColumnMissing, $"{source.ItemNumberColumn}, {source.QuantityColumn}"));
            return [];
        }

        return TableReader.Read(fileName, table, source, values, issues);
    }

    /// <summary>Whether the PDF has a line with the item and the quantity column.</summary>
    public static bool HasTable(IReadOnlyList<PdfLine> pdf, ItemSource source)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        return pdf.Any(line => TableReader.IsHeader(Texts(line), source));
    }

    private static void ReadLabels(
        string fileName,
        IReadOnlyList<PdfLine> pdf,
        ItemSource source,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        foreach (var (field, label) in source.Labels ?? new Dictionary<string, string>())
        {
            var found = new List<ReadValue>();
            foreach (var line in pdf)
            {
                for (var i = 0; i < line.Segments.Count; i++)
                {
                    var text = line.Segments[i].Text;
                    if (!text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // The value follows the label directly or stands further right on the same line.
                    var value = text[label.Length..].Trim();
                    if (value.Length == 0 && i + 1 < line.Segments.Count)
                    {
                        value = line.Segments[i + 1].Text;
                    }

                    if (value.Length > 0)
                    {
                        found.Add(new(value, fileName, line.Number));
                    }
                }
            }

            FieldValues.Merge(field, found, values, issues);
        }
    }

    // The header row followed by the rows below it, over all pages. A page that repeats the header starts below it.
    // Rows below the end of the table are kept, so that an order line among them is noticed.
    private static List<TableRow> Table(IReadOnlyList<PdfLine> pdf, ItemSource source, List<Issue> issues)
    {
        var rows = new List<TableRow>();
        IReadOnlyList<PdfSegment>? header = null;
        List<string> columns = [];
        var ended = false;
        foreach (var page in pdf.GroupBy(l => l.Page))
        {
            var lines = page.ToList();
            var repeated = lines.FindIndex(l => TableReader.IsHeader(Texts(l), source));
            if (header is null && repeated < 0)
            {
                continue;
            }

            if (repeated >= 0 && header is null)
            {
                header = lines[repeated].Segments;
                columns = Texts(lines[repeated]);
                rows.Add(new(lines[repeated].Number, columns));
            }
            else if (repeated >= 0)
            {
                header = lines[repeated].Segments;
            }

            foreach (var line in lines.Skip(repeated + 1))
            {
                if (TableReader.IsHeader(Texts(line), source))
                {
                    continue;
                }

                // Decided on the line as it stands: after the cells are reordered, another one would come first.
                var ends = !ended && TableReader.IsEnd(Texts(line), source);
                var (cells, names) = Cells(line, header!);
                var row = new TableRow(line.Number, Ordered(cells, names, columns)) { EndsTable = ends };
                if (ends || ended)
                {
                    rows.Add(row);
                    ended = true;
                }
                else if (IsOrderLine(cells, names, repeated < 0, source, issues))
                {
                    rows.Add(row);
                }
            }
        }

        return rows;
    }

    private static (string[] Cells, List<string> Names) Cells(PdfLine line, IReadOnlyList<PdfSegment> header)
    {
        var cells = Enumerable.Repeat("", header.Count).ToArray();
        foreach (var segment in line.Segments)
        {
            var column = Column(segment, header);
            cells[column] = cells[column].Length == 0 ? segment.Text : $"{cells[column]} {segment.Text}";
        }

        return (cells, header.Select(h => h.Text).ToList());
    }

    private static bool IsOrderLine(string[] cells, List<string> names, bool continued, ItemSource source, List<Issue> issues)
    {
        var item = cells[names.FindIndex(n => string.Equals(n, source.ItemNumberColumn, StringComparison.OrdinalIgnoreCase))];
        var quantity = cells[names.FindIndex(n => string.Equals(n, source.QuantityColumn, StringComparison.OrdinalIgnoreCase))];

        // Neither item nor quantity: a description that runs over several lines.
        if (item.Length == 0 && quantity.Length == 0)
        {
            return false;
        }

        // Words in the item column without a quantity are page footers or remarks, not an order line.
        if (quantity.Length == 0 && item.Contains(' ', StringComparison.Ordinal))
        {
            issues.Add(new(IssueCode.RowSkipped, item));
            return false;
        }

        // A page without the header may start with a letterhead instead of the next order line.
        if (quantity.Length == 0 && continued)
        {
            issues.Add(new(IssueCode.RowUnclear, item));
        }

        return true;
    }

    // The columns of a later page may be in another order: its cells are put under the names of the first header.
    private static string[] Ordered(string[] cells, List<string> names, List<string> columns)
    {
        var unused = Enumerable.Range(0, names.Count).ToList();
        return columns.Select(column =>
        {
            var index = unused.FindIndex(i => string.Equals(names[i], column, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                return "";
            }

            var cell = cells[unused[index]];
            unused.RemoveAt(index);
            return cell;
        }).ToArray();
    }

    private static int Column(PdfSegment segment, IReadOnlyList<PdfSegment> header)
    {
        for (var i = 0; i < header.Count; i++)
        {
            if (Math.Abs(header[i].Left - segment.Left) <= LeftAlignTolerance)
            {
                return i;
            }
        }

        // Otherwise the column it overlaps most, or the nearest one (right-aligned and centred cells).
        return Enumerable.Range(0, header.Count)
            .MaxBy(i => Math.Min(header[i].Right, segment.Right) - Math.Max(header[i].Left, segment.Left));
    }

    private static List<string> Texts(PdfLine line) => line.Segments.Select(s => s.Text).ToList();
}
