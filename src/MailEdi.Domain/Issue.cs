namespace MailEdi.Domain;

/// <summary>A business problem of one mail. <paramref name="Subject"/> names the field, rule or file concerned.</summary>
public sealed record Issue(IssueCode Code, string Subject = "");
