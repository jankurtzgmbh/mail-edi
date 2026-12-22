namespace MailEdi.Domain;

public sealed record Order(string OrderNumber, Address ShipTo, Assignment Assignment, IReadOnlyList<OrderLine> Lines);
