using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>The whole configuration. <paramref name="CountryNames"/> maps names as partners write them to ISO codes,
/// <paramref name="RequiredFields"/> names the fields the ERP system does not accept empty, <paramref name="ErpFormat"/> describes its import file.</summary>
public sealed record Configuration(
    DeliveryRules DeliveryRules,
    IReadOnlyDictionary<string, string> CountryNames,
    IReadOnlyList<PartnerProfile> Profiles,
    IReadOnlyList<string> RequiredFields,
    ErpFormat ErpFormat);
