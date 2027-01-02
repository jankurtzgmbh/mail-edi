using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>
/// <paramref name="PartDelivered"/> says that this order of a mail with several orders was delivered before;
/// <paramref name="CaseId"/> is then the case of that delivery.
/// </summary>
public sealed record StoredCase(string CaseId, Issue? Duplicate, bool PartDelivered = false);
