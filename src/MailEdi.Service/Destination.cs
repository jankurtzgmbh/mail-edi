using System.Security.Cryptography.X509Certificates;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Delivery.WebDav;
using MailEdi.Mail.Graph;
using MailEdi.Storage.Files;

namespace MailEdi.Service;

/// <summary>Where the import files of one run go, and what has to be released after it.</summary>
internal sealed class Destination(IOrderDestination orders, params IDisposable[] resources) : IDisposable
{
    public IOrderDestination Orders { get; } = orders;

    public static Destination Open(ServiceSettings settings)
    {
        if (!ServiceSettings.IsWebAddress(settings.Import))
        {
            return new(new FolderOrderDestination(settings.Import, settings.Trial));
        }

        X509Certificate2? certificate = null;
        HttpClient? client = null;
        try
        {
            certificate = CertificateStore.Find(settings.ImportCertificate!);
            client = WebDavConnection.Open(certificate);
            // The folder destination writes the trial files only; its import folder is never used.
            var trial = new FolderOrderDestination(Path.Combine(settings.Archive, "unused"), settings.Trial);
            return new(new WebDavOrderDestination(client, new Uri(settings.Import), trial), client, certificate);
        }
        catch
        {
            client?.Dispose();
            certificate?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var resource in resources)
        {
            resource.Dispose();
        }
    }
}
