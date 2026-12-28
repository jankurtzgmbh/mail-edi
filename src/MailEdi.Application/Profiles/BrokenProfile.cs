namespace MailEdi.Application.Profiles;

/// <summary>
/// A partner profile that cannot be used. <paramref name="Senders"/> are those that could still be read from it; their
/// mails are held, so that no other profile takes them over.
/// </summary>
public sealed record BrokenProfile(string Id, string Problem, IReadOnlyList<string> Senders);
