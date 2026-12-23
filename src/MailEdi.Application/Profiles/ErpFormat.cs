namespace MailEdi.Application.Profiles;

/// <summary>Where the ERP system departs from installation to installation: the XML namespace and root element of
/// its import file, and the field in which its users see the notes of an order. Without <paramref name="Contact"/> no delivery contact is
/// written. <paramref name="QuantityUnit"/> is the unit code of every quantity, <paramref name="RepeatNameAsCareOf"/>
/// writes the recipient's name as care-of name too, and <paramref name="ShippingElement"/> names the plain text field
/// of the shipping method. <paramref name="HtmlNotation"/> applies to notes with the content type
/// <c>text/html</c>.</summary>
public sealed record ErpFormat(
    string Namespace,
    string RootElement,
    string NoteElement,
    NoteLayout NoteLayout,
    string? NoteLanguage = null,
    string? NoteContentType = null,
    ContactElements? Contact = null,
    DeliveryNumberPlace DeliveryNumberPlace = DeliveryNumberPlace.Recipient,
    OrderDateElement OrderDateElement = OrderDateElement.Timestamp,
    string? QuantityUnit = null,
    bool RepeatNameAsCareOf = false,
    string? ShippingElement = null,
    HtmlNotation HtmlNotation = HtmlNotation.Elements);
