namespace MailEdi.Domain;

/// <summary>The central rule for direct shipments: the delivery number depends on the delivery country.</summary>
public sealed record DeliveryRules(
    string HomeCountry,
    IReadOnlyList<string> EuCountries,
    string HomeDeliveryNumber,
    string EuDeliveryNumber,
    string ThirdCountryDeliveryNumber,
    IReadOnlyList<SpecialTerritory> SpecialTerritories)
{
    public SpecialTerritory? FindSpecialTerritory(string countryCode, string postCode) =>
        SpecialTerritories.FirstOrDefault(t =>
            string.Equals(t.CountryCode, countryCode, StringComparison.Ordinal)
            && postCode.StartsWith(t.PostCodePrefix, StringComparison.Ordinal));

    public string DeliveryNumberFor(string countryCode)
    {
        if (string.Equals(countryCode, HomeCountry, StringComparison.Ordinal))
        {
            return HomeDeliveryNumber;
        }

        return EuCountries.Contains(countryCode, StringComparer.Ordinal) ? EuDeliveryNumber : ThirdCountryDeliveryNumber;
    }
}
