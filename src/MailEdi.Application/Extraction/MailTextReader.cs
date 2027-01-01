using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads "Label: value" lines of the mail text. Two different values for one label are ambiguous.</summary>
public static class MailTextReader
{
    // A name over several lines, street, postcode with city and the country. A longer block is not an address.
    private const int MostAddressLines = 8;

    /// <summary>
    /// The address below the one line that starts with <see cref="AddressBlock.After"/>: the lines up to the next
    /// label of the partner or mail address, or one line with the parts separated by commas.
    /// </summary>
    public static void ReadAddressBlock(
        string text,
        AddressBlock address,
        IReadOnlyCollection<string> labels,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(labels);
        var lines = text.ReplaceLineEndings("\n").Split('\n')
            .Select((line, index) => (Text: line.Trim(), Line: index + 1))
            .Where(l => l.Text.Length > 0)
            .ToList();
        var anchors = lines.Where(l => l.Text.StartsWith(address.After, StringComparison.OrdinalIgnoreCase)).ToList();
        var block = anchors.Count != 1
            ? []
            : lines.SkipWhile(l => l.Line <= anchors[0].Line)
                .TakeWhile(l => !l.Text.Contains('@', StringComparison.Ordinal)
                    && !labels.Any(label => l.Text.StartsWith(label, StringComparison.OrdinalIgnoreCase)))
                .Take(MostAddressLines + 1)
                .ToList();

        // Cutting a long block short could leave off the country, so none of it is read.
        if (block.Count > MostAddressLines)
        {
            block = [];
        }

        if (block.Count == 1)
        {
            var line = block[0].Line;
            block = [.. block[0].Text.Split(',', StringSplitOptions.TrimEntries).Select(part => (part, line))];
        }

        AddressLines.Take(block, address, "mail text", values, issues);
    }

    public static void Read(
        string text,
        IReadOnlyDictionary<string, string> labels,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(labels);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        foreach (var (field, label) in labels)
        {
            var found = lines
                .Select((line, index) => (Line: line.Trim(), Number: index + 1))
                .Where(l => l.Line.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                .Select(l => new ReadValue(l.Line[label.Length..].Trim(), "mail text", l.Number))
                .Where(v => v.Value.Length > 0)
                .DistinctBy(v => v.Value)
                .ToList();
            if (found.Count > 1)
            {
                issues.Add(new(IssueCode.ValueAmbiguous, field));
                if (field == OrderFields.OrderNumber)
                {
                    issues.Add(new(IssueCode.SeveralOrderNumbers));
                }
            }
            else if (found.Count == 1)
            {
                values[field] = found[0];
            }
        }
    }
}
