namespace MailEdi.Domain;

/// <summary>
/// An empty item number or no quantity means that the value could not be read. <paramref name="ItemLine"/> is set if
/// the item number stands in another line than the position itself, <paramref name="QuantityLine"/> likewise for the
/// quantity.
/// </summary>
public sealed record OrderLine(
    string ItemNumber, int? Quantity, string Source, int Line, int? ItemLine = null, int? QuantityLine = null);
