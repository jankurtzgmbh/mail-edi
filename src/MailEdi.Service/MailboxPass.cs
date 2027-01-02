using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Microsoft.Extensions.Logging;

namespace MailEdi.Service;

/// <summary>
/// One run of the service over the mailbox. The configuration is read every time, so that a changed profile counts
/// from the next run on without a restart.
/// </summary>
public sealed partial class MailboxPass(
    string configFolder,
    Func<MailboxSettings, MailboxSession> connect,
    ILogger<MailboxPass> logger,
    TimeProvider time)
{
    private HashSet<string> _reported = [];

    /// <summary>The waiting time from <c>service.json</c>, as last read successfully.</summary>
    public TimeSpan Interval { get; private set; } = TimeSpan.FromMinutes(5);

    /// <summary>Returns whether the run went through; a held order is normal work and no failure.</summary>
    public async Task<bool> RunAsync(CancellationToken stop)
    {
        var problems = new List<string>();
        var succeeded = false;
        try
        {
            succeeded = await ProcessAsync(problems, stop);
        }
#pragma warning disable CA1031 // The service keeps running whatever a run ends with, and tries again.
        catch (Exception exception) when (exception is not OperationCanceledException || !stop.IsCancellationRequested)
#pragma warning restore CA1031
        {
            problems.Add(exception.Message);
        }

        // The same problem in every run would fill the event log: it is written when it appears.
        foreach (var problem in problems.Where(p => !_reported.Contains(p)))
        {
            LogProblem(logger, problem);
        }

        _reported = [.. problems];
        return succeeded;
    }

    private async Task<bool> ProcessAsync(List<string> problems, CancellationToken stop)
    {
        var service = await ServiceSettingsLoader.LoadAsync(configFolder, stop);
        Interval = TimeSpan.FromMinutes(service.IntervalMinutes);
        var configuration = await ConfigurationLoader.LoadAsync(service.Profiles ?? configFolder, stop);
        problems.AddRange((configuration.BrokenProfiles ?? []).Select(broken =>
            $"{SharedTexts.Issue(new(IssueCode.ProfileBroken, broken.Id))} {broken.Problem}"));
        var settings = await MailboxSettingsLoader.LoadAsync(configFolder, stop);

        using var destination = Destination.Open(service);
        using var ai = await AiConnection.OpenAsync(configFolder, stop);
        var processor = new MailProcessor(
            new DocumentReader(),
            new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue),
            new FolderCaseArchive(service.Archive, time),
            destination.Orders,
            ai?.Models);
        using var runLock = RunLock.TryAcquire(service.Archive);
        if (runLock is null)
        {
            LogRunActive(logger);
            return true;
        }

        using var session = connect(settings);
        var outcomes = await new MailboxProcessor(session.Mailbox, new MimeMailParser(), processor)
            .RunAsync(configuration, settings, CancellationToken.None, stop);

        var succeeded = true;
        foreach (var outcome in outcomes)
        {
            if (outcome.Result is { } result)
            {
                foreach (var order in result.Orders.Count > 0 ? result.Orders : [result])
                {
                    LogCase(logger, order.CaseId, order.Status);
                }

                if (result.Status == CaseStatus.Failed)
                {
                    succeeded = false;
                    problems.Add($"{result.CaseId}: {string.Join(" ", result.Issues.Select(SharedTexts.Issue))}");
                }
            }

            if (outcome.Error is not null)
            {
                succeeded = false;
                problems.Add($"{outcome.Received:u} {outcome.Subject}: {outcome.Error}");
            }
        }

        return succeeded;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "{Problem}")]
    private static partial void LogProblem(ILogger logger, string problem);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "{CaseId}: {Status}")]
    private static partial void LogCase(ILogger logger, string caseId, CaseStatus status);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Ein anderer Abruf läuft bereits, dieser Durchlauf entfällt.")]
    private static partial void LogRunActive(ILogger logger);
}
