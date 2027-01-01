using System.Globalization;
using System.Resources;

namespace MailEdi.Setup.Core.Resources;

internal static class Messages
{
    private static readonly ResourceManager Resources = new(typeof(Messages));

    public static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
