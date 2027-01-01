using System.Globalization;
using System.Text.RegularExpressions;
using MailEdi.Application.Documents;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads the order lines, and the fields mapped to columns, from a table whatever file it came from.</summary>
public static class TableReader
{
    /// <summary>Whether a row is the header: it carries the item and the quantity column.</summary>
    public static bool IsHeader(IReadOnlyList<string> cells, ItemSource source)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(source);
        return cells.Contains(source.ItemNumberColumn, StringComparer.OrdinalIgnoreCase)
            && cells.Contains(source.QuantityColumn, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether a row is the first one after the table.</summary>
    public static bool IsEnd(IReadOnlyList<string> cells, ItemSource source)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(source);
        var first = cells.FirstOrDefault(c => c.Length > 0);
        return first is not null
            && ((source.EndOfTable is { } end && first.StartsWith(end, StringComparison.OrdinalIgnoreCase))
                || source.Shops?.Keys.Contains(first, StringComparer.OrdinalIgnoreCase) == true);
    }

    /// <summary>The first row of <paramref name="rows"/> is the header.</summary>
    public static IReadOnlyList<OrderLine> Read(
        string fileName,
        IReadOnlyList<TableRow> rows,
        ItemSource source,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(source);
        if (rows.Count < 2)
        {
            return [];
        }

        var header = rows[0].Cells.ToList();
        int Column(string name) =>
            header.Count(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase)) == 1
                ? header.FindIndex(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase))
                : -1;
        static string Cell(IReadOnlyList<string> cells, int index) => index < cells.Count ? cells[index] : "";

        var missing = source.Fields.Values.Prepend(source.QuantityColumn).Prepend(source.ItemNumberColumn)
            .Where(column => Column(column) < 0)
            .ToList();
        issues.AddRange(missing.Select(column => new Issue(IssueCode.ColumnMissing, column)));
        var body = rows.Skip(1).TakeWhile(r => !(r.EndsTable ?? IsEnd(r.Cells, source))).ToList();
        foreach (var (field, name) in source.Fields)
        {
            var index = Column(name);
            if (index >= 0)
            {
                var found = body.Select(r => new ReadValue(Cell(r.Cells, index), fileName, r.Line));
                FieldValues.Merge(field, found, values, issues);
            }
        }

        if (Column(source.ItemNumberColumn) < 0 || Column(source.QuantityColumn) < 0)
        {
            return [];
        }

        // The end of the table may be wrong, for example a subtotal per page: what looks like an order line must not vanish.
        issues.AddRange(rows.Skip(1 + body.Count)
            .Where(r => LooksLikeOrderLine(Cell(r.Cells, Column(source.ItemNumberColumn)), Cell(r.Cells, Column(source.QuantityColumn))))
            .Select(r => new Issue(IssueCode.RowAfterTableEnd, Cell(r.Cells, Column(source.ItemNumberColumn)))));

        var lines = new List<OrderLine>();
        foreach (var row in body)
        {
            var item = Cell(row.Cells, Column(source.ItemNumberColumn));
            var quantity = Cell(row.Cells, Column(source.QuantityColumn));
            if (item.Length == 0)
            {
                issues.Add(new(IssueCode.ValueMissing, source.ItemNumberColumn));
            }

            var count = Quantity(quantity, issues);

            // Whether a hidden row is meant to be ordered cannot be told from the file.
            if (row.Hidden && count is not null)
            {
                issues.Add(new(IssueCode.HiddenRow, $"{fileName} {row.Line}"));
            }

            lines.Add(new(item, count, fileName, row.Line, row.ItemLine));
        }

        return lines;
    }

    // A whole number, also with zero decimals or a unit for pieces behind it: "2", "2,00", "2 Stück", "1,00 St.".
    private static readonly Regex Pieces = new(
        @"^([0-9]+)(?:,0+)?(?:\s*(?:Stück|Stk\.?|St\.|pcs))?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    /// <summary>A whole number of pieces above zero; otherwise null with a note.</summary>
    internal static int? Quantity(string text, List<Issue> issues)
    {
        var match = Pieces.Match(text);
        var digits = match.Success ? match.Groups[1].Value : text;
        if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
        {
            return number;
        }

        // Digits only, but too many for a number: swapped columns, so the order must not pass as if it had no quantity.
        var tooLarge = digits.Length > 0 && digits.All(char.IsAsciiDigit) && digits.Any(c => c != '0');
        issues.Add(new(tooLarge ? IssueCode.QuantityTooLarge : IssueCode.QuantityInvalid, text));
        return null;
    }

    // One word with a digit where the item stands, and a number where the quantity stands.
    private static bool LooksLikeOrderLine(string item, string quantity) =>
        item.Any(char.IsAsciiDigit) && !item.Any(char.IsWhiteSpace) && quantity.Length > 0 && char.IsAsciiDigit(quantity[0]);
}
