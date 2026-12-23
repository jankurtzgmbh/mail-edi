namespace MailEdi.Domain;

/// <summary>How the carrier can reach the recipient. A part that was not read is empty.</summary>
public sealed record DeliveryContact(string Phone, string Mail, string Mobile);
