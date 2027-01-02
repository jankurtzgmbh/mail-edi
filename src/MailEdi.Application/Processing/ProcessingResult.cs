using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>
/// <paramref name="Stage"/> is set for a delivered order: it says into which folder the file went. A mail with
/// several orders has one result with <see cref="Orders"/>, one for each of them that was dealt with.
/// </summary>
public sealed record ProcessingResult(
    string CaseId,
    CaseStatus Status,
    IReadOnlyList<Issue> Issues,
    ProfileStage? Stage = null)
{
    public IReadOnlyList<ProcessingResult> Orders { get; init; } = [];
}
