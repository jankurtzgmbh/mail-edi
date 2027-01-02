using System.CommandLine;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Cli.Resources;
using MailEdi.Documents;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using MailEdi.Mail.Graph;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;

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

            ReportBroken(configuration, error);
            return configuration.BrokenProfiles is { Count: > 0 } ? ExitCodes.NeedsAttention : ExitCodes.Success;
        }));

        var process = new Command("process", "Eine E-Mail verarbeiten") { mail, config, archive, import, trial };
        process.SetAction((result, token) => GuardAsync(error, async () =>
        {
            var configuration = await ConfigurationLoader.LoadAsync(result.GetValue(config)!, token);
            ReportBroken(configuration, error);
            var message = new MimeMailParser().Parse(await File.ReadAllBytesAsync(result.GetValue(mail)!, token));
            using var ai = await AiConnection.OpenAsync(result.GetValue(config)!, token);
            var processor = Processor(
                configuration, result.GetValue(archive)!, result.GetValue(import)!, result.GetValue(trial)!, ai);
            var processed = await processor.ProcessAsync(message, configuration, token);

            Report(processed, output);
            return processed.Status == CaseStatus.Delivered ? ExitCodes.Success : ExitCodes.NeedsAttention;
        }));

        var fetch = new Command("fetch", "Neue E-Mails aus dem Postfach verarbeiten") { config, archive, import, trial };
        fetch.SetAction((result, token) => GuardAsync(error, async () =>
        {
            var folder = result.GetValue(config)!;
            var configuration = await ConfigurationLoader.LoadAsync(folder, token);
            ReportBroken(configuration, error);
            var settings = await MailboxSettingsLoader.LoadAsync(folder, token);
            using var ai = await AiConnection.OpenAsync(folder, token);
            var processor = Processor(
                configuration, result.GetValue(archive)!, result.GetValue(import)!, result.GetValue(trial)!, ai);
            using var runLock = RunLock.TryAcquire(result.GetValue(archive)!);
            if (runLock is null)
            {
                error.WriteLine(Messages.Get("Error_RunActive"));
                return ExitCodes.NeedsAttention;
            }

            using var certificate = CertificateStore.Find(settings.CertificateThumbprint);
            using var client = new HttpClient();
            var mailbox = new GraphMailbox(client, settings, certificate, TimeProvider.System);
            var outcomes = await new MailboxProcessor(mailbox, new MimeMailParser(), processor)
                .RunAsync(configuration, settings, token);
            return Report(outcomes, output, error);
        }));

        var check = new Command("check", "Zugang prüfen und wartende E-Mails zählen, ändert nichts") { config };
        check.SetAction((result, token) => GuardAsync(error, async () =>
        {
            var settings = await MailboxSettingsLoader.LoadAsync(result.GetValue(config)!, token);
            using var certificate = CertificateStore.Find(settings.CertificateThumbprint);
            using var client = new HttpClient();
            var mailbox = new GraphMailbox(client, settings, certificate, TimeProvider.System);
            var waiting = await MailboxProcessor.WaitingAsync(mailbox, settings, token);
            output.WriteLine($"{Messages.Get("Label_Waiting")} {waiting.Count}");
            return ExitCodes.Success;
        }));

        var root = new RootCommand("MailEDI: Bestellungen aus E-Mails als Importdatei")
        {
            new Command("profiles", "Partnerprofile") { validate },
            new Command("mail", "E-Mails") { process, fetch },
            new Command("mailbox", "Postfach") { check },
        };
        return await root.Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = error });
    }

    private static MailProcessor Processor(
        Configuration configuration, string archive, string import, string trial, AiConnection? ai) =>
        new(
            new DocumentReader(),
            new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue),
            new FolderCaseArchive(archive, TimeProvider.System),
            new FolderOrderDestination(import, trial),
            ai?.Models);

    private static void Report(ProcessingResult processed, TextWriter output)
    {
        if (processed.Orders.Count > 0)
        {
            foreach (var order in processed.Orders)
            {
                Report(order, output);
            }

            return;
        }

        output.WriteLine($"{processed.CaseId}: {SharedTexts.Status(processed.Status)}");
        foreach (var issue in processed.Issues)
        {
            var label = processed.Status == CaseStatus.Delivered ? Messages.Get("Label_Note") + " " : "";
            output.WriteLine("  " + label + SharedTexts.Issue(issue));
        }
    }

    // A held order is normal work for a person; only what did not go through needs attention here.
    private static int Report(IReadOnlyList<MailboxOutcome> outcomes, TextWriter output, TextWriter error)
    {
        foreach (var outcome in outcomes)
        {
            if (outcome.Result is { } processed)
            {
                Report(processed, output);
            }

            if (outcome.Error is not null)
            {
                error.WriteLine($"{outcome.Received:u} {outcome.Subject}: {outcome.Error}");
            }
        }

        output.WriteLine($"{Messages.Get("Label_Handled")} {outcomes.Count}");
        return outcomes.Any(o => o.Error is not null || o.Result?.Status == CaseStatus.Failed)
            ? ExitCodes.NeedsAttention
            : ExitCodes.Success;
    }

    private static void ReportBroken(Configuration configuration, TextWriter error)
    {
        foreach (var broken in configuration.BrokenProfiles ?? [])
        {
            error.WriteLine(SharedTexts.Issue(new(IssueCode.ProfileBroken, broken.Id)));
            error.WriteLine("  " + broken.Problem);
        }
    }

    private static Option<string> Required(string name, string description) =>
        new(name) { Required = true, Description = description };

    private static async Task<int> GuardAsync(TextWriter error, Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is ConfigurationException or MailboxException or AiException or FormatException or IOException or UnauthorizedAccessException)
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
