namespace MailEdi.Desktop;

/// <summary>The application logo as the icon of every window.</summary>
internal static class AppIcon
{
    public static Icon Value { get; } = new(typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico")!);
}
