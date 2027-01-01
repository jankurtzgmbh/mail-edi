namespace MailEdi.Application.Profiles;

/// <summary>
/// One of a partner's shops. <paramref name="Name"/> is noted on the order. <paramref name="OrderNumberSuffix"/>, for
/// example <c>-O</c>, is appended to the order number in the import file; left out, the number stays as it is.
/// </summary>
public sealed record Shop(string Name, string? OrderNumberSuffix = null);
