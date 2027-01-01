namespace MailEdi.Application.Profiles;

/// <summary>
/// What the Windows service needs beyond the mailbox, from <c>service.json</c>: where cases are archived, where the
/// import files of active and of trial partners go, and how long it waits between two runs.
/// </summary>
public sealed record ServiceSettings(string Archive, string Import, string Trial, int IntervalMinutes = 5);
