using System.Text;
using System.Xml.Linq;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class SalesOrderXmlExporterTests
{
    private static readonly XNamespace Erp = "urn:example:erp";

    private static readonly ErpFormat Format = new("urn:example:erp", "erp", "NOTE", NoteLayout.Texts, "de", "text/plain");

    private static readonly Order Complete = new(
        "B-1",
        new("Erika Beispiel", "Beispielweg 1", "12345", "Beispielstadt", "DE"),
        new("10001", "90010", OrderKind.DirectShipment, null),
        [new("A-100", 4, "positionen.csv", 2), new("A-200", 1, "positionen.csv", 3)],
        [new(IssueCode.ValueMissing, "City"), new(IssueCode.SpecialTerritory, "Insel")],
        "AB");

    [Fact]
    public void ElementsFollowTheOrderOfTheImportSchema()
    {
        var root = Export(Format, Complete);

        root.Name.ShouldBe(Erp + "erp");
        root.Attribute("dateTimeMode")!.Value.ShouldBe("NORMALIZED");
        var salesOrder = root.Element(Erp + "SalesOrder")!;
        salesOrder.Elements().Select(e => e.Name.LocalName).ShouldBe(
            ["customerOrderData", "customerData", "deliveryCustomerData", "Type", "EntityExtensions", "Details", "Details"]);
        salesOrder.Descendants(Erp + "addressData").Single().Elements().Select(e => e.Name.LocalName)
            .ShouldBe(["street", "city", "postalCode", "Country"]);
        salesOrder.Elements(Erp + "Details").First().Elements().Select(e => e.Value).ShouldBe(["1", "4", "A-100"]);
    }

    [Theory]
    [InlineData(NoteLayout.Texts, "Texts")]
    [InlineData(NoteLayout.Value, "value")]
    public void NotesGoIntoTheConfiguredField(NoteLayout layout, string child)
    {
        var root = Export(Format with { NoteLayout = layout }, Complete);

        var note = root.Descendants(Erp + "NOTE").Single().Element(Erp + child)!;
        note.Value.ShouldContain("ValueMissing City\nSpecialTerritory Insel");
    }

    [Fact]
    public void UnknownValuesAreLeftOut()
    {
        var order = new Order(
            null,
            new("", "", "", "", "DE"),
            new("10001", null, null, null),
            [new("A-100", null, "mail", 1)],
            []);

        var root = Export(Format, order);

        root.Descendants().Where(e => !e.HasElements && e.Value.Length == 0).ShouldBeEmpty();
        root.Descendants().Select(e => e.Name.LocalName).ShouldBe(
            ["SalesOrder", "customerData", "CustomerPartner", "number", "deliveryCustomerData", "addressData", "Country", "isoCode", "Details", "number", "Item", "number"]);
    }

    private static XElement Export(ErpFormat format, Order order)
    {
        var exporter = new SalesOrderXmlExporter(format, issue => $"{issue.Code} {issue.Subject}");
        return XDocument.Parse(Encoding.UTF8.GetString(exporter.Export(order))).Root!;
    }
}
