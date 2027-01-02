using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>
/// <paramref name="Part"/> is set for one of several orders of a mail: the fingerprint of the file it was read from.
/// </summary>
public sealed record CaseRecord(
    string PartnerId,
    int ProfileVersion,
    ProfileStage Stage,
    CaseStatus Status,
    string MessageId,
    string? OrderNumber,
    Assignment? Assignment,
    IReadOnlyDictionary<string, ReadValue> Values,
    IReadOnlyList<OrderLine> Lines,
    IReadOnlyList<Issue> Issues,
    string? MailHash = null,
    string? Part = null);
