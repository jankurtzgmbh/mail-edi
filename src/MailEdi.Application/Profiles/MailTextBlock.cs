namespace MailEdi.Application.Profiles;

/// <summary>
/// The labels of a position that takes several lines of the mail text, one value each, for example <c>Menge:</c> and
/// <c>Artikelnummer:</c>. <paramref name="Description"/> labels the free text of the article, which may name sizes
/// such as "80 x 80" that are no quantity.
/// </summary>
public sealed record MailTextBlock(string Item, string Quantity, string? Description = null);
