using MailEdi.Domain;

namespace MailEdi.Application.Processing;

public sealed record StoredCase(string CaseId, Issue? Duplicate);
