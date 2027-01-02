using MailEdi.Storage.Files;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class AiSettingsLoaderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mailedi-ai-").FullName;

    [Fact]
    public async Task WithoutTheFileNoModelIsUsed() =>
        (await AiSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken)).ShouldBeNull();

    [Fact]
    public async Task ReadsEndpointAndDeploymentsAndAsksForHighProbability()
    {
        await WriteAsync("https://muster.services.ai.azure.com", "checker", "");

        var settings = await AiSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken);

        settings.ShouldNotBeNull().MinProbability.ShouldBe(0.9);
    }

    [Theory]
    [InlineData("http://muster.services.ai.azure.com", "checker", "", "endpoint")]
    [InlineData("https://example.com", "checker", "", "endpoint")]
    [InlineData("https://muster.services.ai.azure.com", " ", "", "checker deployment")]
    [InlineData("https://muster.services.ai.azure.com", "checker", ", \"minProbability\": 0.2", "minProbability")]
    public async Task AFaultyFileIsRejected(string endpoint, string checker, string more, string message)
    {
        await WriteAsync(endpoint, checker, more);

        var error = await Should.ThrowAsync<ConfigurationException>(
            () => AiSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken));

        error.Message.ShouldContain(message);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Task WriteAsync(string endpoint, string checker, string more) => File.WriteAllTextAsync(
        Path.Combine(_root, "ai.json"),
        $"{{ \"endpoint\": \"{endpoint}\", \"reader\": \"reader\", \"checker\": \"{checker}\"{more} }}",
        TestContext.Current.CancellationToken);
}
