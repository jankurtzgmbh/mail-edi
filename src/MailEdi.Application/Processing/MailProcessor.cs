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
    IOrderDestination destination)
{
    public const string FilePrefix = "MAILEDI_";

    public async Task<ProcessingResult> ProcessAsync(
        InboundMail mail,
        Configuration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(configuration);

        var profiles = configuration.Profiles.Where(p => p.Matches(mail.Sender)).ToList();
        if (profiles.Count == 0)
        {
            return await StoreAsync(Empty(mail, null, CaseStatus.NoProfile), mail, cancellationToken);
        }

        if (profiles.Count > 1)
        {
            var names = string.Join(", ", profiles.Select(p => p.Id));
            var record = Empty(mail, null, CaseStatus.Review, new Issue(IssueCode.SeveralProfiles, names));
            return await StoreAsync(record, mail, cancellationToken);
        }

        var profile = profiles[0];
        if (mail.IsReply)
        {
            return await StoreAsync(Empty(mail, profile, CaseStatus.Query), mail, cancellationToken);
        }

        if (profile.Stage == ProfileStage.Draft)
        {
            var record = Empty(mail, profile, CaseStatus.Review, new Issue(IssueCode.ProfileIsDraft, profile.Id));
            return await StoreAsync(record, mail, cancellationToken);
        }

        return await ProcessOrderAsync(mail, profile, configuration, cancellationToken);
    }

    private async Task<ProcessingResult> ProcessOrderAsync(
        InboundMail mail,
        PartnerProfile profile,
        Configuration configuration,
        CancellationToken cancellationToken)
    {
        var (order, read) = OrderAssembler.Assemble(mail, profile, configuration, documents);
        var record = new CaseRecord(
            profile.Id,
            profile.Version,
            profile.Stage,
            order is null ? CaseStatus.Review : CaseStatus.Delivering,
            mail.MessageId,
            read.Values.GetValueOrDefault(OrderFields.OrderNumber)?.Value,
            order?.Assignment,
            read.Values,
            read.Lines,
            read.Issues);
        if (order is null)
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
        await archive.AddExportAsync(stored.CaseId, fileName, content, cancellationToken);
        await destination.DeliverAsync(fileName, content, profile.Stage, cancellationToken);
        await archive.MarkDeliveredAsync(stored.CaseId, cancellationToken);
        return new(stored.CaseId, CaseStatus.Delivered, order.Notes);
    }

    private async Task<ProcessingResult> StoreAsync(CaseRecord record, InboundMail mail, CancellationToken cancellationToken)
    {
        var stored = await archive.AddAsync(record, mail.Original, cancellationToken);
        return new(stored.CaseId, record.Status, record.Issues);
    }

    private static CaseRecord Empty(InboundMail mail, PartnerProfile? profile, CaseStatus status, Issue? issue = null) =>
        new(
            profile?.Id ?? "UNKNOWN",
            profile?.Version ?? 0,
            profile?.Stage ?? ProfileStage.Draft,
            status,
            mail.MessageId,
            null,
            null,
            new Dictionary<string, ReadValue>(),
            [],
            issue is null ? [] : [issue]);
}
