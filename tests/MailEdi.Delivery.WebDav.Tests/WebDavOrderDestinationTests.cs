using System.Net;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using Shouldly;
using Xunit;

namespace MailEdi.Delivery.WebDav.Tests;

public sealed class WebDavOrderDestinationTests : IDisposable
{
    private readonly Server _server = new();

    private readonly Folder _trial = new();

    private readonly HttpClient _client;

    public WebDavOrderDestinationTests() => _client = new HttpClient(_server);

    [Fact]
    public async Task TheFileIsUploadedUnderATemporaryNameAndThenRenamedWithoutOverwriting()
    {
        await DeliverAsync(ProfileStage.Active);

        _server.Requests.ShouldBe(
        [
            "PUT /erp/in/MAILEDI_1.xml.tmp If-None-Match: *",
            "MOVE /erp/in/MAILEDI_1.xml.tmp Destination: https://erp.example.com/erp/in/MAILEDI_1.xml Overwrite: F",
        ]);
    }

    [Fact]
    public async Task FilesOfPartnersOnTrialNeverReachTheServer()
    {
        await DeliverAsync(ProfileStage.Trial);

        _server.Requests.ShouldBeEmpty();
        _trial.Delivered.ShouldBe(["MAILEDI_1.xml"]);
    }

    [Theory]
    [InlineData("PUT", HttpStatusCode.Forbidden)]
    [InlineData("PUT", HttpStatusCode.Found)]
    [InlineData("MOVE", HttpStatusCode.PreconditionFailed)]
    [InlineData("MOVE", HttpStatusCode.MultiStatus)]
    public async Task ARefusalMeansThatTheFileDidNotArrive(string method, HttpStatusCode status)
    {
        _server.Answers[method] = () => new(status);

        await Should.ThrowAsync<DeliveryFailedException>(() => DeliverAsync(ProfileStage.Active));
    }

    [Fact]
    public async Task AServerThatCannotBeReachedMeansThatTheFileDidNotArrive()
    {
        _server.Answers["PUT"] = () => throw new HttpRequestException("unreachable");

        await Should.ThrowAsync<DeliveryFailedException>(() => DeliverAsync(ProfileStage.Active));
    }

    [Fact]
    public async Task AnUnclearRenameFailsAsLongAsTheTemporaryFileIsThere()
    {
        _server.Answers["MOVE"] = () => throw new HttpRequestException("connection lost");

        await Should.ThrowAsync<DeliveryFailedException>(() => DeliverAsync(ProfileStage.Active));

        _server.Requests[^1].ShouldStartWith("DELETE /erp/in/MAILEDI_1.xml.tmp");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AnUnclearRenameStaysOpenWhenTheTemporaryFileIsNotFound(HttpStatusCode head)
    {
        _server.Answers["MOVE"] = () => new(HttpStatusCode.BadGateway);
        _server.Answers["HEAD"] = () => new(head);

        // Not a DeliveryFailedException: the order must not be sent again by itself.
        await Should.ThrowAsync<IOException>(() => DeliverAsync(ProfileStage.Active));
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private Task DeliverAsync(ProfileStage stage) =>
        new WebDavOrderDestination(_client, new Uri("https://erp.example.com/erp/in"), _trial)
            .DeliverAsync("MAILEDI_1.xml", new byte[] { 1 }, stage, TestContext.Current.CancellationToken);

    private sealed class Server : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public Dictionary<string, Func<HttpResponseMessage>> Answers { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Select(h => $" {h.Key}: {string.Join(",", h.Value)}");
            Requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}{string.Concat(headers)}");
            return Task.FromResult(Answers.TryGetValue(request.Method.Method, out var answer)
                ? answer()
                : new HttpResponseMessage(request.Method.Method == "HEAD" ? HttpStatusCode.OK : HttpStatusCode.Created));
        }
    }

    private sealed class Folder : IOrderDestination
    {
        public List<string> Delivered { get; } = [];

        public Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken)
        {
            Delivered.Add(fileName);
            return Task.CompletedTask;
        }
    }
}
