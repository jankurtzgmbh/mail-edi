using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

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
    string? MailHash = null);
