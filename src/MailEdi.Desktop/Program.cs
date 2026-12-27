namespace MailEdi.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        // Arguments: [--config <folder>] [mail.eml]
        var config = args.SkipWhile(a => a != "--config").Skip(1).FirstOrDefault();
        var mail = args.Where(a => a.EndsWith(".eml", StringComparison.OrdinalIgnoreCase)).LastOrDefault();
        using var form = new MainForm(DesktopSettings.Default);
        form.Shown += async (_, _) => await form.StartAsync(config, mail);
        System.Windows.Forms.Application.Run(form);
    }
}
