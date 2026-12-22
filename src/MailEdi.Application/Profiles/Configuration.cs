using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>The whole configuration. <paramref name="CountryNames"/> maps names as partners write them to ISO codes.</summary>
public sealed record Configuration(
    DeliveryRules DeliveryRules,
    IReadOnlyDictionary<string, string> CountryNames,
    IReadOnlyList<PartnerProfile> Profiles);
