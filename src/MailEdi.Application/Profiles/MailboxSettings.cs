namespace MailEdi.Application.Profiles;

/// <summary>
/// The mailbox that receives the orders, from <c>mailbox.json</c>. The app registration (<paramref name="TenantId"/>,
/// <paramref name="ClientId"/>) signs in with the certificate of <paramref name="CertificateThumbprint"/> from the
/// Windows certificate store. Mails received before <paramref name="ReceivedSince"/> are never touched, so that the
/// first run does not deliver orders that have long been entered.
/// </summary>
public sealed record MailboxSettings(
    string TenantId,
    string ClientId,
    string Address,
    string CertificateThumbprint,
    DateTimeOffset ReceivedSince,
    MailboxTags? Tags = null);
