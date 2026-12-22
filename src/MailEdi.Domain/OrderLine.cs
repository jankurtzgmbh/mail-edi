namespace MailEdi.Domain;

public sealed record OrderLine(string ItemNumber, int Quantity, string Source, int Line);
