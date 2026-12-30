namespace MailEdi.Application.Mails;

/// <summary>A mail in the mailbox, before its content is read.</summary>
public sealed record MailboxMessage(string Id, DateTimeOffset Received, IReadOnlyList<string> Tags);
