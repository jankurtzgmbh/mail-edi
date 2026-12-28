using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>
/// Where the order lines stand: in a CSV, Excel or PDF attachment, or in the mail text. An attachment is chosen by its
/// name and, if several names match, by the item and quantity columns. <paramref name="Fields"/> maps a field name to a
/// column header. <paramref name="Labels"/> maps a field name to the label in front of its value in a PDF.
/// <paramref name="Delimiter"/> applies to CSV only. <paramref name="EndOfTable"/> is the start of the first row
/// after the table, for example the totals or the greeting.
/// <paramref name="Identifier"/> says what the item column holds. <paramref name="MailTextLine"/> is the template of an
/// order line in the mail text, for example <c>{quantity} x {item}</c>; file name and columns are then left out.
/// </summary>
public sealed record ItemSource(
    string FileNamePattern = "",
    string ItemNumberColumn = "",
    string QuantityColumn = "",
    IReadOnlyDictionary<string, string>? Fields = null,
    char Delimiter = ';',
    IReadOnlyDictionary<string, string>? Labels = null,
    string? EndOfTable = null,
    ItemIdentifier Identifier = ItemIdentifier.ItemNumber,
    string? MailTextLine = null)
{
    public IReadOnlyDictionary<string, string> Fields { get; init; } = Fields ?? new Dictionary<string, string>();
}
