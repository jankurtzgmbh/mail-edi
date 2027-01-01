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
    [InlineData("-S", "B-1-S")]
    [InlineData(null, "B-1")]
    public void TheShopSuffixFollowsTheOrderNumber(string? suffix, string expected) =>
        Export(Format, Complete with { OrderNumberSuffix = suffix })
            .Descendants(Erp + "purchaseOrder").Single().Value.ShouldBe(expected);

    [Theory]
    [InlineData(NoteLayout.Texts, "Texts")]
    [InlineData(NoteLayout.Value, "value")]
    public void NotesGoIntoTheConfiguredField(NoteLayout layout, string child)
    {
        var root = Export(Format with { NoteLayout = layout }, Complete);

        var note = root.Descendants(Erp + "NOTE").Single().Element(Erp + child)!;
        note.Value.ShouldContain("ValueMissing City\nSpecialTerritory Insel");
    }

    [Theory]
    [InlineData(HtmlNotation.Elements)]
    [InlineData(HtmlNotation.Escaped)]
    public void HtmlNotesHaveOneParagraphEachAndKeepQuotedValuesAsText(HtmlNotation notation)
    {
        var format = Format with { NoteContentType = "text/html", HtmlNotation = notation };
        var order = Complete with
        {
            Notes =
            [
                new(IssueCode.ValueMissing, "City"),
                new(IssueCode.DefaultAssumed, "Country = DE"),
                new(IssueCode.CountryUnknown, "<b>&"),
            ],
        };

        var text = Export(format, order).Descendants(Erp + "text").Single();

        text.HasElements.ShouldBe(notation == HtmlNotation.Elements);
        var html = notation == HtmlNotation.Elements ? text.Element(Erp + "html")! : XElement.Parse(text.Value);
        html.Elements().Select(e => e.Value).ShouldBe(["ValueMissing City", "DefaultAssumed Country = DE", "CountryUnknown <b>&"]);
        html.Elements().Select(e => e.Elements().SingleOrDefault()?.Name.LocalName).ShouldBe(["font", "strong", null]);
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

    [Fact]
    public void PartnerIdentifiersGoIntoTheirElements()
    {
        var order = Complete with
        {
            Assignment = new("", "90010", OrderKind.DirectShipment, null),
            CustomerGln = "4000000000006",
            InvoicingPartyNumber = "10002",
            ItemIdentifier = ItemIdentifier.Ean,
        };

        var salesOrder = Export(Format, order).Element(Erp + "SalesOrder")!;

        var customer = salesOrder.Element(Erp + "customerData")!.Element(Erp + "CustomerPartner")!;
        customer.Elements().Select(e => e.Name.LocalName).ShouldBe(["organizationalUnit"]);
        customer.Value.ShouldBe("4000000000006");
        salesOrder.Elements().Select(e => e.Name.LocalName).Take(5).ShouldBe(
            ["customerOrderData", "customerData", "deliveryCustomerData", "invoicingPartyData", "Type"]);
        salesOrder.Element(Erp + "invoicingPartyData")!.Value.ShouldBe("10002");
        var line = salesOrder.Elements(Erp + "Details").First();
        line.Elements().Select(e => e.Name.LocalName).ShouldBe(["number", "totalQuantity", "ean"]);
        line.Element(Erp + "ean")!.Value.ShouldBe("A-100");
    }

    [Fact]
    public void WarehouseIsSentByItsNumberOnly()
    {
        var order = Complete with { Assignment = new("10001", "90500", OrderKind.Warehouse, "Lager") };

        var recipient = Export(Format, order).Descendants(Erp + "deliveryCustomerData").Single();

        recipient.Elements().Select(e => e.Name.LocalName).ShouldBe(["number"]);
        recipient.Value.ShouldBe("90500");
    }

    [Fact]
    public void DefaultWarehouseIsSentWithoutDeliveryData()
    {
        var order = Complete with { Assignment = new("10001", null, OrderKind.Warehouse, "Lager") };

        Export(Format, order).Descendants(Erp + "deliveryCustomerData").ShouldBeEmpty();
    }

    [Fact]
    public void OrderDateIsSentIfKnown()
    {
        var root = Export(Format, Complete with { OrderDate = new DateOnly(2026, 1, 31) });

        root.Descendants(Erp + "date").Single().Element(Erp + "timestamp")!.Value.ShouldBe("2026-01-31T00:00:00.000Z");
    }

    [Fact]
    public void DeliveryContactGoesIntoTheConfiguredElementBeforeTheLines()
    {
        var format = Format with { Contact = new("CONTACT", "phone", "mail", "mobile") };
        var order = Complete with { Contact = new("", "erika@example.com", "0000 2") };

        var salesOrder = Export(format, order).Element(Erp + "SalesOrder")!;

        var names = salesOrder.Elements().Select(e => e.Name.LocalName).ToList();
        names.IndexOf("CONTACT").ShouldBe(names.IndexOf("Details") - 1);
        salesOrder.Element(Erp + "CONTACT")!.Elements().Select(e => e.Name.LocalName).ShouldBe(["mail", "mobile"]);
    }

    [Fact]
    public void WithoutContactSettingNoContactIsWritten()
    {
        var root = Export(Format, Complete with { Contact = new("1", "2", "3") });

        root.Descendants(Erp + "CONTACT").ShouldBeEmpty();
    }

    [Fact]
    public void ImportedStructureCarriesUnitShippingCareOfAndBothInvoicingIdentifiers()
    {
        var format = Format with { QuantityUnit = "PCS", RepeatNameAsCareOf = true, ShippingElement = "SHIPPING" };
        var order = Complete with
        {
            InvoicingPartyNumber = "10002",
            InvoicingPartyGln = "4000000000006",
            ShippingMethod = "Parcel",
        };

        var salesOrder = Export(format, order).Element(Erp + "SalesOrder")!;

        salesOrder.Element(Erp + "deliveryCustomerData")!.Elements().Select(e => e.Name.LocalName)
            .ShouldBe(["number", "name", "careOfName", "addressData"]);
        salesOrder.Element(Erp + "invoicingPartyData")!.Descendants().Where(e => !e.HasElements).Select(e => e.Value)
            .ShouldBe(["10002", "4000000000006"]);
        salesOrder.Element(Erp + "EntityExtensions")!.Elements().Select(e => e.Name.LocalName).ShouldBe(["SHIPPING", "NOTE"]);
        salesOrder.Descendants(Erp + "Uom").First().Value.ShouldBe("PCS");
    }

    [Fact]
    public void SchemaPlacesCanBeChosen()
    {
        var format = Format with
        {
            DeliveryNumberPlace = DeliveryNumberPlace.CustomerPartner,
            OrderDateElement = OrderDateElement.Value,
        };

        var root = Export(format, Complete with { OrderDate = new DateOnly(2026, 1, 31) });

        root.Descendants(Erp + "deliveryCustomerData").Single().Element(Erp + "CustomerPartner")!.Value.ShouldBe("90010");
        root.Descendants(Erp + "date").Single().Element(Erp + "value")!.Value.ShouldBe("2026-01-31");
    }

    private static XElement Export(ErpFormat format, Order order)
    {
        var exporter = new SalesOrderXmlExporter(format, issue => $"{issue.Code} {issue.Subject}");
        return XDocument.Parse(Encoding.UTF8.GetString(exporter.Export(order))).Root!;
    }
}
