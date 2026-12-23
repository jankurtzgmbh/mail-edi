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
    private static List<TableRow> Table(IReadOnlyList<PdfLine> pdf, ItemSource source, List<Issue> issues)
    {
        var rows = new List<TableRow>();
        IReadOnlyList<PdfSegment>? header = null;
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
                rows.Add(new(lines[repeated].Number, Texts(lines[repeated])));
            }
            else if (repeated >= 0)
            {
                header = lines[repeated].Segments;
            }

            foreach (var line in lines.Skip(repeated + 1))
            {
                if (TableReader.IsEnd(Texts(line), source))
                {
                    return rows;
                }

                if (!TableReader.IsHeader(Texts(line), source))
                {
                    Add(rows, line, header!, source, issues);
                }
            }
        }

        return rows;
    }

    private static void Add(
        List<TableRow> rows,
        PdfLine line,
        IReadOnlyList<PdfSegment> header,
        ItemSource source,
        List<Issue> issues)
    {
        var cells = Enumerable.Repeat("", header.Count).ToArray();
        foreach (var segment in line.Segments)
        {
            var column = Column(segment, header);
            cells[column] = cells[column].Length == 0 ? segment.Text : $"{cells[column]} {segment.Text}";
        }

        var names = header.Select(h => h.Text).ToList();
        var item = cells[names.FindIndex(n => string.Equals(n, source.ItemNumberColumn, StringComparison.OrdinalIgnoreCase))];
        var quantity = cells[names.FindIndex(n => string.Equals(n, source.QuantityColumn, StringComparison.OrdinalIgnoreCase))];

        // Neither item nor quantity: a description that runs over several lines.
        if (item.Length == 0 && quantity.Length == 0)
        {
            return;
        }

        // Words in the item column without a quantity are page footers or remarks, not an order line.
        if (quantity.Length == 0 && item.Contains(' ', StringComparison.Ordinal))
        {
            issues.Add(new(IssueCode.RowSkipped, item));
            return;
        }

        rows.Add(new(line.Number, cells));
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
