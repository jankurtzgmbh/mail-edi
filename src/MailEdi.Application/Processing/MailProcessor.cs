using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>The use case of specification section 3.2.</summary>
public sealed class MailProcessor(
    IDocumentReader documents,
    IOrderExporter exporter,
    ICaseArchive archive,
    IOrderDestination destination,
    AiModels? ai = null)
{
    public const string FilePrefix = "MAILEDI_";

    public async Task<ProcessingResult> ProcessAsync(
        InboundMail mail,
        Configuration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(configuration);

        // A failure of the model ends here, before anything is stored: the mail is taken up again by the next run.
        var questions = ai is null ? [] : MailAssessment.Questions(mail, configuration);
        var answers = questions.Count == 0
            ? null
            : new AiAnswers(await ai!.Reader.ChooseAsync(mail.TextBody, questions, cancellationToken));
        var orders = MailAssessment.AssessAll(mail, configuration, documents, ai: answers);
        var assessment = orders[0];

        // Only a partner read by AI has answers, and such a mail is always one order.
        if (answers is not null && assessment.Order is { } read)
        {
            var check = await ai!.Checker.ChooseAsync(mail.TextBody, AiCheck.Questions(read), cancellationToken);
            assessment = assessment.Hold(AiCheck.Doubts(read, check, ai.MinProbability));
            orders = [assessment];
        }

        // Every file is written before the first case is stored: an exporter error must not leave a case that looks
        // half delivered.
        var contents = orders.Select(o => o.Order is { } order ? exporter.Export(order) : default).ToList();
        var results = new List<ProcessingResult>();
        var deliveredNow = 0;
        for (var i = 0; i < orders.Count; i++)
        {
            var (result, earlier) = await ProcessOrderAsync(mail, orders[i], contents[i], cancellationToken);
            results.Add(result);
            deliveredNow += !earlier && result.Status == CaseStatus.Delivered ? 1 : 0;

            // The folder is probably out of reach. The next run takes the mail up again.
            if (result.Status == CaseStatus.Failed)
            {
                break;
            }
        }

        if (results.Count == 1 && orders.Count == 1)
        {
            return results[0];
        }

        var worst = results.FirstOrDefault(r => r.Status == CaseStatus.Failed)
            ?? results.FirstOrDefault(r => r.Status != CaseStatus.Delivered);

        // A mail whose orders were all delivered before is held like any mail that comes again.
        var status = worst?.Status ?? (deliveredNow > 0 ? CaseStatus.Delivered : CaseStatus.Review);
        return new(
            (worst ?? results[0]).CaseId,
            status,
            [.. (worst is null ? results : [worst]).SelectMany(r => r.Issues).Distinct()],
            results[0].Stage)
        {
            Orders = results,
        };
    }

    // The flag says that this order of a mail with several orders had been delivered before.
    private async Task<(ProcessingResult Result, bool Earlier)> ProcessOrderAsync(
        InboundMail mail,
        MailAssessment assessment,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        var record = assessment.ToRecord(mail);
        if (assessment.Order is not { } order)
        {
            return (await StoreAsync(record, mail, cancellationToken), false);
        }

        var stored = await archive.AddAsync(record, mail.Original, cancellationToken);
        if (stored.PartDelivered)
        {
            return (new(stored.CaseId, CaseStatus.Delivered, [stored.Duplicate!], assessment.Profile!.Stage), true);
        }

        if (stored.Duplicate is not null)
        {
            return (new(stored.CaseId, CaseStatus.Review, [stored.Duplicate]), false);
        }

        var fileName = FilePrefix + stored.CaseId + exporter.FileExtension;
        try
        {
            await archive.AddExportAsync(stored.CaseId, fileName, content, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing has been delivered yet, so the case must not count as possibly delivered.
            return (await FailAsync(stored.CaseId, exception.Message, cancellationToken), false);
        }

        try
        {
            await destination.DeliverAsync(fileName, content, assessment.Profile!.Stage, cancellationToken);
        }
        catch (DeliveryFailedException exception)
        {
            return (await FailAsync(stored.CaseId, exception.Message, cancellationToken), false);
        }

        await archive.MarkDeliveredAsync(stored.CaseId, cancellationToken);
        return (new(stored.CaseId, CaseStatus.Delivered, order.Notes, assessment.Profile.Stage), false);
    }

    private async Task<ProcessingResult> FailAsync(string caseId, string reason, CancellationToken cancellationToken)
    {
        var failed = new Issue(IssueCode.DeliveryFailed, reason);
        await archive.MarkFailedAsync(caseId, failed, cancellationToken);
        return new(caseId, CaseStatus.Failed, [failed]);
    }

    private async Task<ProcessingResult> StoreAsync(CaseRecord record, InboundMail mail, CancellationToken cancellationToken)
    {
        var stored = await archive.AddAsync(record, mail.Original, cancellationToken);
        return new(stored.CaseId, record.Status, record.Issues);
    }
}
