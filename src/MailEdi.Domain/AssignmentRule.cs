namespace MailEdi.Domain;

/// <summary>An exception of one partner, for example its warehouse: it applies only if every condition matches.</summary>
public sealed record AssignmentRule(
    string Name,
    IReadOnlyDictionary<string, string> Conditions,
    string DeliveryNumber,
    OrderKind Kind)
{
    public RuleMatch Match(IReadOnlyDictionary<string, ReadValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var hits = Conditions
            .Where(c => values.TryGetValue(c.Key, out var v) && TextComparison.AreEqual(v.Value, c.Value))
            .Select(c => c.Key)
            .ToList();
        if (hits.Count == Conditions.Count)
        {
            return RuleMatch.Full;
        }

        // The country alone says nothing about the recipient: every order of that country would match partly.
        return hits.Any(field => field != OrderFields.Country) ? RuleMatch.Partial : RuleMatch.None;
    }
}
