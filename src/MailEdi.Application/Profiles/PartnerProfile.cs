using MailEdi.Domain;

namespace MailEdi.Application.Profiles;

/// <summary>
/// Everything that is specific to one partner. <paramref name="MailTextLabels"/> maps a field name to the label in
/// front of its value. <paramref name="HoldOn"/> names notes that hold an order of this partner. <paramref name="Defaults"/> maps a field to the value assumed, with a note, if a mail does not state it. <paramref name="OrderType"/> is the order type code of the
/// ERP system for this partner, <paramref name="InvoicingPartyNumber"/> the partner who gets the invoice.
/// <paramref name="CustomerGln"/> identifies the customer by GLN; <paramref name="CustomerNumber"/> may then be empty.
/// <paramref name="ShippingMethod"/> applies if a mail names none.
/// <paramref name="DeliveryNumber"/> is for a partner whose orders state no delivery address: every order goes to this
/// recipient the ERP system knows. <paramref name="DefaultWarehouse"/> does the same without a number: the ERP system
/// delivers to the partner's default warehouse. <paramref name="MailTextAddressBlock"/> reads a delivery address that stands in
/// the mail text without labels.
/// </summary>
public sealed record PartnerProfile(
    string Id,
    int Version,
    ProfileStage Stage,
    IReadOnlyList<string> Senders,
    string CustomerNumber,
    IReadOnlyDictionary<string, string> MailTextLabels,
    ItemSource Items,
    IReadOnlyList<AssignmentRule> Rules,
    IReadOnlyList<IssueCode>? HoldOn = null,
    IReadOnlyDictionary<string, string>? Defaults = null,
    string? OrderType = null,
    string? InvoicingPartyNumber = null,
    string? CustomerGln = null,
    string? InvoicingPartyGln = null,
    string? ShippingMethod = null,
    string? DeliveryNumber = null,
    AddressBlock? MailTextAddressBlock = null,
    bool DefaultWarehouse = false)
{
    /// <summary>
    /// An order without a single item, with an empty mandatory field, with a doubtful order line, an implausible
    /// quantity, unreadable characters, a hidden row with a quantity, an attachment that is not read, an order line below the end of its table, an unclear address block, a second matching attachment without text, an unknown or ambiguous shop or several order numbers is never usable; other problems hold it only if the profile says so.
    /// </summary>
    public bool Holds(IssueCode code) =>
        code is IssueCode.NoOrderLines or IssueCode.RequiredFieldEmpty or IssueCode.RowUnclear or IssueCode.SeveralOrderNumbers
            or IssueCode.QuantityTooLarge or IssueCode.UnreadableCharacters or IssueCode.HiddenRow
            or IssueCode.AttachmentNotRead or IssueCode.RowAfterTableEnd or IssueCode.AddressBlockUnclear
            or IssueCode.ShopUnclear or IssueCode.AttachmentWithoutText
            or IssueCode.ScanPage or IssueCode.AiNotRead or IssueCode.AiUnsure or IssueCode.AiDoubt
        || (HoldOn?.Contains(code) ?? false);

    /// <summary>Whether a label or a column of this profile reads the field.</summary>
    public bool Reads(string field) =>
        (Items.ByAi && field is OrderFields.OrderNumber or OrderFields.Name or OrderFields.Street or OrderFields.PostCode
            or OrderFields.City or OrderFields.Country or OrderFields.Phone or OrderFields.Mail or OrderFields.CommissionName)
        || MailTextLabels.ContainsKey(field) || Items.Fields.ContainsKey(field) || Items.Labels?.ContainsKey(field) == true
        || ((Items.AddressBlock ?? MailTextAddressBlock) is not null && field is OrderFields.Name or OrderFields.Street or OrderFields.PostCode
            or OrderFields.City or OrderFields.Country)
        || (Items.AddressBlock?.ContactsUntil is not null && field is OrderFields.Mail or OrderFields.Phone);

    public bool Matches(string sender) => Senders.Contains(sender, StringComparer.OrdinalIgnoreCase);
}
