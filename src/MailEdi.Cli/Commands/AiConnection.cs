using System.Security.Cryptography.X509Certificates;
using MailEdi.Ai.Azure;
using MailEdi.Application.Processing;
using MailEdi.Mail.Graph;
using MailEdi.Storage.Files;

namespace MailEdi.Cli.Commands;

/// <summary>The models of <c>ai.json</c>, signed in with the app registration of the mailbox.</summary>
internal sealed class AiConnection(AiModels models, HttpClient client, X509Certificate2 certificate) : IDisposable
{
    public AiModels Models => models;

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
        EntraSignIn SignIn(string scope) => new(
            client, mailbox.TenantId, mailbox.ClientId, certificate, scope, TimeProvider.System);

        // Each service has its own audience for the token.
        var reader = new TextModel(client, settings, SignIn("https://ai.azure.com/.default").TokenAsync);
        var checker = new DecisionModel(client, settings, SignIn("https://cognitiveservices.azure.com/.default").TokenAsync);
        return new(new(reader, checker, settings.MinProbability), client, certificate);
    }

    public void Dispose()
    {
        client.Dispose();
        certificate.Dispose();
    }
}
