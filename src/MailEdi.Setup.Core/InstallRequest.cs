namespace MailEdi.Setup.Core;

/// <summary>What the administrator chooses.</summary>
/// <param name="ConfigurationSource">
/// Folder with <c>global.json</c>, <c>mailbox.json</c> and <c>partners</c> to take over; <see langword="null"/> keeps
/// the configuration of an earlier installation.
/// </param>
/// <param name="Import">Folder the ERP system imports from, or the https address of a WebDAV folder.</param>
/// <param name="Trial">Folder for the files of partners on trial.</param>
/// <param name="IntervalMinutes">Waiting time between two runs.</param>
/// <param name="ImportCertificate">
/// Certificate for a web address; <see langword="null"/> keeps the one in use.
/// </param>
/// <param name="ReceivedSince">Mails received before this are never touched; <see langword="null"/> keeps the date in use.</param>
/// <param name="Profiles">
/// Folder with <c>global.json</c> and <c>partners</c> shared with the administration app; <see langword="null"/> keeps
/// both on this computer.
/// </param>
public sealed record InstallRequest(
    string? ConfigurationSource,
    string Import,
    string Trial,
    int IntervalMinutes,
    DateTimeOffset? ReceivedSince,
    CertificateFile? ImportCertificate = null,
    string? Profiles = null);

/// <summary>The certificate the ERP system issued for this computer, as a <c>.pfx</c> file with its password.</summary>
public sealed record CertificateFile(string Path, string Password);
