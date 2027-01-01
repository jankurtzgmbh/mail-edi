namespace MailEdi.Setup.Core;

/// <summary>What the administrator chooses.</summary>
/// <param name="ConfigurationSource">
/// Folder with <c>global.json</c>, <c>mailbox.json</c> and <c>partners</c> to take over; <see langword="null"/> keeps
/// the configuration of an earlier installation.
/// </param>
/// <param name="Import">Folder the ERP system imports from.</param>
/// <param name="Trial">Folder for the files of partners on trial.</param>
/// <param name="IntervalMinutes">Waiting time between two runs.</param>
/// <param name="ReceivedSince">Mails received before this are never touched; <see langword="null"/> keeps the date in use.</param>
public sealed record InstallRequest(
    string? ConfigurationSource,
    string Import,
    string Trial,
    int IntervalMinutes,
    DateTimeOffset? ReceivedSince);
