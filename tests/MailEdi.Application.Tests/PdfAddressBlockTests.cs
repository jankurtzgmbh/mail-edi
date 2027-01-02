using MailEdi.Application.Documents;
using MailEdi.Application.Extraction;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using Shouldly;
using Xunit;

namespace MailEdi.Application.Tests;

/// <summary>A delivery note as PDF: the address without labels, the item number below each position.</summary>
public sealed class PdfAddressBlockTests
{
    private static readonly ItemSource Source = new(
        "*.pdf",
        "Nr",
        "Menge",
        EndOfTable: "MUSTER.EXAMPLE",
        ItemNumberLabel: "Herstellernummer:",
        AddressBlock: new("Muster Handel |"));

    [Fact]
    public void ReadsTheAddressBlockAndTheItemNumberBelowEachPosition()
    {
        var (lines, values, issues) = Read(
            ["Erika Beispiel", "Weg 1", "12345 Stadt"],
            Row(20, ("Nr", 50), ("Artikel", 200), ("Menge", 400)),
            Row(21, ("X-1", 50), ("4", 400)),
            Row(22, ("Stuhl", 200)),
            Row(23, ("Herstellernummer: 499001", 200)),
            Row(24, ("X-2", 50), ("1", 400)),
            Row(25, ("Herstellernummer:", 200), ("499002", 320)),
            Row(26, ("MUSTER.EXAMPLE", 50)));

        issues.ShouldBeEmpty();
        values[OrderFields.Name].Value.ShouldBe("Erika Beispiel");
        values[OrderFields.Street].Value.ShouldBe("Weg 1");
        values[OrderFields.PostCode].Value.ShouldBe("12345");
        values[OrderFields.City].Value.ShouldBe("Stadt");
        values.ContainsKey(OrderFields.Country).ShouldBeFalse();
        lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("499001", 4), ("499002", 1)]);
        lines.Select(l => (l.Line, l.ItemLine)).ShouldBe([(21, (int?)23), (24, 25)]);
    }

    [Fact]
    public void AFourthLineIsTheCountry()
    {
        var (_, values, issues) = Read(["Erika Beispiel", "Weg 1", "1010 Wien", "Österreich"]);

        issues.ShouldNotContain(i => i.Code == IssueCode.AddressBlockUnclear);
        values[OrderFields.PostCode].Value.ShouldBe("1010");
        values[OrderFields.Country].Value.ShouldBe("Österreich");
    }

    [Fact]
    public void AMailAddressOrTelephoneNumberBelowTheAddressEndsIt()
    {
        var (_, values, issues) = Read(["Erika Beispiel", "Weg 1", "12345 Stadt", "erika@example.com", "000000000"]);

        issues.ShouldNotContain(i => i.Code == IssueCode.AddressBlockUnclear);
        values[OrderFields.City].Value.ShouldBe("Stadt");
    }

    [Fact]
    public void ContactsAndRemarksBelowTheAddressAreReadUpToTheNamedLine()
    {
        var (values, issues) = ReadContacts(
            "erika@example.com", "0000 123456", "! Bitte vorher anrufen,", "Buero ohne Pforte !", "Rechnung an uns.", "Gruesse");

        values[OrderFields.Mail].Value.ShouldBe("erika@example.com");
        values[OrderFields.Phone].Value.ShouldBe("0000 123456");
        values[OrderFields.City].Value.ShouldBe("Stadt");
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.Remark, "! Bitte vorher anrufen, Buero ohne Pforte !"));
    }

    [Fact]
    public void ALineThatHoldsMoreThanAContactIsARemark()
    {
        var (values, issues) = ReadContacts("Tel. erika@example.com", "Rechnung an uns.");

        values.ContainsKey(OrderFields.Mail).ShouldBeFalse();
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.Remark, "Tel. erika@example.com"));
    }

    [Fact]
    public void TwoDifferentTelephoneNumbersAreNotChosenFrom()
    {
        var (values, issues) = ReadContacts("0000 123456", "0000 654321", "Rechnung an uns.");

        values.ContainsKey(OrderFields.Phone).ShouldBeFalse();
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.ValueAmbiguous, OrderFields.Phone));
    }

    [Fact]
    public void WithoutTheNamedLineNothingBelowTheAddressIsTakenAndTheOrderSaysSo()
    {
        var (values, issues) = ReadContacts("erika@example.com", "Gruesse");

        values.ContainsKey(OrderFields.Mail).ShouldBeFalse();
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.RemarkUnclear, "Rechnung an"));
    }

    private static (Dictionary<string, ReadValue> Values, List<Issue> Issues) ReadContacts(params string[] below)
    {
        string[] address = ["Erika Beispiel", "Weg 1", "12345 Stadt"];
        var pdf = new List<PdfLine> { Line(1, 100, new PdfSegment(50, 300, "Anschrift:")) };
        pdf.AddRange(address.Select((text, i) => Line(i + 2, 130 + (i * 20), new PdfSegment(50, 180, text))));

        // Blank lines between the blocks do not end them.
        pdf.AddRange(below.Select((text, i) => Line(i + 5, 260 + (i * 40), new PdfSegment(50, 380, text))));
        var source = new ItemSource("*.pdf", PdfLine: "{quantity} x {item}", AddressBlock: new("Anschrift:", ContactsUntil: "Rechnung an"));
        var values = new Dictionary<string, ReadValue>();
        var issues = new List<Issue>();
        PdfContentReader.Read("order.pdf", pdf, source, values, issues, @"\d{6}");
        return (values, issues);
    }

    [Fact]
    public void SeveralLinesAboveTheStreetAreTheName()
    {
        var (_, values, _) = Read(["Beispiel Hochschule", "z.Hd. Erika Beispiel", "Weg 1", "12345 Stadt"]);

        values[OrderFields.Name].Value.ShouldBe("Beispiel Hochschule\nz.Hd. Erika Beispiel");
        values[OrderFields.Street].Value.ShouldBe("Weg 1");
    }

    [Fact]
    public void PositionsStandAsLinesOfAPdfWithoutTable()
    {
        var source = new ItemSource("*.pdf", PdfLine: "{quantity} x * {item}");
        var issues = new List<Issue>();

        var lines = PdfContentReader.Read(
            "order.pdf",
            [
                Row(1, ("Hallo,", 50)),
                Row(2, ("3 x Muster Ständer, weiß– 499001", 50)),
                Row(3, ("1 x Muster Regal 41cm - 499002", 50)),
                Row(4, ("Bitte 499003 auch", 50)),
            ],
            source,
            [],
            issues,
            @"\d{6}");

        lines.Select(l => (l.ItemNumber, l.Quantity, l.Line)).ShouldBe([("499001", 3, 2), ("499002", 1, 3)]);
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.RowUnclear, "Bitte 499003 auch"));
    }

    [Fact]
    public void SeveralLinesAboveTheStreetAreTheNameAsTheyStand()
    {
        var (_, values, issues) = Read(["Erika Beispiel", "Beispiel Elektro", "Weg 1", "12345 Stadt"]);

        issues.ShouldNotContain(i => i.Code == IssueCode.AddressBlockUnclear);
        values[OrderFields.Name].Value.ShouldBe("Erika Beispiel\nBeispiel Elektro");
        values[OrderFields.Street].Value.ShouldBe("Weg 1");
        values.ContainsKey(OrderFields.Country).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Erika Beispiel", "12345 Stadt")]
    [InlineData("Firma", "Erika Beispiel", "Weg 1", "Hinterhaus", "12345 Stadt")]
    [InlineData("Erika Beispiel", "Weg 1", "1010 Wien")]
    [InlineData("Erika Beispiel", "Weg 1", "Stadt")]
    public void AnAddressThatCannotBeToldForSureIsNotTaken(params string[] address)
    {
        var (_, values, issues) = Read(address);

        values.ShouldBeEmpty();
        issues.ShouldContain(new Issue(IssueCode.AddressBlockUnclear, "Muster Handel |"));
    }

    [Fact]
    public void APositionWithoutItsItemNumberIsNoted()
    {
        var (lines, _, _) = Read(
            ["Erika Beispiel", "Weg 1", "12345 Stadt"],
            Row(20, ("Nr", 50), ("Artikel", 200), ("Menge", 400)),
            Row(21, ("X-1", 50), ("4", 400)));

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBeEmpty();
    }

    [Fact]
    public void TwoDifferentItemNumbersOfOnePositionAreNotChosenFrom()
    {
        var (lines, _, issues) = Read(
            ["Erika Beispiel", "Weg 1", "12345 Stadt"],
            Row(20, ("Nr", 50), ("Artikel", 200), ("Menge", 400)),
            Row(21, ("X-1", 50), ("4", 400)),
            Row(22, ("Herstellernummer: 499001", 200)),
            Row(23, ("Herstellernummer: 499002", 200)));

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBeEmpty();
        issues.ShouldContain(new Issue(IssueCode.RowUnclear, "499001, 499002"));
    }

    [Theory]
    [InlineData("SHOP-A.EXAMPLE", "A")]
    [InlineData("shop-b.example", "B")]
    public void TheShopBelowThePositionsIsNotedAndEndsTheTable(string footer, string code)
    {
        var (lines, issues) = ReadWithShops(Row(23, (footer, 50)), Row(24, ("Bank", 50), ("Telefon 1", 400)));

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("499001");
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.Shop, code));
    }

    [Theory]
    [InlineData("SHOP-C.EXAMPLE", "SHOP-C.EXAMPLE", "A, B")]
    [InlineData("SHOP-A.EXAMPLE", "SHOP-B.EXAMPLE", "A, B")]
    public void AnUnknownOrSecondShopIsNotGuessed(string first, string second, string subject)
    {
        var (_, issues) = ReadWithShops(Row(23, (first, 50)), Row(24, (second, 50)));

        issues.ShouldContain(new Issue(IssueCode.ShopUnclear, subject));
    }

    [Fact]
    public void ADescriptionBelowTheItemNumberIsNoPosition()
    {
        var source = new ItemSource("*.pdf", "Artikel", "Menge", PositionColumn: "Pos");
        var issues = new List<Issue>();

        var lines = PdfContentReader.Read(
            "order.pdf",
            [
                Row(20, ("Pos", 50), ("Artikel", 100), ("Menge", 400)),
                Row(21, ("Bezeichnung", 100)),
                Row(22, ("10", 50), ("499001", 100), ("4", 400)),
                Row(23, ("Muster Stuhl aus Holz", 100)),
                Row(24, ("schwarz", 100)),
                Row(25, ("20", 50), ("499002", 100)),
            ],
            source,
            [],
            issues);

        lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("499001", 4), ("499002", null)]);
        issues.ShouldHaveSingleItem().Code.ShouldBe(IssueCode.QuantityInvalid);
    }

    [Fact]
    public void TheFooterBelowAnUnknownShopIsNotReadAsPositions()
    {
        var (lines, issues) = ReadWithShops(
            Row(23, ("SHOP-C.EXAMPLE", 50)),
            Row(24, ("Bank", 50), ("Telefon 1", 400)),
            Row(25, ("Gasse 2", 50), ("Internet", 400)));

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("499001");
        issues.ShouldContain(new Issue(IssueCode.ShopUnclear, "A, B"));
    }

    // A shop line in the footer of every page ends the table on the first one already.
    [Fact]
    public void APositionOnAPageAfterTheShopLineIsNoticed()
    {
        var (lines, issues) = ReadWithShops(
            Row(23, ("SHOP-A.EXAMPLE", 50)),
            Row(24, ("ROT", 50), ("3", 400)),
            Row(25, ("Herstellernummer: 499002", 200)),
            Row(26, ("SHOP-A.EXAMPLE", 50)));

        lines.ShouldHaveSingleItem();
        issues.ShouldContain(new Issue(IssueCode.RowAfterTableEnd, "499002"));
    }

    private static (IReadOnlyList<OrderLine> Lines, List<Issue> Issues) ReadWithShops(params PdfLine[] footer)
    {
        var source = Source with
        {
            AddressBlock = null,
            EndOfTable = null,
            Shops = new Dictionary<string, Shop> { ["SHOP-A.EXAMPLE"] = new("A", "-A"), ["SHOP-B.EXAMPLE"] = new("B") },
        };
        var issues = new List<Issue>();
        PdfLine[] table =
        [
            Row(20, ("Nr", 50), ("Artikel", 200), ("Menge", 400)),
            Row(21, ("X-1", 50), ("4", 400)),
            Row(22, ("Herstellernummer: 499001", 200)),
        ];
        var lines = PdfContentReader.Read("note.pdf", [.. table, .. footer], source, [], issues);
        return (lines, issues);
    }

    [Theory]
    // The next run of text is a label itself: the field is empty.
    [InlineData("Datum:", null)]
    [InlineData("Lieferdatum 01.02.2027", null)]
    [InlineData("B-4711", "B-4711")]
    public void AnEmptyFieldDoesNotTakeTheNextLabel(string next, string? expected)
    {
        var source = new ItemSource("*.pdf", "Artikel", "Menge", Labels: new Dictionary<string, string>
        {
            [OrderFields.OrderNumber] = "Bestellnummer:",
            [OrderFields.OrderDate] = "Lieferdatum",
        });
        var values = new Dictionary<string, ReadValue>();

        PdfContentReader.Read("order.pdf", [Row(1, ("Bestellnummer:", 50), (next, 200))], source, values, []);

        values.GetValueOrDefault(OrderFields.OrderNumber)?.Value.ShouldBe(expected);
    }

    private static (IReadOnlyList<OrderLine> Lines, Dictionary<string, ReadValue> Values, List<Issue> Issues) Read(
        string[] address,
        params PdfLine[] table)
    {
        // The dates beside the address, further right than the sender line reaches, do not belong to it.
        var pdf = new List<PdfLine> { Line(1, 100, new PdfSegment(50, 300, "Muster Handel | Gasse 2 | 54321 Ort")) };
        pdf.AddRange(address.Select((text, i) => Line(i + 2, 130 + (i * 20), new PdfSegment(50, 180, text), new PdfSegment(450, 500, "rechts"))));
        pdf.Add(Line(15, 400, new PdfSegment(50, 180, "Lieferschein 1")));
        pdf.AddRange(table);
        var values = new Dictionary<string, ReadValue>();
        var issues = new List<Issue>();
        var lines = PdfContentReader.Read("note.pdf", pdf, Source, values, issues);
        return (lines, values, issues);
    }

    private static PdfLine Row(int number, params (string Text, double Left)[] cells) =>
        Line(number, number * 25, cells.Select(c => new PdfSegment(c.Left, c.Left + 40, c.Text)).ToArray());

    private static PdfLine Line(int number, double top, params PdfSegment[] segments) =>
        new(number, 1, segments) { Place = new(top, top + 10, 600, 800) };
}
