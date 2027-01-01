namespace MailEdi.Domain;

/// <summary>An order as it goes to the ERP system. <paramref name="Notes"/> tell the person who checks it there what to look at.</summary>
public sealed record Order(
    string? OrderNumber,
    Address ShipTo,
    Assignment Assignment,
    IReadOnlyList<OrderLine> Lines,
    IReadOnlyList<Issue> Notes,
    string? OrderType = null,
    string? InvoicingPartyNumber = null,
    string? CustomerGln = null,
    ItemIdentifier ItemIdentifier = ItemIdentifier.ItemNumber,
    DateOnly? OrderDate = null,
    DeliveryContact? Contact = null,
    string? InvoicingPartyGln = null,
    string? ShippingMethod = null,
    string? OrderNumberSuffix = null);
