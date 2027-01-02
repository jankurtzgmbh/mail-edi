using System.Net;
using System.Text.Json;
using MailEdi.Application.Ports;
using Shouldly;
using Xunit;

namespace MailEdi.Ai.AzureDecision.Tests;

public sealed class DecisionModelTests
{
    private static readonly AiQuestion[] Questions =
        [new("Name", "Which line?", new Dictionary<string, string> { ["line1"] = "Erika Beispiel", ["none"] = "No line." })];

    [Theory]
    [InlineData("""{"answers":{"Name":{"type":"choice","choice":"line1","probabilities":{"line1":0.97,"none":0.03}}}}""")]
    [InlineData("""{"Name":{"type":"choice","choice":"line1","probabilities":{"line1":0.97,"none":0.03}}}""")]
    public async Task AsksChoiceQuestionsAndReadsTheProbabilityOfTheChoice(string reply)
    {
        var handler = new Handler(HttpStatusCode.OK, reply);

        var answers = await Model(handler).ChooseAsync("Erika Beispiel", Questions, TestContext.Current.CancellationToken);

        answers["Name"].ShouldBe(new AiAnswer("line1", 0.97));
        handler.Address.ShouldBe("https://muster.services.ai.azure.com/providers/microsoft/v1/systemone");
        handler.Authorization.ShouldBe("Bearer token");
        using var sent = JsonDocument.Parse(handler.Body!);
        sent.RootElement.GetProperty("model").GetString().ShouldBe("decision");
        var question = sent.RootElement.GetProperty("questions").GetProperty("Name");
        question.GetProperty("type").GetString().ShouldBe("choice");
        question.GetProperty("criteria").GetProperty("line1").GetString().ShouldBe("Erika Beispiel");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Erika Beispiel")]
    [InlineData(HttpStatusCode.OK, "not JSON")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task AFailureIsReportedWithoutTheMail(HttpStatusCode status, string reply)
    {
        var model = Model(new Handler(status, reply));

        var failure = await Should.ThrowAsync<AiException>(
            () => model.ChooseAsync("Erika Beispiel", Questions, TestContext.Current.CancellationToken));

        failure.Message.ShouldNotContain("Erika");
    }

    private static DecisionModel Model(Handler handler) => new(
        new HttpClient(handler),
        new("https://muster.services.ai.azure.com", "decision"),
        _ => Task.FromResult("token"));

    private sealed class Handler(HttpStatusCode status, string reply) : HttpMessageHandler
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
}
