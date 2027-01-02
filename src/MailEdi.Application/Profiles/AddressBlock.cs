namespace MailEdi.Application.Profiles;

/// <summary>
/// A delivery address that stands in a PDF without labels: name, street, postcode with city and optionally the
/// country, one below the other. The name may take several lines. <paramref name="After"/> is the start of the line above the name, for example the
/// sender line of a window envelope. Without a country line the postcode must match
/// <paramref name="PostCodePattern"/>, so that a foreign address is not taken for one of the default country.
/// <paramref name="ContactsUntil"/> applies to PDF only: the lines between the address and the line that starts with it
/// are read too. A line that is one mail address or one telephone number is that contact, any other line is a remark.
/// </summary>
public sealed record AddressBlock(string After, string PostCodePattern = @"\d{5}", string? ContactsUntil = null);
