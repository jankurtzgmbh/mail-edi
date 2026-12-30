using MailEdi.Storage.Files;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class MailboxSettingsLoaderTests : IDisposable
{
    private static readonly string Sample = Path.Combine(AppContext.BaseDirectory, "samples", "config", "mailbox.json");

    private readonly string _root = Directory.CreateTempSubdirectory("mailedi-settings-").FullName;

    [Fact]
    public async Task TheSampleIsValid()
    {
        var settings = await MailboxSettingsLoader.LoadAsync(
            Path.GetDirectoryName(Sample)!, TestContext.Current.CancellationToken);

        settings.Address.ShouldBe("bestellungen@example.com");
        settings.Tags!.All.ShouldBeUnique();
    }

    [Theory]
    [InlineData("\"receivedSince\"", "\"since\"", "since")]
    [InlineData("00000000-0000-0000-0000-000000000001", "contoso", "tenantId")]
    [InlineData("00000000-0000-0000-0000-000000000002", "", "clientId")]
    [InlineData("bestellungen@example.com", "bestellungen", "address")]
    [InlineData("\"0000000000000000000000000000000000000000\"", "\"00\"", "certificateThumbprint")]
    [InlineData("MailEDI prüfen", "MailEDI verarbeitet", "same name")]
    [InlineData("MailEDI prüfen", " ", "empty tag")]
    public async Task AFaultyFileIsRejected(string old, string changed, string message)
    {
        var text = await File.ReadAllTextAsync(Sample, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(_root, "mailbox.json"),
            text.Replace(old, changed, StringComparison.Ordinal),
            TestContext.Current.CancellationToken);

        var error = await Should.ThrowAsync<ConfigurationException>(
            () => MailboxSettingsLoader.LoadAsync(_root, TestContext.Current.CancellationToken));

        error.Message.ShouldContain(message);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
