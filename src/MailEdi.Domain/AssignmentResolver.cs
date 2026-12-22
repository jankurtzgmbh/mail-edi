namespace MailEdi.Domain;

/// <summary>Specification section 5: exceptions of the partner first, then the central country rule.</summary>
public static class AssignmentResolver
{
    public static AssignmentResult Resolve(
        string customerNumber,
        IReadOnlyList<AssignmentRule> rules,
        DeliveryRules central,
        IReadOnlyDictionary<string, ReadValue> values,
        Address shipTo)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(central);
        ArgumentNullException.ThrowIfNull(shipTo);

        var matches = rules.Select(rule => (Rule: rule, Match: rule.Match(values))).ToList();
        var full = matches.Where(m => m.Match == RuleMatch.Full).Select(m => m.Rule).ToList();
        if (full.Count > 1)
        {
            return Fail(IssueCode.SeveralRulesMatch, string.Join(", ", full.Select(r => r.Name)));
        }

        if (full.Count == 1)
        {
            var rule = full[0];
            return new(new(customerNumber, rule.DeliveryNumber, rule.Kind, rule.Name), null);
        }

        var partial = matches.FirstOrDefault(m => m.Match == RuleMatch.Partial);
        if (partial.Rule is not null)
        {
            return Fail(IssueCode.RuleOnlyPartlyMatches, partial.Rule.Name);
        }

        var territory = central.FindSpecialTerritory(shipTo.CountryCode, shipTo.PostCode);
        if (territory is not null)
        {
            return Fail(IssueCode.SpecialTerritory, territory.Name);
        }

        var number = central.DeliveryNumberFor(shipTo.CountryCode);
        return new(new(customerNumber, number, OrderKind.DirectShipment, shipTo.CountryCode), null);
    }

    private static AssignmentResult Fail(IssueCode code, string subject) => new(null, new(code, subject));
}
