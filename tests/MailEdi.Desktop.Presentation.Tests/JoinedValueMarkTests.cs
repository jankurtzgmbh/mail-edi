using System.Text;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

/// <summary>Values and quantities that stand in other lines than where the screen looked for them.</summary>
public sealed class JoinedValueMarkTests
{
    private const string Text =
        "Vorname: Erika\nNachname: Beispiel\nStraße: Beispielweg\nHausnummer: 5\nMenge: 2\nArtikelnummer: 100200\n";

    [Fact]
    public async Task EveryPartOfAJoinedValueAndTheQuantityAreMarkedInTheirOwnLine()
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        var configuration = await ConfigurationLoader.LoadAsync(samples, TestContext.Current.CancellationToken);
        var profile = configuration.Profiles.Single(p => p.Id == "MUSTER") with
        {
            MailTextLabels = new Dictionary<string, string>
            {
                ["FirstName"] = "Vorname:",
                ["LastName"] = "Nachname:",
                ["Street"] = "Straße:",
                ["HouseNumber"] = "Hausnummer:",
            },
            Items = new ItemSource("", "", "", MailTextBlock: new("Artikelnummer:", "Menge:")),
        };
        var mail = new InboundMail(
            "<test@neu.example.com>", "a@neu.example.com", "Bestellung", false, Text, [], Encoding.UTF8.GetBytes(Text));
        var check = new OrderCheck(
            configuration, new DocumentReader(), new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue));

        var view = check.Check(mail, profile);

        Marks(view.Fields.Single(f => f.Field == "Name")).ShouldBe([(1, "Erika"), (2, "Beispiel")]);
        Marks(view.Fields.Single(f => f.Field == "Street")).ShouldBe([(3, "Beispielweg"), (4, "5")]);
        var item = view.Items.ShouldHaveSingleItem();
        item.Place.ShouldNotBeNull().Line.ShouldBe(6);
        item.QuantityPlace.ShouldNotBeNull().Line.ShouldBe(5);
    }

    private static IEnumerable<(int, string)> Marks(FieldRow row) =>
        row.FurtherPlaces.Prepend(row.Place.ShouldNotBeNull()).Select(p => (p!.Line, p.Value));
}
