using System.Globalization;
using System.Resources;
using MailEdi.Application.Processing;
using MailEdi.Domain;

namespace MailEdi.Texts;

/// <summary>The German texts that the command line, the import file and the administration app share.</summary>
public static class SharedTexts
{
    private static readonly ResourceManager Resources = new("MailEdi.Texts.SharedText", typeof(SharedTexts).Assembly);

    public static string Issue(Issue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        return string.Format(CultureInfo.CurrentCulture, Get("Issue_" + issue.Code), Subject(issue));
    }

    // Field names are internal; the person reads the German ones. A field of a partner keeps its name.
    private static string Subject(Issue issue)
    {
        switch (issue.Code)
        {
            case IssueCode.ValueMissing or IssueCode.ValueAmbiguous or IssueCode.RequiredFieldEmpty or IssueCode.UnreadableCharacters
                or IssueCode.ContactMissing:
                return Field(issue.Subject);
            case IssueCode.DefaultAssumed:
                var split = issue.Subject.IndexOf(" = ", StringComparison.Ordinal);
                return split < 0 ? issue.Subject : Field(issue.Subject[..split]) + issue.Subject[split..];
            default:
                return issue.Subject;
        }
    }

    private static string Field(string name) =>
        Resources.GetString("Field_" + name, CultureInfo.CurrentUICulture) ?? name;

    public static string Status(CaseStatus status) => Get("Status_" + status);

    private static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
