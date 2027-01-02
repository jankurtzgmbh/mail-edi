namespace MailEdi.Desktop;

/// <summary>The developer logo as the icon of every window.</summary>
internal static class AppIcon
{
    public static Icon Value { get; } = new(typeof(AppIcon).Assembly.GetManifestResourceStream("jk.ico")!);
}
