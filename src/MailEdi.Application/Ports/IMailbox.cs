using MailEdi.Application.Mails;

namespace MailEdi.Application.Ports;

/// <summary>The inbox of the mailbox that receives the orders. All methods throw <see cref="MailboxException"/>.</summary>
public interface IMailbox
{
    /// <summary>All mails received at or after <paramref name="since"/>, tagged ones included.</summary>
    Task<IReadOnlyList<MailboxMessage>> ListAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>The whole mail in MIME format.</summary>
    Task<ReadOnlyMemory<byte>> ReadAsync(string id, CancellationToken cancellationToken);

    /// <summary>The tags a mail has now.</summary>
    Task<IReadOnlyList<string>> TagsAsync(string id, CancellationToken cancellationToken);

    /// <summary>Replaces the tags of a mail. <paramref name="markRead"/> also marks it as read; it is never marked as unread.</summary>
    Task TagAsync(string id, IReadOnlyList<string> tags, bool markRead, CancellationToken cancellationToken);
}
