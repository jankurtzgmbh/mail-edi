namespace MailEdi.Domain;

/// <summary>A problem of one mail. <paramref name="Subject"/> names the field, rule or file concerned.</summary>
public sealed record Issue(IssueCode Code, string Subject = "")
{
    /// <summary>
    /// Whether the mail states <paramref name="field"/> in a way that leaves it empty. Other issues carry a value
    /// quoted from the mail as their subject, which may read like a field name.
    /// </summary>
    public bool Concerns(string field) =>
        Code is IssueCode.ValueMissing or IssueCode.ValueAmbiguous && string.Equals(Subject, field, StringComparison.Ordinal);
}
