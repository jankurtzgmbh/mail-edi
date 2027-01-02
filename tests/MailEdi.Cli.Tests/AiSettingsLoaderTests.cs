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
    public async Task ReadsEndpointAndDeploymentAndAsksForHighProbability()
    {
        await WriteAsync("https://muster.services.ai.azure.com", "decision", "");

        var settings = await AiSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken);

        settings.ShouldNotBeNull().MinProbability.ShouldBe(0.9);
    }

    [Theory]
    [InlineData("http://muster.services.ai.azure.com", "decision", "", "endpoint")]
    [InlineData("https://example.com", "decision", "", "endpoint")]
    [InlineData("https://muster.services.ai.azure.com", " ", "", "deployment")]
    [InlineData("https://muster.services.ai.azure.com", "decision", ", \"minProbability\": 0.2", "minProbability")]
    public async Task AFaultyFileIsRejected(string endpoint, string deployment, string more, string message)
    {
        await WriteAsync(endpoint, deployment, more);

        var error = await Should.ThrowAsync<ConfigurationException>(
            () => AiSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken));

        error.Message.ShouldContain(message);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Task WriteAsync(string endpoint, string deployment, string more) => File.WriteAllTextAsync(
        Path.Combine(_root, "ai.json"),
        $"{{ \"endpoint\": \"{endpoint}\", \"deployment\": \"{deployment}\"{more} }}",
        TestContext.Current.CancellationToken);
}
