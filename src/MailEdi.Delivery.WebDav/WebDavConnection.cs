using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace MailEdi.Delivery.WebDav;

/// <summary>The connection to the WebDAV server, signed in with a client certificate.</summary>
public static class WebDavConnection
{
    public static HttpClient Open(X509Certificate2 certificate) =>
        new(
            new SocketsHttpHandler
            {
                // The certificate and the orders go to the configured server only.
                AllowAutoRedirect = false,
                SslOptions = new SslClientAuthenticationOptions
                {
                    ClientCertificates = [certificate],
                    // Also when the server names no issuer that fits: there is no other certificate to offer.
                    LocalCertificateSelectionCallback = (_, _, _, _, _) => certificate,
                },
            },
            disposeHandler: true);

    /// <summary>Asks for the folder itself, which changes nothing on the server.</summary>
    public static async Task CheckAsync(HttpClient client, Uri folder, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), folder);
        request.Headers.Add("Depth", "0");
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.MultiStatus)
        {
            throw new HttpRequestException($"WebDAV PROPFIND: {(int)response.StatusCode} {response.ReasonPhrase}");
        }
    }
}
