using System.Text.RegularExpressions;
using MailEdi.Storage.Files;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class ConfigurationLoaderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mailedi-config-").FullName;

    [Fact]
    public async Task AWarehouseRuleMayLeaveOutTheDeliveryNumber()
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        foreach (var source in Directory.GetFiles(samples, "*.json", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_root, Path.GetRelativePath(samples, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }

        var path = Path.Combine(_root, "partners", "MUSTER", "profile.json");
        var text = File.ReadAllText(path);
        var changed = Regex.Replace(text, "\"deliveryNumber\": \"[^\"]*\",", "");
        changed.ShouldNotBe(text);
        File.WriteAllText(path, changed);

        var configuration = await ConfigurationLoader.LoadAsync(_root, TestContext.Current.CancellationToken);

        configuration.Profiles.Single(p => p.Id == "MUSTER").Rules.ShouldHaveSingleItem().DeliveryNumber.ShouldBeNull();
    }

    [Theory]
    [InlineData("partners/MUSTER/profile.json", "\"90500\"", "\"\"", "rule without delivery number")]
    [InlineData("global.json", "\"requiredFields\"", "\"itemNumberPattern\": \"[\",\n  \"requiredFields\"", "itemNumberPattern")]
    [InlineData("partners/MUSTER/profile.json", "\"Name\": \"Muster Zentrallager\"", "\"Country\": \"Nirgendwo\"", "unknown country")]
    [InlineData("global.json", "[\"Country\"]", "[\"country\"]", "unknown field in requiredFields")]
    [InlineData("partners/MUSTER/profile.json", "\"PostCode\": \"PLZ:\"", "\"Postcode\": \"PLZ:\"", "differs only in case")]
    [InlineData("partners/MUSTER/profile.json", "\"Street\": \"Lagerstraße 1\"", "\"Strasse\": \"Lagerstraße 1\"", "does not read")]
    [InlineData("partners/MUSTER/profile.json", "\"Name\": \"Muster Zentrallager\"", "\"Name\": null", "empty entry")]
    [InlineData("partners/MUSTER/profile.json", "\"rules\": [", "\"rules\": [null,", "empty entry")]
    [InlineData("partners/MUSTER/profile.json", "\"Name\": \"Empfänger:\"", "\"FirstName\": \"Vorname:\"", "read together")]
    [InlineData("partners/MUSTER/profile.json", "\"Name\": \"Empfänger:\",", "\"Name\": \"Empfänger:\", \"FirstName\": \"Vorname:\", \"LastName\": \"Nachname:\",", "not both")]
    [InlineData("partners/MUSTER/profile.json", "\"Street\": \"Straße:\"", "\"HouseNumber\": \"Hausnummer:\"", "HouseNumber needs Street")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"ignoredAttachments\": [\"*.pdf\"]", "applies only")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"mailTextBlock\": { \"item\": \"Artikel:\", \"quantity\": \"Menge:\" }", "not both")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"addressBlock\": { \"after\": \"\" }", "addressBlock needs")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"itemNumberLabel\": \" \"", "empty item number label")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"pdfLine\": \"{quantity} x {item}\"", "pdfLine needs")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"addressBlock\": { \"after\": \"x\", \"contactsUntil\": \" \" }", "contactsUntil is empty")]
    [InlineData("partners/MUSTER/profile.json", "\"rules\": [", "\"mailTextAddressBlock\": { \"after\": \"x\", \"contactsUntil\": \"y\" }, \"rules\": [", "contactsUntil applies to a PDF")]
    [InlineData("partners/MUSTER/profile.json", "\"rules\": [", "\"mailTextAddressBlock\": { \"after\": \" \" }, \"rules\": [", "mailTextAddressBlock needs")]
    [InlineData("partners/MUSTER/profile.json", "\"fields\": {}", "\"fields\": {}, \"itemNumberMatch\": \"x\\\\d+\"", "with a group")]
    [InlineData("partners/MUSTER/profile.json", "\"rules\": [", "\"deliveryNumber\": \"90500\", \"rules\": [", "without a delivery address")]
    [InlineData("partners/MUSTER/profile.json", "\"quantityColumn\": \"Menge\"", "\"quantityColumn\": \"artikelnummer\"", "two different columns")]
    [InlineData("partners/MUSTER/profile.json", "\"rules\": [", "\"defaultWarehouse\": true, \"rules\": [", "without a delivery address")]
    [InlineData("partners/MUSTER/profile.json", "\"kind\": \"Warehouse\"", "\"kind\": \"Warehouse\", \"customerNumber\": \" \"", "empty customer number")]
    public async Task AFaultyConfigurationIsRejected(string file, string old, string changed, string message)
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        foreach (var source in Directory.GetFiles(samples, "*.json", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_root, Path.GetRelativePath(samples, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }

        var path = Path.Combine(_root, file);
        File.WriteAllText(path, File.ReadAllText(path).Replace(old, changed, StringComparison.Ordinal));

        string error;
        if (file == "global.json")
        {
            error = (await Should.ThrowAsync<ConfigurationException>(
                () => ConfigurationLoader.LoadAsync(_root, TestContext.Current.CancellationToken))).Message;
        }
        else
        {
            var configuration = await ConfigurationLoader.LoadAsync(_root, TestContext.Current.CancellationToken);
            var broken = configuration.BrokenProfiles!.ShouldHaveSingleItem();
            broken.Id.ShouldBe("MUSTER");
            broken.Senders.ShouldBe(["bestellung@muster.example.com"]);
            configuration.Profiles.ShouldNotBeEmpty();
            error = broken.Problem;
        }

        error.ShouldContain(message);
    }

    [Theory]
    [InlineData("\"items\": { \"byAi\": true }", null)]
    [InlineData("\"items\": { \"byAi\": true, \"mailTextLine\": \"{quantity} x {item}\" }", "byAi reads the whole mail")]
    [InlineData("\"items\": { \"byAi\": true, \"identifier\": \"Ean\" }", "byAi reads the whole mail")]
    public async Task AProfileReadByAiTakesNoOtherWayOfReading(string items, string? message)
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        var global = await File.ReadAllTextAsync(Path.Combine(samples, "global.json"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(_root, "global.json"),
            global.Replace("\"requiredFields\"", "\"itemNumberPattern\": \"[0-9]{6,7}\", \"requiredFields\"", StringComparison.Ordinal),
            TestContext.Current.CancellationToken);
        var folder = Directory.CreateDirectory(Path.Combine(_root, "partners", "FREI")).FullName;
        await File.WriteAllTextAsync(
            Path.Combine(folder, "profile.json"),
            "{ \"id\": \"FREI\", \"version\": 1, \"stage\": \"Trial\", \"senders\": [\"a@example.com\"], "
                + "\"customerNumber\": \"10001\", \"mailTextLabels\": {}, " + items + ", \"rules\": [] }",
            TestContext.Current.CancellationToken);

        var configuration = await ConfigurationLoader.LoadAsync(_root, TestContext.Current.CancellationToken);

        if (message is null)
        {
            configuration.Profiles.ShouldHaveSingleItem().Items.ByAi.ShouldBeTrue();
        }
        else
        {
            configuration.BrokenProfiles!.ShouldHaveSingleItem().Problem.ShouldContain(message);
        }
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
