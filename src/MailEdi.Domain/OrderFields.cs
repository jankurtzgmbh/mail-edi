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
}
