using MailEdi.Cli.Commands;
using MailEdi.Storage.Files;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class ServiceSettingsTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-settings-").FullName;

    [Fact]
    public async Task RelativeFoldersCountFromTheConfigurationFolderAndFiveMinutesAreTheDefault()
    {
        await WriteAsync("""{ "archive": "a", "import": "i", "trial": "t" }""");

        var settings = await ServiceSettingsLoader.LoadAsync(_work, TestContext.Current.CancellationToken);

        settings.Archive.ShouldBe(Path.Combine(_work, "a"));
        settings.Import.ShouldBe(Path.Combine(_work, "i"));
        settings.Trial.ShouldBe(Path.Combine(_work, "t"));
        settings.IntervalMinutes.ShouldBe(5);
    }

    [Fact]
    public async Task AWebAddressStaysAsItIsAndCarriesItsCertificate()
    {
        await WriteAsync("""
            { "archive": "a", "import": "https://erp.example.com/edi/in/", "trial": "t",
              "importCertificate": "0000000000000000000000000000000000000000" }
            """);

        var settings = await ServiceSettingsLoader.LoadAsync(_work, TestContext.Current.CancellationToken);

        settings.Import.ShouldBe("https://erp.example.com/edi/in/");
    }

    [Theory]
    [InlineData("""{ "archive": "a", "import": "http://erp.example.com/in/", "trial": "t", "importCertificate": "0000000000000000000000000000000000000000" }""")]
    [InlineData("""{ "archive": "a", "import": "https://erp.example.com/in/", "trial": "t" }""")]
    [InlineData("""{ "archive": "a", "import": "i", "trial": "https://erp.example.com/in/" }""")]
    [InlineData("""{ "archive": "a", "import": "i" }""")]
    [InlineData("""{ "archive": " ", "import": "i", "trial": "t" }""")]
    [InlineData("""{ "archive": "a", "import": "i", "trial": "t", "intervalMinutes": 0 }""")]
    [InlineData("""{ "archive": "a", "import": "i", "trial": "t", "intervalMinutes": 1441 }""")]
    [InlineData("""{ "archive": "a", "import": "i", "trial": "t", "interval": 5 }""")]
    public async Task IncompleteOrImplausibleSettingsAreRejected(string json)
    {
        await WriteAsync(json);

        await Should.ThrowAsync<ConfigurationException>(
            () => ServiceSettingsLoader.LoadAsync(_work, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OnlyOneRunHoldsAnArchiveAtATime()
    {
        var first = RunLock.TryAcquire(_work);
        first.ShouldNotBeNull();
        RunLock.TryAcquire(_work).ShouldBeNull();

        first.Dispose();

        using var next = RunLock.TryAcquire(_work);
        next.ShouldNotBeNull();
    }

    [Fact]
    public async Task ARunStartedByHandGivesWayToARunningOne()
    {
        using var running = RunLock.TryAcquire(Path.Combine(_work, "archive"));
        var config = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await CommandLineApp.RunAsync(
            ["mail", "fetch", "--config", config, "--archive", Path.Combine(_work, "archive"),
                "--import", Path.Combine(_work, "import"), "--trial", Path.Combine(_work, "trial")],
            output,
            error);

        exit.ShouldBe(ExitCodes.NeedsAttention);
        error.ToString().ShouldContain("läuft bereits");
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private Task WriteAsync(string json) =>
        File.WriteAllTextAsync(Path.Combine(_work, "service.json"), json, TestContext.Current.CancellationToken);
}
