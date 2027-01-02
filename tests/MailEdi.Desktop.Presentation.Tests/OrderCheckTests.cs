using System.Text;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

public sealed class OrderCheckTests
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    [Fact]
    public async Task ADirectOrderShowsItsValuesWithTheirPlaces()
    {
        var view = await CheckAsync("direct-order");

        view.ProfileId.ShouldBe("MUSTER");
        view.ImportFile.ShouldNotBeNull().ShouldContain("Erika Beispiel");
        var name = view.Fields.Single(f => f.Field == "Name");
        name.State.ShouldBe(FieldState.Ok);
        var place = name.Place.ShouldNotBeNull();
        view.Sources[place.Source].Lines.Single(l => l.Number == place.Line).Text.ShouldContain("Erika Beispiel");
        var delivery = view.Fields.Single(f => f.Field == "DeliveryNumber");
        delivery.Value.ShouldBe("90010");
        delivery.Origin.ShouldBe("zentrale Regel");
        view.Fields.Single(f => f.Field == "Country").Value.ShouldBe("Deutschland → DE");
    }

    [Fact]
    public async Task OrderLinesPointIntoTheAttachment()
    {
        var view = await CheckAsync("direct-order");

        var line = view.Items[0];
        line.ItemNumber.ShouldBe("A-100");
        var place = line.Place.ShouldNotBeNull();
        view.Sources[place.Source].Title.ShouldBe("positionen.csv");
        view.Sources[place.Source].Lines.Single(l => l.Number == place.Line).Text.ShouldContain("A-100");
    }

    [Fact]
    public async Task AMailWithoutTextOpensOnTheAttachment()
    {
        var view = await CheckAsync("direct-order");
        var empty = view.Sources[0] with { Lines = [] };

        view.FirstWithText().ShouldBe(0);
        (view with { Sources = [empty, view.Sources[1]] }).FirstWithText().ShouldBe(1);
        (view with { Sources = [empty] }).FirstWithText().ShouldBe(0);
    }

    [Fact]
    public async Task EachOrderOfAMailWithSeveralCanBeShownWithItsOwnFile()
    {
        var (check, configuration) = await CreateAsync();
        var muster = configuration.Profiles.Single(p => p.Id == "MUSTER");
        var profile = muster with
        {
            Items = muster.Items with { OneOrderPerFile = true, Fields = new Dictionary<string, string> { ["OrderNumber"] = "Nummer" } },
            MailTextLabels = new Dictionary<string, string>(),
        };
        var mail = Mail("") with
        {
            Attachments =
            [
                new("positionen1.csv", Encoding.UTF8.GetBytes("Artikelnummer;Menge;Nummer\nA-100;1;B-1\n")),
                new("positionen2.csv", Encoding.UTF8.GetBytes("Artikelnummer;Menge;Nummer\nA-200;2;B-2\n")),
            ],
        };

        var second = check.Check(mail, profile, order: 1);

        second.Orders.ShouldBe(["positionen1.csv", "positionen2.csv"]);
        second.Order.ShouldBe(1);
        second.Items.ShouldHaveSingleItem().ItemNumber.ShouldBe("A-200");
        second.Sources.Select(s => s.Title).ShouldNotContain("positionen1.csv");
    }

    [Fact]
    public async Task AReplyHasNoFieldsAndNoImportFile()
    {
        var view = await CheckAsync("query");

        view.Status.ShouldBe("Rückfrage");
        view.Fields.ShouldBeEmpty();
        view.ImportFile.ShouldBeNull();
    }

    [Fact]
    public async Task AnUnknownSenderCanBeTriedWithAChosenProfile()
    {
        var (check, configuration) = await CreateAsync();
        var mail = Mail("Bestellnummer: B-9\nEmpfänger: Erika Beispiel\nStraße: Beispielweg 5\nPLZ: 12345\nOrt: Beispielstadt\nLand: Deutschland\n");

        check.Check(mail).ProfileId.ShouldBeNull();
        var tried = check.Check(mail, configuration.Profiles.Single(p => p.Id == "MUSTER"));

        tried.ProfileId.ShouldBe("MUSTER");
        tried.Status.ShouldBe("⛔ angehalten");
        tried.ImportFile.ShouldBeNull();
        tried.Fields.Single(f => f.Field == "OrderNumber").Value.ShouldBe("B-9");
    }

    [Fact]
    public async Task AMissingValueIsMarkedAndADefaultIsSaid()
    {
        var (check, configuration) = await CreateAsync();
        var mail = Mail("Bestellnummer: B-9\n");

        var view = check.Check(mail, configuration.Profiles.Single(p => p.Id == "MUSTER"));

        view.Fields.Single(f => f.Field == "Name").State.ShouldBe(FieldState.Missing);
        view.Fields.Single(f => f.Field == "Country").State.ShouldBe(FieldState.Assumed);
        view.Fields.Single(f => f.Field == "Phone").State.ShouldBe(FieldState.Empty);
    }

    private static InboundMail Mail(string text) => new(
        "<test@unknown.example.com>",
        "someone@unknown.example.com",
        "Bestellung",
        false,
        text,
        [],
        Encoding.UTF8.GetBytes(text));

    private static async Task<(OrderCheck Check, Configuration Configuration)> CreateAsync()
    {
        var configuration = await ConfigurationLoader.LoadAsync(Path.Combine(Samples, "config"), TestContext.Current.CancellationToken);
        var exporter = new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue);
        return (new OrderCheck(configuration, new DocumentReader(), exporter), configuration);
    }

    private static async Task<OrderCheckView> CheckAsync(string name)
    {
        var (check, _) = await CreateAsync();
        var bytes = await File.ReadAllBytesAsync(
            Path.Combine(Samples, "mails", name + ".eml"), TestContext.Current.CancellationToken);
        return check.Check(new MimeMailParser().Parse(bytes));
    }
}
