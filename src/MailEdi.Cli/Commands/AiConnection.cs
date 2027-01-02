using System.Security.Cryptography.X509Certificates;
using MailEdi.Ai.AzureDecision;
using MailEdi.Application.Ports;
using MailEdi.Mail.Graph;
using MailEdi.Storage.Files;

namespace MailEdi.Cli.Commands;

/// <summary>The model of <c>ai.json</c>, signed in with the app registration of the mailbox.</summary>
internal sealed class AiConnection(IMailAi model, double minProbability, HttpClient client, X509Certificate2 certificate)
    : IDisposable
{
    public IMailAi Model => model;

    public double MinProbability => minProbability;

    /// <summary>Null if the folder names no model.</summary>
    public static async Task<AiConnection?> OpenAsync(string configFolder, CancellationToken cancellationToken)
    {
        if (await AiSettingsLoader.LoadAsync(configFolder, cancellationToken) is not { } settings)
        {
            return null;
        }

        var mailbox = await MailboxSettingsLoader.LoadAsync(configFolder, cancellationToken);
        var certificate = CertificateStore.Find(mailbox.CertificateThumbprint);
        var client = new HttpClient();
        var signIn = new EntraSignIn(
            client, mailbox.TenantId, mailbox.ClientId, certificate,
            "https://cognitiveservices.azure.com/.default", TimeProvider.System);
        return new(new DecisionModel(client, settings, signIn.TokenAsync), settings.MinProbability, client, certificate);
    }

    public void Dispose()
    {
        client.Dispose();
        certificate.Dispose();
    }
}
