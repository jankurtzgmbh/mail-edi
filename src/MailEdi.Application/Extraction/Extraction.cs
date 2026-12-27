using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>What was read from one mail.</summary>
public sealed record Extraction(
    IReadOnlyDictionary<string, ReadValue> Values,
    IReadOnlyList<OrderLine> Lines,
    IReadOnlyList<Issue> Issues)
{
    /// <summary>The numbers determined from the values, also for an order that is held.</summary>
    public Assignment? Assignment { get; init; }

    /// <summary>The ISO code of the delivery country, if it is known.</summary>
    public string? CountryCode { get; init; }
}
