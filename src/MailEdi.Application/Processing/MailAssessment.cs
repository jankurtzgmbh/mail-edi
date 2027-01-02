using System.IO.Enumeration;
using System.Security.Cryptography;
using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>
/// What one mail is, decided without storing or delivering anything: the service and the preview of the
/// administration app use the same decision. <paramref name="Order"/> is set only if it can be delivered.
/// </summary>
public sealed record MailAssessment(
    PartnerProfile? Profile,
    CaseStatus Status,
    Order? Order,
    Extraction.Extraction Read)
{
    /// <summary>The file this order was read from, if the mail holds several orders.</summary>
    public Attachment? File { get; init; }

    /// <summary>
    /// The orders of a mail: one, unless the profile reads every fitting file as an order of its own and the mail
    /// carries several. Each file then needs its own order number, otherwise the mail is held as a whole. So is every
    /// order if one of them is held: a person never has to find out which orders of a mail are still missing.
    /// </summary>
    public static IReadOnlyList<MailAssessment> AssessAll(
        InboundMail mail,
        Configuration configuration,
        IDocumentReader documents,
        PartnerProfile? chosen = null,
        AiAnswers? ai = null)
    {
        var whole = Assess(mail, configuration, documents, chosen, ai);

        // A mail that was not read, such as a reply, has no assignment.
        if (whole is not { Profile.Items.OneOrderPerFile: true, Read.Assignment: not null })
        {
            return [whole];
        }

        var profile = whole.Profile;
        var files = mail.Attachments
            .Where(a => FileSystemName.MatchesSimpleExpression(profile.Items.FileNamePattern, a.FileName))
            .ToList();
        if (files.Count < 2)
        {
            return [whole];
        }

        var others = mail.Attachments.Except(files).ToList();
        var orders = files.Select(file =>
        {
            var (order, read) = OrderAssembler.Assemble(
                mail with { Attachments = [file, .. others] }, profile, configuration, documents);
            return new MailAssessment(profile, order is null ? CaseStatus.Review : CaseStatus.Delivering, order, read)
            {
                File = file,
            };
        }).ToList();
        var numbers = orders.Select(o => OrderNumber(o.Read)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (numbers != orders.Count)
        {
            return [whole.Hold([new(IssueCode.OrdersNotSeparable)])];
        }

        return orders.All(o => o.Order is not null)
            ? orders
            : [.. orders.Select(o => o.Order is null ? o : o.Hold([new(IssueCode.OtherOrderHeld)]))];
    }
    /// <summary>
    /// Without <paramref name="chosen"/> the profile is found by the sender, and a draft profile holds the mail, as
    /// in the service. With it the mail is read by that profile, also a draft, to try the profile out.
    /// </summary>
    public static MailAssessment Assess(
        InboundMail mail,
        Configuration configuration,
        IDocumentReader documents,
        PartnerProfile? chosen = null,
        AiAnswers? ai = null)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(configuration);

        var profile = chosen;
        if (profile is null)
        {
            var profiles = configuration.Profiles.Where(p => p.Matches(mail.Sender)).ToList();

            // A broken profile of this sender holds the mail. So does one whose senders are unknown, if no other profile fits.
            var broken = (configuration.BrokenProfiles ?? [])
                .Where(b => b.Senders.Contains(mail.Sender, StringComparer.OrdinalIgnoreCase) || (profiles.Count == 0 && b.Senders.Count == 0))
                .Select(b => b.Id)
                .ToList();
            if (broken.Count > 0)
            {
                return Unread(null, CaseStatus.Review, new Issue(IssueCode.ProfileBroken, string.Join(", ", broken)));
            }

            if (profiles.Count == 0)
            {
                return Unread(null, CaseStatus.NoProfile);
            }

            if (profiles.Count > 1)
            {
                var names = string.Join(", ", profiles.Select(p => p.Id));
                return Unread(null, CaseStatus.Review, new Issue(IssueCode.SeveralProfiles, names));
            }

            profile = profiles[0];
        }

        if (mail.IsReply)
        {
            return Unread(profile, CaseStatus.Query);
        }

        if (chosen is null && profile.Stage == ProfileStage.Draft)
        {
            return Unread(profile, CaseStatus.Review, new Issue(IssueCode.ProfileIsDraft, profile.Id));
        }

        var (order, read) = OrderAssembler.Assemble(mail, profile, configuration, documents, ai);
        return new(profile, order is null ? CaseStatus.Review : CaseStatus.Delivering, order, read);
    }

    /// <summary>This assessment, held for review if there is any reason to.</summary>
    public MailAssessment Hold(IReadOnlyList<Issue> reasons) => reasons.Count == 0
        ? this
        : this with { Status = CaseStatus.Review, Order = null, Read = Read with { Issues = [.. Read.Issues, .. reasons] } };

    /// <summary>
    /// The questions for the model about this mail. Only a mail of a known partner that is read by AI is sent to it:
    /// never one of an unknown sender, a reply or a partner still in draft.
    /// </summary>
    public static IReadOnlyList<AiQuestion> Questions(InboundMail mail, Configuration configuration)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(configuration);

        var profiles = configuration.Profiles.Where(p => p.Matches(mail.Sender)).ToList();
        var broken = (configuration.BrokenProfiles ?? [])
            .Any(b => b.Senders.Contains(mail.Sender, StringComparer.OrdinalIgnoreCase));
        return broken || mail.IsReply || profiles is not [{ Items.ByAi: true, Stage: not ProfileStage.Draft } profile]
            ? []
            : AiReader.Questions(mail.TextBody, configuration.ItemPattern(profile.Items.Identifier));
    }

    /// <summary>The record that goes into the archive.</summary>
    public CaseRecord ToRecord(InboundMail mail)
    {
        ArgumentNullException.ThrowIfNull(mail);
        return new(
            Profile?.Id ?? "UNKNOWN",
            Profile?.Version ?? 0,
            Profile?.Stage ?? ProfileStage.Draft,
            Status,
            mail.MessageId,
            OrderNumber(Read),
            Read.Assignment,
            Read.Values,
            Read.Lines,
            Read.Issues,
            Convert.ToHexString(SHA256.HashData(mail.Original.Span)),
            File is null ? null : Convert.ToHexString(SHA256.HashData(File.Content.Span)));
    }

    private static string? OrderNumber(Extraction.Extraction read) =>
        read.Values.GetValueOrDefault(OrderFields.OrderNumber)?.Value
            ?? read.Issues.FirstOrDefault(i => i.Code == IssueCode.OrderNumberIncomplete)?.Subject;

    private static MailAssessment Unread(PartnerProfile? profile, CaseStatus status, Issue? issue = null) =>
        new(profile, status, null, new(new Dictionary<string, ReadValue>(), [], issue is null ? [] : [issue]));
}
