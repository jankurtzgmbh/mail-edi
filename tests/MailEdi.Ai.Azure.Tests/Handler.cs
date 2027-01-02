using System.Net;

namespace MailEdi.Ai.Azure.Tests;

internal sealed class Handler(HttpStatusCode status, string reply) : HttpMessageHandler
{
    public string? Address { get; private set; }

    public string? Authorization { get; private set; }

    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Address = request.RequestUri!.ToString();
        Authorization = request.Headers.Authorization!.ToString();
        Body = await request.Content!.ReadAsStringAsync(cancellationToken);
        return new(status) { Content = new StringContent(reply) };
    }
}
