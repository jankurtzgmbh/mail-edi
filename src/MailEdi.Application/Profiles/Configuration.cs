using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>The whole configuration. <paramref name="CountryNames"/> maps names as partners write them to ISO codes,
/// <paramref name="RequiredFields"/> names the fields the ERP system does not accept empty, <paramref name="ErpFormat"/> describes its import file.
/// <paramref name="ItemNumberPattern"/> is a regular expression that every item number of the ERP system matches,
/// <paramref name="MaxQuantity"/> the largest quantity an order line can plausibly have. <paramref name="BrokenProfiles"/>
/// lists the profiles that could not be loaded.</summary>
public sealed record Configuration(
    DeliveryRules DeliveryRules,
    IReadOnlyDictionary<string, string> CountryNames,
    IReadOnlyList<PartnerProfile> Profiles,
    IReadOnlyList<string> RequiredFields,
    ErpFormat ErpFormat,
    string? ItemNumberPattern = null,
    int? MaxQuantity = null,
    IReadOnlyList<BrokenProfile>? BrokenProfiles = null)
{
    /// <summary>What a number that names an item looks like: the configured pattern, or an EAN.</summary>
    public string ItemPattern(ItemIdentifier identifier) =>
        identifier == ItemIdentifier.Ean ? @"\d{8}|\d{13}" : ItemNumberPattern ?? @"\d{6,}";
}
