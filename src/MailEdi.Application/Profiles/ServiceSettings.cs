namespace MailEdi.Application.Profiles;

/// <summary>
/// What the Windows service needs beyond the mailbox, from <c>service.json</c>: where cases are archived, where the
/// import files of active and of trial partners go, and how long it waits between two runs. <paramref name="Import"/>
/// is a folder or the https address of a WebDAV folder; the latter needs the client certificate of
/// <paramref name="ImportCertificate"/> (thumbprint in the Windows certificate store). <paramref name="Profiles"/> is a
/// folder with <c>global.json</c> and <c>partners</c> that the service shares with the administration app; without it
/// both lie beside <c>service.json</c>.
/// </summary>
public sealed record ServiceSettings(string Archive, string Import, string Trial, int IntervalMinutes = 5, string? ImportCertificate = null,
    string? Profiles = null)
{
    public static bool IsWebAddress(string import) => import?.Contains("://", StringComparison.Ordinal) == true;
}
