namespace MailEdi.Domain;

/// <summary>The assignment as far as it can be determined, and the reason if it is incomplete.</summary>
public sealed record AssignmentResult(Assignment Assignment, Issue? Issue);
