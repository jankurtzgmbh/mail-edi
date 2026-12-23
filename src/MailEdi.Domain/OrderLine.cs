namespace MailEdi.Domain;

/// <summary>An empty item number or no quantity means that the value could not be read.</summary>
public sealed record OrderLine(string ItemNumber, int? Quantity, string Source, int Line);
