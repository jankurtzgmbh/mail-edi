using MailEdi.Domain;

namespace MailEdi.Application.Processing;

public sealed record ProcessingResult(string CaseId, CaseStatus Status, IReadOnlyList<Issue> Issues);
