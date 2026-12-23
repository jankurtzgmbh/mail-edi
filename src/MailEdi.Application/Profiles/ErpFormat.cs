namespace MailEdi.Application.Profiles;

/// <summary>Where the ERP system departs from installation to installation: the XML namespace and root element of
/// its import file, and the field in which its users see the notes of an order. Without <paramref name="Contact"/> no delivery contact is
/// written.</summary>
public sealed record ErpFormat(
    string Namespace,
    string RootElement,
    string NoteElement,
    NoteLayout NoteLayout,
    string? NoteLanguage = null,
    string? NoteContentType = null,
    ContactElements? Contact = null);
