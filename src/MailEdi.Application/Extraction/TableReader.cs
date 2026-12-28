using System.Globalization;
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
        return source.EndOfTable is { } end
            && (cells.FirstOrDefault(c => c.Length > 0)?.StartsWith(end, StringComparison.OrdinalIgnoreCase) ?? false);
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
        var body = rows.Skip(1).TakeWhile(r => !IsEnd(r.Cells, source)).ToList();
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

        var lines = new List<OrderLine>();
        foreach (var row in body)
        {
            var item = Cell(row.Cells, Column(source.ItemNumberColumn));
            var quantity = Cell(row.Cells, Column(source.QuantityColumn));
            if (item.Length == 0)
            {
                issues.Add(new(IssueCode.ValueMissing, source.ItemNumberColumn));
            }

            int? count = int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
            if (count is null)
            {
                issues.Add(new(IssueCode.QuantityInvalid, quantity));
            }

            // Whether a hidden row is meant to be ordered cannot be told from the file.
            if (row.Hidden && count is not null)
            {
                issues.Add(new(IssueCode.HiddenRow, $"{fileName} {row.Line}"));
            }

            lines.Add(new(item, count, fileName, row.Line));
        }

        return lines;
    }
}
