namespace MailEdi.Application.Profiles;

/// <summary>Names of the element that holds the delivery contact and of its three fields.</summary>
public sealed record ContactElements(string Element, string Phone, string Mail, string Mobile);
