namespace MailEdi.Domain;

/// <summary>Either an assignment or the reason why there is none.</summary>
public sealed record AssignmentResult(Assignment? Assignment, Issue? Issue);
