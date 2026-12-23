using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>What was read from one mail.</summary>
public sealed record Extraction(
    IReadOnlyDictionary<string, ReadValue> Values,
    IReadOnlyList<OrderLine> Lines,
    IReadOnlyList<Issue> Issues);
