namespace MailEdi.Domain;

/// <summary>A part that could not be read is empty.</summary>
public sealed record Address(string Name, string Street, string PostCode, string City, string CountryCode);
