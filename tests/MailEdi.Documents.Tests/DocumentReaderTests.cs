using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using Shouldly;
using Xunit;

namespace MailEdi.Documents.Tests;

/// <summary>Real PDF and Excel files through the reader and the profile.</summary>
public sealed class DocumentReaderTests
{
    private static readonly ItemSource Source = new(
        "*",
        "Artikel",
        "Menge",
        new Dictionary<string, string>(),
        Labels: new Dictionary<string, string> { [OrderFields.OrderNumber] = "Bestellnummer:" },
        EndOfTable: "Summe");

    private static readonly (double, double, string)[] Header =
        [(50, 700, "Artikel"), (150, 700, "Bezeichnung"), (450, 700, "Menge")];

    [Fact]
    public void ReadsLabelAndTableFromAPdf()
    {
        var pdf = TestFiles.Pdf(
        [
            (50, 760, "Bestellnummer:"), (300, 760, "B-7"),
            .. Header,
            (50, 680, "A-1"), (150, 680, "Stuhl mit Armlehne"), (465, 680, "12"),
            (150, 668, "Farbe schwarz"),
            (50, 650, "A-2"), (150, 650, "Tisch"), (470, 650, "1"),
            (50, 620, "Summe"), (465, 620, "13"),
        ]);

        var (lines, values, issues) = Read("order.pdf", pdf);

        issues.ShouldBeEmpty();
        values[OrderFields.OrderNumber].Value.ShouldBe("B-7");
        lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("A-1", 12), ("A-2", 1)]);
    }

    [Fact]
    public void TableGoesOnOverPagesThatRepeatTheHeader()
    {
        var pdf = TestFiles.Pdf(
            [.. Header, (50, 680, "A-1"), (470, 680, "1")],
            [(50, 780, "Seite 2"), .. Header, (50, 680, "A-2"), (470, 680, "2")]);

        var (lines, _, issues) = Read("order.pdf", pdf);

        issues.ShouldBeEmpty();
        lines.Select(l => l.ItemNumber).ShouldBe(["A-1", "A-2"]);
    }

    [Fact]
    public void FooterWordsAreNotAnOrderLineAndAreNamed()
    {
        var pdf = TestFiles.Pdf([.. Header, (50, 680, "A-1"), (470, 680, "1"), (50, 40, "Seite 1 von 1")]);

        var (lines, _, issues) = Read("order.pdf", pdf);

        lines.ShouldHaveSingleItem();
        issues.ShouldHaveSingleItem().Code.ShouldBe(IssueCode.RowSkipped);
    }

    [Fact]
    public void ItemWithoutQuantityStaysAsALineWithANote()
    {
        var pdf = TestFiles.Pdf([.. Header, (50, 680, "A-1"), (150, 680, "Stuhl")]);

        var (lines, _, issues) = Read("order.pdf", pdf);

        lines.ShouldHaveSingleItem().Quantity.ShouldBeNull();
        issues.ShouldHaveSingleItem().Code.ShouldBe(IssueCode.QuantityInvalid);
    }

    [Fact]
    public void NamesThePagesThatAreOnlyAPicture() =>
        new DocumentReader().ScanPages(TestFiles.PdfWithScanPage()).ShouldBe([2]);

    [Fact]
    public void ReadsATableBelowATitleFromExcel()
    {
        var xlsx = TestFiles.Xlsx(
            ("Hinweise", [["Bitte liefern"]]),
            ("Bestellung",
            [
                ["Unsere Bestellung"],
                ["Artikel", "Menge"],
                [new TestFiles.Padded(7123), 4],
                ["A-2", 1.5],
                ["Summe", 5.5],
            ]));

        var (lines, _, issues) = Read("order.xlsx", xlsx);

        lines.Select(l => (l.ItemNumber, l.Quantity, l.Line)).ShouldBe([("007123", 4, 3), ("A-2", null, 4)]);
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.QuantityInvalid, "1.5"));
        lines[0].Source.ShouldBe("order.xlsx / Bestellung");
    }

    [Fact]
    public void LeadingZerosOfAFormatWithSectionsAreKept()
    {
        var xlsx = TestFiles.Xlsx(("Bestellung", [["Artikel", "Menge"], [new TestFiles.Padded(7123, Sections: true), 1]]));

        var (lines, _, _) = Read("order.xlsx", xlsx);

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("007123");
    }

    [Fact]
    public void AHiddenRowWithAQuantityIsNoted()
    {
        var xlsx = TestFiles.Xlsx(("Bestellung", [["Artikel", "Menge"], ["A-1", 1], [new TestFiles.Hide(), "A-2", 2]]));

        var (_, _, issues) = Read("order.xlsx", xlsx);

        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.HiddenRow, "order.xlsx 3"));
    }

    [Fact]
    public void TwoSheetsWithATableAreAmbiguous()
    {
        object?[][] table = [["Artikel", "Menge"], ["A-1", 1]];

        var (lines, _, issues) = Read("order.xlsx", TestFiles.Xlsx(("Eins", table), ("Zwei", table)));

        lines.ShouldBeEmpty();
        issues.ShouldHaveSingleItem().Code.ShouldBe(IssueCode.AttachmentAmbiguous);
    }

    [Theory]
    [InlineData("order.pdf")]
    [InlineData("order.xlsx")]
    public void DamagedFileIsNamedAndGivesNoLines(string name)
    {
        var (lines, _, issues) = Read(name, "not a document"u8.ToArray());

        lines.ShouldBeEmpty();
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.AttachmentUnreadable, name));
    }

    private static (IReadOnlyList<OrderLine> Lines, Dictionary<string, ReadValue> Values, List<Issue> Issues) Read(
        string name,
        byte[] content)
    {
        var values = new Dictionary<string, ReadValue>();
        var issues = new List<Issue>();
        var lines = AttachmentReader.Read([new Attachment(name, content)], Source, new DocumentReader(), values, issues);
        return (lines, values, issues);
    }
}
