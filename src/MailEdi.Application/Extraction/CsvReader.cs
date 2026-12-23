using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads the order lines, and the mapped fields, from the one CSV attachment the profile names.</summary>
public static class CsvReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IReadOnlyList<OrderLine> Read(
        IReadOnlyList<Attachment> attachments,
        CsvSource source,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(source);
        var files = attachments
            .Where(a => FileSystemName.MatchesSimpleExpression(source.FileNamePattern, a.FileName))
            .ToList();
        if (files.Count != 1)
        {
            var code = files.Count == 0 ? IssueCode.AttachmentMissing : IssueCode.AttachmentAmbiguous;
            issues.Add(new(code, source.FileNamePattern));
            return [];
        }

        var file = files[0];
        var rows = CsvText.Parse(Decode(file.Content.Span), source.Delimiter);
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
        ReadFields(file.FileName, rows.Skip(1).ToList(), source, Column, values, issues);
        if (Column(source.ItemNumberColumn) < 0 || Column(source.QuantityColumn) < 0)
        {
            return [];
        }

        var lines = new List<OrderLine>();
        foreach (var (line, cells) in rows.Skip(1))
        {
            var item = Cell(cells, Column(source.ItemNumberColumn));
            var quantity = Cell(cells, Column(source.QuantityColumn));
            if (item.Length == 0)
            {
                issues.Add(new(IssueCode.ValueMissing, source.ItemNumberColumn));
            }

            int? count = int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
            if (count is null)
            {
                issues.Add(new(IssueCode.QuantityInvalid, quantity));
            }

            lines.Add(new(item, count, file.FileName, line));
        }

        return lines;
    }

    private static void ReadFields(
        string fileName,
        List<(int Line, IReadOnlyList<string> Cells)> rows,
        CsvSource source,
        Func<string, int> column,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        foreach (var (field, name) in source.Fields)
        {
            var index = column(name);
            if (index < 0)
            {
                continue;
            }

            var found = rows
                .Select(r => new ReadValue(index < r.Cells.Count ? r.Cells[index] : "", fileName, r.Line))
                .DistinctBy(v => v.Value)
                .ToList();

            // All rows of one order must agree, and so must a value already read from the mail text.
            var conflicts = values.TryGetValue(field, out var other) && found.Any(v => v.Value != other.Value);
            if (found.Count > 1 || conflicts)
            {
                issues.Add(new(IssueCode.ValueAmbiguous, field));
                values.Remove(field);
            }
            else if (found[0].Value.Length > 0)
            {
                values[field] = found[0];
            }
        }
    }

    /// <summary>UTF-8, otherwise Latin-1 as older export tools write it.</summary>
    private static string Decode(ReadOnlySpan<byte> content)
    {
        try
        {
            return StrictUtf8.GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }
}
