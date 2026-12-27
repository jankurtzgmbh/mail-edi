using System.Globalization;
using System.Resources;

namespace MailEdi.Desktop.Presentation;

/// <summary>All texts of the administration app (<c>DesktopText.resx</c>).</summary>
public static class DesktopTexts
{
    private static readonly ResourceManager Resources = new("MailEdi.Desktop.Presentation.DesktopText", typeof(DesktopTexts).Assembly);

    public static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    public static string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, Get(key), values);
}
