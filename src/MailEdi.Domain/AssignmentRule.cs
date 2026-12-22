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
        var hits = Conditions.Count(c => values.TryGetValue(c.Key, out var v) && TextComparison.AreEqual(v.Value, c.Value));
        if (hits == 0)
        {
            return RuleMatch.None;
        }

        return hits == Conditions.Count ? RuleMatch.Full : RuleMatch.Partial;
    }
}
