using MailEdi.Setup.Core;

namespace MailEdi.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        // "--quiet" and "--screenshot" serve the build, which has nobody to click.
        switch (args)
        {
            case ["--quiet", var log, .. var command]:
                return Quiet(log, command);
            case ["--screenshot", var image]:
                Screenshot(image);
                return 0;
            default:
                using (var form = new SetupForm())
                {
                    System.Windows.Forms.Application.Run(form);
                }

                return 0;
        }
    }

    private static int Quiet(string log, string[] command)
    {
        var setup = new Setup();
        try
        {
            // No window and no message loop, so waiting here blocks nothing.
            var result = Task.Run(async () => command switch
            {
                ["install", var source, var import, var trial, .. var certificate] => await setup.InstallAsync(
                    new(source.Length == 0 ? null : source, import, trial, 5,
                        source.Length == 0 ? null : TimeProvider.System.GetLocalNow(),
                        certificate is [var file, var password] ? new(file, password) : null),
                    CancellationToken.None),
                ["start"] => setup.Start(),
                ["remove"] => setup.Remove(),
                _ => throw new SetupException(string.Join(' ', command)),
            });
#pragma warning disable RS0030 // See above.
            File.AppendAllText(log, result.GetAwaiter().GetResult() + Environment.NewLine);
#pragma warning restore RS0030
            return 0;
        }
#pragma warning disable CA1031 // The build reads the reason from the file.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            File.AppendAllText(log, exception.ToString() + Environment.NewLine);
            return 1;
        }
    }

    private static void Screenshot(string image)
    {
        using var form = new SetupForm();
        form.Show();
        System.Windows.Forms.Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
    }
}
