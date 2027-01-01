using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using Shouldly;
using Xunit;

namespace MailEdi.Mail.Graph.Tests;

public sealed class GraphMailboxTests : IDisposable
{
    private const string Token = """{ "access_token": "token-1", "expires_in": 3599 }""";

    private const string Mailbox = "https://graph.microsoft.com/v1.0/users/orders%40example.com";

    private static readonly MailboxSettings Settings = new(
        "00000000-0000-0000-0000-000000000001",
        "00000000-0000-0000-0000-000000000002",
        "orders@example.com",
        "not used here",
        new(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(1)));

    private readonly RSA _key = RSA.Create(2048);
    private readonly X509Certificate2 _certificate;
    private readonly Server _server = new();
    private readonly HttpClient _client;
    private readonly GraphMailbox _mailbox;

    public GraphMailboxTests()
    {
        var request = new CertificateRequest("CN=MailEDI test", _key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        _certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(200));
        _client = new(_server);
        _mailbox = new(_client, Settings, _certificate, TimeProvider.System);
    }

    [Fact]
    public async Task SignsInWithTheCertificate()
    {
        _server.Answer(Token);
        _server.Answer("""{ "value": [] }""");

        await _mailbox.ListAsync(Settings.ReceivedSince, TestContext.Current.CancellationToken);

        var signIn = _server.Requests[0];
        const string address = "https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001/oauth2/v2.0/token";
        signIn.Address.ShouldBe(address);
        var form = signIn.Body.Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        form["grant_type"].ShouldBe("client_credentials");
        form["client_assertion_type"].ShouldBe("urn:ietf:params:oauth:client-assertion-type:jwt-bearer");

        var parts = form["client_assertion"].Split('.');
        using var header = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[0]));
        header.RootElement.GetProperty("alg").GetString().ShouldBe("PS256");
        header.RootElement.GetProperty("x5t#S256").GetString()
            .ShouldBe(Base64Url.EncodeToString(SHA256.HashData(_certificate.RawData)));
        using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
        claims.RootElement.GetProperty("aud").GetString().ShouldBe(address);
        claims.RootElement.GetProperty("iss").GetString().ShouldBe(Settings.ClientId);
        claims.RootElement.GetProperty("sub").GetString().ShouldBe(Settings.ClientId);
        _key.VerifyData(
            Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]),
            Base64Url.DecodeFromChars(parts[2]),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pss).ShouldBeTrue();
    }

    [Fact]
    public async Task ReadsTheCategoriesAMailHasNow()
    {
        _server.Answer(Token);
        _server.Answer("""{ "id": "a", "categories": ["Wichtig"] }""");

        var tags = await _mailbox.TagsAsync("a", TestContext.Current.CancellationToken);

        tags.ShouldBe(["Wichtig"]);
        _server.Requests[1].Address.ShouldBe(Mailbox + "/messages/a?$select=categories");
    }

    [Fact]
    public async Task ListsEveryPageOfTheInbox()
    {
        const string next = Mailbox + "/mailFolders/inbox/messages?$skip=1";
        _server.Answer(Token);
        _server.Answer($$"""
            { "value": [ { "id": "a", "receivedDateTime": "2026-12-02T08:00:00Z", "categories": ["Wichtig"] } ],
              "@odata.nextLink": "{{next}}" }
            """);
        _server.Answer("""{ "value": [ { "id": "b", "receivedDateTime": "2026-12-03T08:00:00Z", "categories": [] } ] }""");

        var messages = await _mailbox.ListAsync(Settings.ReceivedSince, TestContext.Current.CancellationToken);

        messages.Select(m => m.Id).ShouldBe(["a", "b"]);
        messages[0].Tags.ShouldBe(["Wichtig"]);
        messages[0].Received.ShouldBe(new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        _server.Requests.Count.ShouldBe(3);
        Uri.UnescapeDataString(_server.Requests[1].Address).ShouldContain("receivedDateTime ge 2026-11-30T23:00:00Z");
        _server.Requests[2].Address.ShouldBe(next);
        _server.Requests[2].Authorization.ShouldBe("Bearer token-1");
    }

    [Fact]
    public async Task TheTokenIsNotSentToAnotherServer()
    {
        _server.Answer(Token);
        _server.Answer("""{ "value": [], "@odata.nextLink": "https://elsewhere.example.com/next" }""");

        await Should.ThrowAsync<MailboxException>(
            () => _mailbox.ListAsync(Settings.ReceivedSince, TestContext.Current.CancellationToken));

        _server.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ReadsTheWholeMailAndTagsIt()
    {
        _server.Answer(Token);
        _server.Answer("Subject: Test\r\n\r\nText");
        _server.Answer("{}");
        _server.Answer("{}");
        var token = TestContext.Current.CancellationToken;

        var content = await _mailbox.ReadAsync("id=1", token);
        await _mailbox.TagAsync("id=1", ["A", "B"], markRead: true, token);
        await _mailbox.TagAsync("id=1", ["A"], markRead: false, token);

        Encoding.UTF8.GetString(content.Span).ShouldBe("Subject: Test\r\n\r\nText");
        _server.Requests[1].Address.ShouldBe(Mailbox + "/messages/id%3D1/$value");
        _server.Requests[2].Method.ShouldBe(HttpMethod.Patch);
        _server.Requests[2].Address.ShouldBe(Mailbox + "/messages/id%3D1");
        _server.Requests[2].Body.ShouldBe("""{"categories":["A","B"],"isRead":true}""");
        _server.Requests[3].Body.ShouldBe("""{"categories":["A"]}""");
    }

    [Fact]
    public async Task ARefusalNamesStatusAndReason()
    {
        _server.Answer(Token);
        _server.Answer("""{ "error": { "code": "ErrorAccessDenied" } }""", HttpStatusCode.Forbidden);

        var error = await Should.ThrowAsync<MailboxException>(
            () => _mailbox.ReadAsync("a", TestContext.Current.CancellationToken));

        error.Message.ShouldContain("403");
        error.Message.ShouldContain("ErrorAccessDenied");
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
        _certificate.Dispose();
        _key.Dispose();
    }

    private sealed record Request(HttpMethod Method, string Address, string Body, string? Authorization);

    private sealed class Server : HttpMessageHandler
    {
        private readonly Queue<(string Body, HttpStatusCode Status)> _answers = new();

        public List<Request> Requests { get; } = [];

        public void Answer(string body, HttpStatusCode status = HttpStatusCode.OK) => _answers.Enqueue((body, status));

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new(request.Method, request.RequestUri!.OriginalString, body, request.Headers.Authorization?.ToString()));
            var (answer, status) = _answers.Dequeue();
            return new(status) { Content = new StringContent(answer) };
        }
    }
}
