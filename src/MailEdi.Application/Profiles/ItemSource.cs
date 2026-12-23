using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>
/// Order lines, and optionally fields, from a CSV, Excel or PDF attachment. The file is chosen by its name and, if
/// several names match, by the item and quantity columns. <paramref name="Fields"/> maps a field name to a column
/// header. <paramref name="Labels"/> maps a field name to the label in front of its value in a PDF.
/// <paramref name="Delimiter"/> applies to CSV only. <paramref name="EndOfTable"/> is the start of the first row
/// after the table, for example the totals.
/// <paramref name="Identifier"/> says what the item column holds.
/// </summary>
public sealed record ItemSource(
    string FileNamePattern,
    string ItemNumberColumn,
    string QuantityColumn,
    IReadOnlyDictionary<string, string> Fields,
    char Delimiter = ';',
    IReadOnlyDictionary<string, string>? Labels = null,
    string? EndOfTable = null,
    ItemIdentifier Identifier = ItemIdentifier.ItemNumber);
