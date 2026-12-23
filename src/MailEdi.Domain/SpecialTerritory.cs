namespace MailEdi.Domain;

/// <summary>Part of a country that differs for customs or tax, recognised by the postcode.</summary>
public sealed record SpecialTerritory(string CountryCode, string PostCodePrefix, string Name);
