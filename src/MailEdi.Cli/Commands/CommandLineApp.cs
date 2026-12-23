using System.CommandLine;
using System.Globalization;
using MailEdi.Application.Processing;
using MailEdi.Cli.Resources;
using MailEdi.Documents;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;

namespace MailEdi.Cli.Commands;

/// <summary>Composition root and commands of the command line.</summary>
public static class CommandLineApp
{
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        var config = Required("--config", "Konfigurationsordner");
        var mail = new Argument<string>("mail") { Description = "E-Mail als .eml-Datei" };
        var archive = Required("--archive", "Archivordner");
        var import = Required("--import", "Importordner für aktive Profile");
        var trial = Required("--trial", "Testordner für Profile im Probebetrieb");

        var validate = new Command("validate", "Konfiguration prüfen") { config };
        validate.SetAction((result, token) => GuardAsync(error, async () =>
        {
            var configuration = await ConfigurationLoader.LoadAsync(result.GetValue(config)!, token);
            foreach (var profile in configuration.Profiles)
            {
                output.WriteLine($"{profile.Id}  v{profile.Version}  {profile.Stage}");
            }

            return ExitCodes.Success;
        }));

        var process = new Command("process", "Eine E-Mail verarbeiten") { mail, config, archive, import, trial };
        process.SetAction((result, token) => GuardAsync(error, async () =>
        {
            var configuration = await ConfigurationLoader.LoadAsync(result.GetValue(config)!, token);
            var message = new MimeMailParser().Parse(await File.ReadAllBytesAsync(result.GetValue(mail)!, token));
            var processor = new MailProcessor(
                new DocumentReader(),
                new SalesOrderXmlExporter(configuration.ErpFormat, IssueText),
                new FolderCaseArchive(result.GetValue(archive)!, TimeProvider.System),
                new FolderOrderDestination(result.GetValue(import)!, result.GetValue(trial)!));
            var processed = await processor.ProcessAsync(message, configuration, token);

            output.WriteLine($"{processed.CaseId}: {Messages.Get("Status_" + processed.Status)}");
            foreach (var issue in processed.Issues)
            {
                var text = IssueText(issue);
                var label = processed.Status == CaseStatus.Delivered ? Messages.Get("Label_Note") + " " : "";
                output.WriteLine("  " + label + text);
            }

            return processed.Status == CaseStatus.Delivered ? ExitCodes.Success : ExitCodes.NeedsAttention;
        }));

        var root = new RootCommand("MailEDI: Bestellungen aus E-Mails als Importdatei")
        {
            new Command("profiles", "Partnerprofile") { validate },
            new Command("mail", "E-Mails") { process },
        };
        return await root.Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = error });
    }

    private static string IssueText(Issue issue) =>
        string.Format(CultureInfo.CurrentCulture, Messages.Get("Issue_" + issue.Code), issue.Subject);

    private static Option<string> Required(string name, string description) =>
        new(name) { Required = true, Description = description };

    private static async Task<int> GuardAsync(TextWriter error, Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is ConfigurationException or FormatException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine(exception.Message);
            return ExitCodes.NeedsAttention;
        }
#pragma warning disable CA1031 // The composition root reports every unexpected error.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            error.WriteLine($"{Messages.Get("Error_Unexpected")} {exception.GetType().Name}: {exception.Message}");
            return ExitCodes.Unexpected;
        }
    }
}
