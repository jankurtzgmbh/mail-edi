namespace MailEdi.Domain;

/// <summary>A value together with the place it was read from (specification, principle P3).</summary>
public sealed record ReadValue(string Value, string Source, int Line);
