using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace MailEdi.Mail.Graph;

/// <summary>Signs the app registration in with its certificate, for one Microsoft service named by its scope.</summary>
public sealed class EntraSignIn(
    HttpClient client,
    string tenantId,
    string clientId,
    X509Certificate2 certificate,
    string scope,
    TimeProvider time)
{
    // A token is replaced this long before it ends, so that no request starts with one about to expire.
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    private string? _token;
    private DateTimeOffset _tokenEnds;

    public async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (_token is not null && now < _tokenEnds - Margin)
        {
            return _token;
        }

        var address = $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenantId)}/oauth2/v2.0/token";
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["scope"] = scope,
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
                ["client_assertion"] = ClientAssertion.Create(certificate, clientId, address, now),
            }),
        };
        using var answer = await HttpExchange.SendAsync(
            client,
            "Sign-in",
            request,
            async (content, token) =>
            {
                await using var stream = await content.ReadAsStreamAsync(token);
                return await JsonDocument.ParseAsync(stream, cancellationToken: token);
            },
            cancellationToken);
        _token = answer.RootElement.GetProperty("access_token").GetString()!;
        _tokenEnds = now.AddSeconds(answer.RootElement.GetProperty("expires_in").GetInt32());
        return _token;
    }
}
