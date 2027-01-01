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
            var names = string.Join(", ", full.Select(r => r.Name));
            return Open(customerNumber, new(IssueCode.SeveralRulesMatch, names));
        }

        if (full.Count == 1)
        {
            var rule = full[0];
            return new(new(rule.CustomerNumber ?? customerNumber, rule.DeliveryNumber, rule.Kind, rule.Name), null);
        }

        var partial = matches.FirstOrDefault(m => m.Match == RuleMatch.Partial);
        if (partial.Rule is not null)
        {
            return Open(customerNumber, new(IssueCode.RuleOnlyPartlyMatches, partial.Rule.Name));
        }

        // "27 498" is the same postcode as "27498".
        var postCode = string.Concat(shipTo.PostCode.Where(c => !char.IsWhiteSpace(c)));

        // Without country, or without the postcode that could name a special territory, there is no number.
        // The missing value has its own note.
        var mayBeSpecial = central.SpecialTerritories.Any(t => t.CountryCode == shipTo.CountryCode);
        if (shipTo.CountryCode.Length == 0 || (mayBeSpecial && postCode.Length == 0))
        {
            return Open(customerNumber, null);
        }

        // A postcode that does not begin with a digit could hide a special territory.
        if (mayBeSpecial && !char.IsAsciiDigit(postCode[0]))
        {
            return Open(customerNumber, new(IssueCode.PostCodeUnclear, shipTo.PostCode));
        }

        var territory = central.FindSpecialTerritory(shipTo.CountryCode, postCode);
        if (territory is not null)
        {
            return Open(customerNumber, new(IssueCode.SpecialTerritory, territory.Name));
        }

        var number = central.DeliveryNumberFor(shipTo.CountryCode);
        return new(new(customerNumber, number, OrderKind.DirectShipment, shipTo.CountryCode), null);
    }

    private static AssignmentResult Open(string customerNumber, Issue? issue) =>
        new(new(customerNumber, null, null, null), issue);
}
