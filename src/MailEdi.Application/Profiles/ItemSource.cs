using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>
/// Where the order lines stand: in a CSV, Excel or PDF attachment, or in the mail text. An attachment is chosen by its
/// name and, if several names match, by the item and quantity columns. <paramref name="Fields"/> maps a field name to a
/// column header. <paramref name="Labels"/> maps a field name to the label in front of its value in a PDF.
/// <paramref name="Delimiter"/> applies to CSV only. <paramref name="EndOfTable"/> is the start of the first row
/// after the table, for example the totals or the greeting.
/// <paramref name="Identifier"/> says what the item column holds. <paramref name="MailTextLine"/> is the template of an
/// order line in the mail text, for example <c>{quantity} x {item}</c>; <paramref name="MailTextBlock"/> instead names
/// the labels of positions that stand as labelled lines. With either, file name and columns are left out.
/// <paramref name="IgnoredAttachments"/> names files a mail with its positions in the text may carry without being
/// read, for example a delivery note.
/// <paramref name="ItemNumberLabel"/> applies to PDF only: the item number is not the cell of the item column but
/// the value behind this label below the row, and the item column only marks where a position starts.
/// <paramref name="AddressBlock"/> applies to PDF only.
/// <paramref name="PositionColumn"/> applies to PDF only: the column with the position number. A row without a position
/// number and without a quantity then belongs to the description of the position above.
/// <paramref name="PdfLine"/> is for a PDF without a table: the template of a line that is a position, like
/// <paramref name="MailTextLine"/>. Columns are then left out.
/// <paramref name="ItemNumberMatch"/> applies to attachments only: a regular expression the whole read item number
/// must match, whose first group is the item number, for example to drop a prefix of the partner.
/// <paramref name="Shops"/> applies to PDF only: it maps a whole line below the table that names the partner's shop
/// to that shop. Such a line also ends the table.
/// <paramref name="OneOrderPerFile"/> applies to attachments only: every file that fits
/// <paramref name="FileNamePattern"/> is an order of its own, so one mail becomes several orders.
/// <paramref name="ByAi"/> is for mails written freely by hand: a decision model chooses among the lines of the mail
/// text. Labels, templates and columns are then left out.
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
    string? MailTextLine = null,
    MailTextBlock? MailTextBlock = null,
    IReadOnlyList<string>? IgnoredAttachments = null,
    string? ItemNumberLabel = null,
    AddressBlock? AddressBlock = null,
    IReadOnlyDictionary<string, Shop>? Shops = null,
    string? ItemNumberMatch = null,
    string? PositionColumn = null,
    string? PdfLine = null,
    bool ByAi = false,
    bool OneOrderPerFile = false)
{
    /// <summary>Whether the order lines stand in the mail text.</summary>
    public bool InMailText => MailTextLine is not null || MailTextBlock is not null || ByAi;

    public IReadOnlyDictionary<string, string> Fields { get; init; } = Fields ?? new Dictionary<string, string>();
}
