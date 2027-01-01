using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Mail.Graph;

/// <summary>The inbox of one Microsoft 365 mailbox, read through Microsoft Graph (specification section 3.1).</summary>
public sealed class GraphMailbox(HttpClient client, MailboxSettings settings, X509Certificate2 certificate, TimeProvider time)
    : IMailbox
{
    private const string Graph = "https://graph.microsoft.com/";

    // A token is replaced this long before it ends, so that no request starts with one about to expire.
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    private string? _token;
    private DateTimeOffset _tokenEnds;

    private string Mailbox => Graph + "v1.0/users/" + Uri.EscapeDataString(settings.Address);

    public async Task<IReadOnlyList<MailboxMessage>> ListAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        var from = since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var address = Mailbox + "/mailFolders/inbox/messages?$select=id,receivedDateTime,categories"
            + $"&$filter=receivedDateTime ge {from}&$orderby=receivedDateTime&$top=100";
        var messages = new List<MailboxMessage>();
        while (address is not null)
        {
            using var page = await SendAsync(HttpMethod.Get, address, null, ReadJsonAsync, cancellationToken);
            foreach (var message in page.RootElement.GetProperty("value").EnumerateArray())
            {
                messages.Add(new(
                    message.GetProperty("id").GetString()!,
                    message.GetProperty("receivedDateTime").GetDateTimeOffset(),
                    Categories(message)));
            }

            address = page.RootElement.TryGetProperty("@odata.nextLink", out var next) ? next.GetString() : null;

            // The token goes to Microsoft Graph only, whatever an answer names as the next page.
            if (address is not null && !address.StartsWith(Graph, StringComparison.Ordinal))
            {
                throw new MailboxException("Microsoft Graph named a next page on another server.");
            }
        }

        return messages;
    }

    public Task<ReadOnlyMemory<byte>> ReadAsync(string id, CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Get,
            Message(id) + "/$value",
            null,
            async (content, token) => (ReadOnlyMemory<byte>)await content.ReadAsByteArrayAsync(token),
            cancellationToken);

    public async Task<IReadOnlyList<string>> TagsAsync(string id, CancellationToken cancellationToken)
    {
        using var message = await SendAsync(
            HttpMethod.Get, Message(id) + "?$select=categories", null, ReadJsonAsync, cancellationToken);
        return message.RootElement.TryGetProperty("categories", out _)
            ? Categories(message.RootElement)
            : throw new MailboxException("Microsoft Graph did not name the categories of the mail.");
    }

    public async Task TagAsync(string id, IReadOnlyList<string> tags, bool markRead, CancellationToken cancellationToken)
    {
        var change = new Dictionary<string, object> { ["categories"] = tags };
        if (markRead)
        {
            change["isRead"] = true;
        }

        using var body = JsonContent.Create(change);
        await SendAsync(HttpMethod.Patch, Message(id), body, (_, _) => Task.FromResult(true), cancellationToken);
    }

    private static IReadOnlyList<string> Categories(JsonElement message) =>
        [.. message.GetProperty("categories").EnumerateArray().Select(c => c.GetString()!)];

    private string Message(string id) => Mailbox + "/messages/" + Uri.EscapeDataString(id);

    private static async Task<JsonDocument> ReadJsonAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string address,
        HttpContent? body,
        Func<HttpContent, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        var token = await TokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(method, address) { Content = body };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await ExchangeAsync("Microsoft Graph", request, read, cancellationToken);
    }

    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (_token is not null && now < _tokenEnds - Margin)
        {
            return _token;
        }

        var address = $"https://login.microsoftonline.com/{Uri.EscapeDataString(settings.TenantId)}/oauth2/v2.0/token";
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = settings.ClientId,
                ["scope"] = Graph + ".default",
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
                ["client_assertion"] = ClientAssertion.Create(certificate, settings.ClientId, address, now),
            }),
        };
        using var answer = await ExchangeAsync("Sign-in", request, ReadJsonAsync, cancellationToken);
        _token = answer.RootElement.GetProperty("access_token").GetString()!;
        _tokenEnds = now.AddSeconds(answer.RootElement.GetProperty("expires_in").GetInt32());
        return _token;
    }

    // Every failure of the connection or the server becomes a MailboxException; a cancellation by the caller stays one.
    private async Task<T> ExchangeAsync<T>(
        string service,
        HttpRequestMessage request,
        Func<HttpContent, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(cancellationToken);
                detail = detail.Length > 500 ? detail[..500] : detail;
                throw new MailboxException($"{service}: {(int)response.StatusCode} {response.ReasonPhrase} {detail}");
            }

            return await read(response.Content, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or IOException or OperationCanceledException
                or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new MailboxException($"{service}: {exception.Message}", exception);
        }
    }
}
