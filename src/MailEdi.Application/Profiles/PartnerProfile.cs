using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>
/// Everything that is specific to one partner. <paramref name="MailTextLabels"/> maps a field name to the label in
/// front of its value. <paramref name="AssumedCountry"/> is set only for partners who never state the country.
/// </summary>
public sealed record PartnerProfile(
    string Id,
    int Version,
    ProfileStage Stage,
    IReadOnlyList<string> Senders,
    string CustomerNumber,
    IReadOnlyDictionary<string, string> MailTextLabels,
    CsvSource Items,
    string? AssumedCountry,
    IReadOnlyList<AssignmentRule> Rules)
{
    public bool Matches(string sender) => Senders.Contains(sender, StringComparer.OrdinalIgnoreCase);
}
