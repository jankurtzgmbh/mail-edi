using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Reads "Label: value" lines of the mail text. Two different values for one label are ambiguous.</summary>
public static class MailTextReader
{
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
