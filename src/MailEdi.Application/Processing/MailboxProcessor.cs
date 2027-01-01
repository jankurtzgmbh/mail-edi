using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Application.Processing;

/// <summary>One pass over the mailbox: every mail without a tag is processed, oldest first, and then tagged.</summary>
public sealed class MailboxProcessor(IMailbox mailbox, IMailParser parser, MailProcessor processor)
{
    /// <summary>
    /// <paramref name="stop"/> ends the run between two mails: the mail in work is finished, so that stopping never
    /// leaves a delivery of which nobody knows whether it arrived.
    /// </summary>
    public async Task<IReadOnlyList<MailboxOutcome>> RunAsync(
        Configuration configuration,
        MailboxSettings settings,
        CancellationToken cancellationToken,
        CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(settings);

        var tags = settings.Tags ?? new MailboxTags();
        var waiting = await WaitingAsync(mailbox, settings, cancellationToken);
        var outcomes = new List<MailboxOutcome>();
        foreach (var message in waiting)
        {
            if (stop.IsCancellationRequested)
            {
                break;
            }

            var subject = "";
            ProcessingResult? result = null;
            try
            {
                // A run takes a while: somebody may have dealt with the mail since it was listed.
                if (IsTagged(await mailbox.TagsAsync(message.Id, cancellationToken), tags))
                {
                    continue;
                }

                var mail = parser.Parse(await mailbox.ReadAsync(message.Id, cancellationToken));
                subject = mail.Subject;
                result = await processor.ProcessAsync(mail, configuration, cancellationToken);

                // Nothing arrived, so the mail stays untagged for the next run. The folder is probably out of
                // reach: going on would only fail the following orders too.
                if (result.Status == CaseStatus.Failed)
                {
                    outcomes.Add(new(message.Received, subject, result));
                    break;
                }

                var tag = TagFor(result, tags);
                // Writing replaces all tags, so those set in the meantime are read again first.
                var current = await mailbox.TagsAsync(message.Id, cancellationToken);
                await mailbox.TagAsync(
                    message.Id,
                    [.. current.Where(t => !string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)), tag],
                    tag == tags.Processed,
                    cancellationToken);
                outcomes.Add(new(message.Received, subject, result));
            }
#pragma warning disable CA1031 // One mail that cannot be handled must not keep the others waiting.
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                outcomes.Add(new(message.Received, subject, result, exception.Message));
            }
        }

        return outcomes;
    }

    /// <summary>The mails the next run would process. Changes nothing.</summary>
    public static async Task<IReadOnlyList<MailboxMessage>> WaitingAsync(
        IMailbox mailbox,
        MailboxSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(settings);

        var known = settings.Tags ?? new MailboxTags();
        var messages = await mailbox.ListAsync(settings.ReceivedSince, cancellationToken);
        return [.. messages
            .Where(m => m.Received >= settings.ReceivedSince)
            .Where(m => !IsTagged(m.Tags, known))
            .OrderBy(m => m.Received)];
    }

    private static bool IsTagged(IReadOnlyList<string> found, MailboxTags known) =>
        found.Any(t => known.All.Contains(t, StringComparer.OrdinalIgnoreCase));

    // A file for a partner on trial only reached the test folder: somebody still has to enter the order, so the
    // mail stays unread.
    private static string TagFor(ProcessingResult result, MailboxTags tags) => result.Status switch
    {
        CaseStatus.Delivered => result.Stage == ProfileStage.Trial ? tags.Trial : tags.Processed,
        CaseStatus.Query => tags.Query,
        CaseStatus.NoProfile => tags.NoProfile,
        _ => tags.Review,
    };
}
