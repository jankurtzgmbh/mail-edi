using System.Text.RegularExpressions;
using MailEdi.Application.Documents;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads labelled values and the item table from the lines of a PDF.</summary>
public static class PdfContentReader
{
    // Text starting this close to the left edge of a column header belongs to that column.
    private const double LeftAlignTolerance = 3;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex PostAndCity = new(
        @"^(?<post>(?:[A-Za-z]{1,3}\s*-\s*)?\d{4,6}(?:\s?[A-Z]{2}\b)?)\s+(?<city>\D.*)$", RegexOptions.CultureInvariant, Timeout);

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
        if (source.AddressBlock is { } address)
        {
            ReadAddressBlock(fileName, pdf, address, values, issues);
        }

        if (source.Shops is { } shops)
        {
            NoteShop(pdf, shops, issues);
        }

        var table = Table(pdf, source, issues);
        if (table.Count == 0)
        {
            issues.Add(new(IssueCode.ColumnMissing, $"{source.ItemNumberColumn}, {source.QuantityColumn}"));
            return [];
        }

        if (source.PositionColumn is { } positions && !table[0].Cells.Contains(positions, StringComparer.OrdinalIgnoreCase))
        {
            issues.Add(new(IssueCode.ColumnMissing, positions));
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

    // Exactly one shop must be named, on however many pages.
    private static void NoteShop(IReadOnlyList<PdfLine> pdf, IReadOnlyDictionary<string, string> shops, List<Issue> issues)
    {
        var codes = pdf
            .Select(line => string.Join(' ', Texts(line)))
            .SelectMany(text => shops.Where(s => string.Equals(s.Key, text, StringComparison.OrdinalIgnoreCase)))
            .Select(s => s.Value)
            .Distinct()
            .ToList();
        issues.Add(codes.Count == 1
            ? new(IssueCode.Shop, codes[0])
            : new(IssueCode.ShopUnclear, string.Join(", ", codes.Count == 0 ? shops.Values.Distinct() : codes)));
    }

    // The lines below the anchor that start where it starts and follow each other without a gap. The name may take several
    // lines; any other shape is not guessed at.
    private static void ReadAddressBlock(
        string fileName,
        IReadOnlyList<PdfLine> pdf,
        AddressBlock address,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        var anchors = pdf
            .Where(l => l.Page == 1)
            .SelectMany(l => l.Segments
                .Where(s => s.Text.StartsWith(address.After, StringComparison.OrdinalIgnoreCase))
                .Select(s => (Line: l, Segment: s)))
            .ToList();
        var block = anchors.Count == 1 ? Block(pdf, anchors[0].Line, anchors[0].Segment) : [];

        // Read from the bottom: an optional country, postcode with city, street, and above it the name.
        var hasCountry = block.Count > 0 && !PostAndCity.IsMatch(block[^1].Text);
        var postLine = block.Count - (hasCountry ? 2 : 1);
        var postAndCity = postLine >= 2 ? PostAndCity.Match(block[postLine].Text) : Match.Empty;
        var post = postAndCity.Groups["post"].Value;

        // With several lines above, the one taken as the street needs a house number: otherwise a floor or a
        // building below the street would move the street into the name. Without a country line the default of the
        // partner applies, so the postcode must be one of that country.
        if (!postAndCity.Success
            || (postLine > 2 && !block[postLine - 1].Text.Any(char.IsAsciiDigit))
            || (!hasCountry && !Regex.IsMatch(post, $"^(?:{address.PostCodePattern})$", RegexOptions.CultureInvariant, Timeout)))
        {
            issues.Add(new(IssueCode.AddressBlockUnclear, address.After));
            return;
        }

        void Take(string field, string value, int line) =>
            FieldValues.Merge(field, [new ReadValue(value, fileName, line)], values, issues);
        Take(OrderFields.Name, string.Join('\n', block.Take(postLine - 1).Select(l => l.Text)), block[0].Line);
        Take(OrderFields.Street, block[postLine - 1].Text, block[postLine - 1].Line);
        Take(OrderFields.PostCode, post, block[postLine].Line);
        Take(OrderFields.City, postAndCity.Groups["city"].Value, block[postLine].Line);
        if (hasCountry)
        {
            Take(OrderFields.Country, block[^1].Text, block[^1].Line);
        }
    }

    // Text further right than the anchor reaches, such as dates beside the address, does not belong to the block.
    private static List<(string Text, int Line)> Block(IReadOnlyList<PdfLine> pdf, PdfLine anchor, PdfSegment start)
    {
        var block = new List<(string Text, int Line)>();
        PdfLinePlace? previous = null;
        foreach (var line in pdf.Where(l => l.Page == anchor.Page && l.Number > anchor.Number))
        {
            var segments = line.Segments.Where(s => s.Left >= start.Left - LeftAlignTolerance && s.Left < start.Right).ToList();
            if (segments.Count == 0)
            {
                continue;
            }

            // Without the place of a line, on a rotated or cut page, the end of the block cannot be told.
            if (line.Place is not { } place)
            {
                return [];
            }

            if (previous is not null && place.Top - previous.Bottom > 2 * (previous.Bottom - previous.Top))
            {
                break;
            }

            if (Math.Abs(segments[0].Left - start.Left) > LeftAlignTolerance)
            {
                return [];
            }

            block.Add((string.Join(' ', segments.Select(s => s.Text)), line.Number));
            previous = place;
        }

        return block;
    }

    // The header row followed by the rows below it, over all pages. A page that repeats the header starts below it.
    // Rows below the end of the table are kept, so that an order line among them is noticed.
    private static List<TableRow> Table(IReadOnlyList<PdfLine> pdf, ItemSource source, List<Issue> issues)
    {
        var rows = new List<TableRow>();
        IReadOnlyList<PdfSegment>? header = null;
        List<string> columns = [];
        var ended = false;

        // The values behind the item number label, for each order line by its index in rows.
        var numbers = new Dictionary<int, List<string>>();
        int? position = null;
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
                    continue;
                }

                // A line with the item number and nothing in the item column belongs to the position above, wherever its
                // value stands.
                var number = LabelledItemNumber(line, source);
                var itemColumn = names.FindIndex(n => string.Equals(n, source.ItemNumberColumn, StringComparison.OrdinalIgnoreCase));
                if ((number is null || cells[itemColumn].Length > 0) && IsOrderLine(cells, names, repeated < 0, source, issues))
                {
                    position = rows.Count;
                    rows.Add(row);
                    numbers[rows.Count - 1] = [];
                }

                if (number is not null)
                {
                    if (position is { } index)
                    {
                        numbers[index].Add(number);
                    }
                    else
                    {
                        issues.Add(new(IssueCode.RowUnclear, number));
                    }
                }
            }
        }

        if (source.ItemNumberLabel is not null && rows.Count > 0)
        {
            TakeItemNumbers(rows, numbers, columns, source, issues);
        }

        if (source.Shops is { } shops && !pdf.Any(l => shops.Keys.Contains(string.Join(' ', Texts(l)), StringComparer.OrdinalIgnoreCase)))
        {
            DropFooter(rows, columns, source);
        }

        return rows;
    }

    // Without its shop line the end of the table is not known, and the page footer follows the positions. The order is
    // held for the unknown shop anyway; a row with neither a quantity in figures nor an item number is not shown as a
    // position.
    private static void DropFooter(List<TableRow> rows, List<string> columns, ItemSource source)
    {
        var item = columns.FindIndex(c => string.Equals(c, source.ItemNumberColumn, StringComparison.OrdinalIgnoreCase));
        var quantity = columns.FindIndex(c => string.Equals(c, source.QuantityColumn, StringComparison.OrdinalIgnoreCase));
        for (var i = rows.Count - 1; i > 0; i--)
        {
            var count = rows[i].Cells[quantity];
            var numbered = source.ItemNumberLabel is not null && rows[i].Cells[item].Length > 0;
            if (!numbered && (count.Length == 0 || !count.All(char.IsAsciiDigit)))
            {
                rows.RemoveAt(i);
            }
        }
    }

    private static string? LabelledItemNumber(PdfLine line, ItemSource source)
    {
        if (source.ItemNumberLabel is not { } label)
        {
            return null;
        }

        for (var i = 0; i < line.Segments.Count; i++)
        {
            var text = line.Segments[i].Text;
            if (text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
            {
                var value = text[label.Length..].Trim();
                return value.Length == 0 && i + 1 < line.Segments.Count ? line.Segments[i + 1].Text : value;
            }
        }

        return null;
    }

    // The item column holds the partner's own number: it is replaced by the labelled one, and left empty, which
    // holds the order, if a position has none or two that differ.
    private static void TakeItemNumbers(
        List<TableRow> rows,
        Dictionary<int, List<string>> numbers,
        List<string> columns,
        ItemSource source,
        List<Issue> issues)
    {
        var column = columns.FindIndex(c => string.Equals(c, source.ItemNumberColumn, StringComparison.OrdinalIgnoreCase));
        foreach (var (index, found) in numbers)
        {
            var distinct = found.Distinct().ToList();
            if (distinct.Count > 1)
            {
                issues.Add(new(IssueCode.RowUnclear, string.Join(", ", distinct)));
            }

            var cells = rows[index].Cells.ToArray();
            cells[column] = distinct.Count == 1 ? distinct[0] : "";
            rows[index] = rows[index] with { Cells = cells };
        }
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

        var positionColumn = source.PositionColumn is { } column
            ? names.FindIndex(n => string.Equals(n, column, StringComparison.OrdinalIgnoreCase))
            : -1;

        // Neither item nor quantity, or no position number and no quantity: a description over several lines.
        if (quantity.Length == 0 && (item.Length == 0 || (positionColumn >= 0 && cells[positionColumn].Length == 0)))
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
