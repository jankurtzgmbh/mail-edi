using System.Text.Json;
using MailEdi.Application.Ports;

namespace MailEdi.Mail.Graph;

/// <summary>One request to a Microsoft service.</summary>
internal static class HttpExchange
{
    // Every failure of the connection or the server becomes a MailboxException; a cancellation by the caller stays one.
    public static async Task<T> SendAsync<T>(
        HttpClient client,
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
