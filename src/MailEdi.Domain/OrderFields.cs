namespace MailEdi.Domain;

/// <summary>Names of the fields every profile can read. A profile may read more, for use in rules.</summary>
public static class OrderFields
{
    public const string OrderNumber = "OrderNumber";
    public const string Name = "Name";
    public const string Street = "Street";
    public const string PostCode = "PostCode";
    public const string City = "City";
    public const string Country = "Country";
    public const string OrderDate = "OrderDate";
    public const string Phone = "Phone";
    public const string Mail = "Mail";
    public const string Mobile = "Mobile";
    public const string ShippingMethod = "ShippingMethod";

    // Parts of a name or a street that a partner states on separate lines; they are joined to Name and Street.
    public const string FirstName = "FirstName";
    public const string LastName = "LastName";
    public const string HouseNumber = "HouseNumber";

    // The end customer a partner orders for. Written into the note only, never used as the recipient.
    public const string CommissionNumber = "CommissionNumber";
    public const string CommissionName = "CommissionName";

    // Not read from the mail, but the configuration can require them as well.
    public const string DeliveryNumber = "DeliveryNumber";
    public const string ItemNumber = "ItemNumber";
    public const string Quantity = "Quantity";
}
