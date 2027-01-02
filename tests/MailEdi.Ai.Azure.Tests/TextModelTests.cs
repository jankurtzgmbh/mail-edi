using System.Net;
using System.Text.Json;
using MailEdi.Application.Ports;
using Shouldly;
using Xunit;

namespace MailEdi.Ai.Azure.Tests;

public sealed class TextModelTests
{
    private static readonly AiQuestion[] Questions =
        [new("Name", "Which line?", new Dictionary<string, string> { ["line1"] = "Erika Beispiel", ["none"] = "No line." })];

    [Theory]
    [InlineData("line1", 1.0)]
    [InlineData("unsure", 0.0)]
    public async Task AsksForKeysInAFixedShape(string choice, double probability)
    {
        var handler = new Handler(HttpStatusCode.OK, Reply($$"""{"Name":"{{choice}}"}"""));

        var answers = await Model(handler).ChooseAsync("Erika Beispiel", Questions, TestContext.Current.CancellationToken);

        answers["Name"].ShouldBe(new AiAnswer(choice, probability));
        handler.Address.ShouldBe("https://muster.services.ai.azure.com/openai/v1/chat/completions");
        using var sent = JsonDocument.Parse(handler.Body!);
        sent.RootElement.GetProperty("model").GetString().ShouldBe("reader");
        var format = sent.RootElement.GetProperty("response_format").GetProperty("json_schema");
        format.GetProperty("strict").GetBoolean().ShouldBeTrue();
        format.GetProperty("schema").GetProperty("required")[0].GetString().ShouldBe("Name");
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "Erika Beispiel")]
    [InlineData(HttpStatusCode.OK, "not JSON")]
    [InlineData(HttpStatusCode.OK, """{"choices":[]}""")]
    [InlineData(HttpStatusCode.OK, """{"choices":[{"message":{"content":null}}]}""")]
    [InlineData(HttpStatusCode.OK, """{"choices":[{"message":{"content":"Erika Beispiel"}}]}""")]
    public async Task AFailureIsReportedWithoutTheMail(HttpStatusCode status, string reply)
    {
        var model = Model(new Handler(status, reply));

        var failure = await Should.ThrowAsync<AiException>(
            () => model.ChooseAsync("Erika Beispiel", Questions, TestContext.Current.CancellationToken));

        failure.Message.ShouldNotContain("Erika");
    }

    private static string Reply(string content) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });

    private static TextModel Model(Handler handler) => new(
        new HttpClient(handler),
        new("https://muster.services.ai.azure.com", "reader", "decision"),
        _ => Task.FromResult("token"));
}
