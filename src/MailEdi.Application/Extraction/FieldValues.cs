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

        var other = values.GetValueOrDefault(field);
        if (distinct.Count > 1 || (other is not null && distinct[0].Value != other.Value))
        {
            // Blank cells make a value uncertain; two different order numbers mean that two orders may be mixed.
            var numbers = distinct.Append(other).Select(v => v?.Value).Where(v => !string.IsNullOrEmpty(v)).Distinct().ToList();
            if (field == OrderFields.OrderNumber && numbers.Count > 1)
            {
                issues.Add(new(IssueCode.SeveralOrderNumbers));
            }
            else if (field == OrderFields.OrderNumber && numbers.Count == 1)
            {
                // Not sure enough for the order, but an order with this number must not be delivered twice.
                issues.Add(new(IssueCode.OrderNumberIncomplete, numbers[0]!));
            }

            issues.Add(ambiguous);
            values.Remove(field);
        }
        else if (distinct[0].Value.Length > 0)
        {
            values[field] = distinct[0];
        }
    }
}
