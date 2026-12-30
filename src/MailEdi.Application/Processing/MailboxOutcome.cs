namespace MailEdi.Application.Processing;

/// <summary>
/// What happened to one mail of the mailbox. <paramref name="Result"/> is missing if the mail could not be
/// processed; <paramref name="Error"/> says what went wrong, then or while the mail was tagged.
/// </summary>
public sealed record MailboxOutcome(DateTimeOffset Received, string Subject, ProcessingResult? Result, string? Error = null);
