using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>Brings together what different places state for one field.</summary>
public static class FieldValues
{
    /// <summary>
    /// All places must agree, also with a value read before. Otherwise the field stays empty with a note, and no
    /// later place can fill it.
    /// </summary>
    public static void Merge(
        string field,
        IEnumerable<ReadValue> found,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(issues);
        var distinct = found.DistinctBy(v => v.Value).ToList();
        var ambiguous = new Issue(IssueCode.ValueAmbiguous, field);
        if (distinct.Count == 0 || issues.Contains(ambiguous))
        {
            return;
        }

        if (distinct.Count > 1 || (values.TryGetValue(field, out var other) && distinct[0].Value != other.Value))
        {
            issues.Add(ambiguous);
            values.Remove(field);
        }
        else if (distinct[0].Value.Length > 0)
        {
            values[field] = distinct[0];
        }
    }
}
