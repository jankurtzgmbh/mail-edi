using System.Security.Cryptography.X509Certificates;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Mail.Graph;

namespace MailEdi.Service;

/// <summary>The mailbox of one run and what has to be released after it.</summary>
public sealed class MailboxSession(IMailbox mailbox, params IDisposable[] resources) : IDisposable
{
    public IMailbox Mailbox { get; } = mailbox;

    public void Dispose()
    {
        foreach (var resource in resources)
        {
            resource.Dispose();
        }
    }
}

internal static class GraphSession
{
    public static MailboxSession Open(MailboxSettings settings)
    {
        X509Certificate2? certificate = null;
        HttpClient? client = null;
        try
        {
            certificate = CertificateStore.Find(settings.CertificateThumbprint);
            client = new HttpClient();
            return new(new GraphMailbox(client, settings, certificate, TimeProvider.System), client, certificate);
        }
        catch
        {
            client?.Dispose();
            certificate?.Dispose();
            throw;
        }
    }
}
