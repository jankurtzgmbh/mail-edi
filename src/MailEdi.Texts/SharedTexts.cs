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
        return string.Format(CultureInfo.CurrentCulture, Get("Issue_" + issue.Code), issue.Subject);
    }

    public static string Status(CaseStatus status) => Get("Status_" + status);

    private static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
