namespace MailEdi.Domain;

/// <summary>A value together with the place it was read from (specification, principle P3).</summary>
public sealed record ReadValue(string Value, string Source, int Line)
{
    /// <summary>Set if the value is joined from several places, such as first and last name.</summary>
    public IReadOnlyList<ReadValue>? Parts { get; init; }
}
