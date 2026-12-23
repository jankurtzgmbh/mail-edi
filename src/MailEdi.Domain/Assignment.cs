namespace MailEdi.Domain;

/// <summary>Customer and delivery number of an order, and which rule produced them. What cannot be determined is empty, never guessed.</summary>
public sealed record Assignment(string CustomerNumber, string? DeliveryNumber, OrderKind? Kind, string? Rule);
