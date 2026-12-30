using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary><paramref name="Stage"/> is set for a delivered order: it says into which folder the file went.</summary>
public sealed record ProcessingResult(
    string CaseId,
    CaseStatus Status,
    IReadOnlyList<Issue> Issues,
    ProfileStage? Stage = null);
