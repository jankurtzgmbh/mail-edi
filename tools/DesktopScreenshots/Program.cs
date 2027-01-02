using System.Drawing.Imaging;
using System.Globalization;
using MailEdi.Desktop;

// Arguments: <samples folder> <output folder>. Draws the window in fixed states with the invented samples.
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
var samples = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);

Exception? failure = null;
var thread = new Thread(() =>
{
    // Unscaled, so that the pictures look the same on every machine.
    Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.SetDefaultFont(new Font("Segoe UI", 9f));

    // One message loop for the whole run, so that the awaited calls come back to this thread.
    var context = new WindowsFormsSynchronizationContext();
    SynchronizationContext.SetSynchronizationContext(context);
    context.Post(
        async _ =>
        {
            try
            {
                await DrawAsync(samples, output);
            }
#pragma warning disable CA1031 // Reported after the loop has ended.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                failure = exception;
            }
            finally
            {
                Application.ExitThread();
            }
        },
        null);
    Application.Run();
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();
if (failure is not null)
{
    Console.Error.WriteLine(failure);
    return 1;
}

return 0;

static async Task DrawPartnerAsync(MainForm main, string output)
{
    using var form = main.CreatePartnerForm();
    form.StartPosition = FormStartPosition.Manual;
    form.Location = new(0, 0);
    form.Show();

    // As it opens, before anything is filled in: the original has to be there.
    await form.Rendering;
    Application.DoEvents();
    using (var start = new Bitmap(form.Width, form.Height))
    {
        form.DrawToBitmap(start, new Rectangle(Point.Empty, form.Size));
        start.Save(Path.Combine(output, "new-partner-start.png"), ImageFormat.Png);
    }

    form.FillExample();
    await form.Rendering;
    Application.DoEvents();
    using var image = new Bitmap(form.Width, form.Height);
    form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
    image.Save(Path.Combine(output, "new-partner.png"), ImageFormat.Png);
    form.Close();
}

static async Task DrawAsync(string samples, string output)
{
    using (var about = new AboutForm())
    {
        about.StartPosition = FormStartPosition.Manual;
        about.Location = new(0, 0);
        about.Show();
        Application.DoEvents();
        using var picture = new Bitmap(about.Width, about.Height);
        about.DrawToBitmap(picture, new Rectangle(Point.Empty, about.Size));
        picture.Save(Path.Combine(output, "about.png"), ImageFormat.Png);
        about.Close();
    }

    foreach (var (name, mail, field) in new[]
    {
        ("start", null, null),
        ("direct-order", "direct-order", "Name"),
        ("warehouse-order", "warehouse-order", "DeliveryNumber"),
        ("pdf-order", "pdf-order", "OrderNumber"),
        ("query", "query", (string?)null),
    })
    {
        using var form = new MainForm(new DesktopSettings(null));
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new(0, 0);
        form.Show();
        await form.LoadConfigurationAsync(Path.Combine(samples, "config"));
        if (mail is not null)
        {
            await form.OpenMailAsync(Path.Combine(samples, "mails", mail + ".eml"));
        }

        if (field is not null)
        {
            form.SelectField(field);
        }

        await form.Rendering;
        Application.DoEvents();
        using var image = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
        image.Save(Path.Combine(output, name + ".png"), ImageFormat.Png);
        if (name == "pdf-order")
        {
            await DrawPartnerAsync(form, output);
        }

        form.Close();
    }
}
