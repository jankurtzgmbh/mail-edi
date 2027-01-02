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
        var assessment = MailAssessment.Assess(mail, configuration, documents, ai: answers);
        if (answers is not null && assessment.Order is { } read)
        {
            var check = await ai!.Checker.ChooseAsync(mail.TextBody, AiCheck.Questions(read), cancellationToken);
            assessment = assessment.Hold(AiCheck.Doubts(read, check, ai.MinProbability));
        }

        var record = assessment.ToRecord(mail);
        if (assessment.Order is not { } order)
        {
            return await StoreAsync(record, mail, cancellationToken);
        }

        // Export before the case is stored: an exporter error must not leave a case that looks half delivered.
        var content = exporter.Export(order);
        var stored = await archive.AddAsync(record, mail.Original, cancellationToken);
        if (stored.Duplicate is not null)
        {
            return new(stored.CaseId, CaseStatus.Review, [stored.Duplicate]);
        }

        var fileName = FilePrefix + stored.CaseId + exporter.FileExtension;
        try
        {
            await archive.AddExportAsync(stored.CaseId, fileName, content, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing has been delivered yet, so the case must not count as possibly delivered.
            return await FailAsync(stored.CaseId, exception.Message, cancellationToken);
        }

        try
        {
            await destination.DeliverAsync(fileName, content, assessment.Profile!.Stage, cancellationToken);
        }
        catch (DeliveryFailedException exception)
        {
            return await FailAsync(stored.CaseId, exception.Message, cancellationToken);
        }

        await archive.MarkDeliveredAsync(stored.CaseId, cancellationToken);
        return new(stored.CaseId, CaseStatus.Delivered, order.Notes, assessment.Profile.Stage);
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
