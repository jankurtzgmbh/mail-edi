using System.Text;
using MailEdi.Application.Mails;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using Shouldly;
using Xunit;

namespace MailEdi.Application.Tests;

public sealed class OrderAssemblerTests
{
    private const string Csv = "Nummer;Empfaenger;Strasse;PLZ;Ort;Artikel;Menge\nB-1;\"Beispiel; Erika\";Weg 1;12345;Stadt;A-1;2\n";

    private static readonly CsvSource Source = new(
        "order*.csv",
        ';',
        "Artikel",
        "Menge",
        new Dictionary<string, string>
        {
            [OrderFields.OrderNumber] = "Nummer",
            [OrderFields.Name] = "Empfaenger",
            [OrderFields.Street] = "Strasse",
            [OrderFields.PostCode] = "PLZ",
            [OrderFields.City] = "Ort",
        });

    private static readonly PartnerProfile Profile = new(
        "P", 1, ProfileStage.Active, ["a@example.com"], "10001", new Dictionary<string, string>(), Source, "DE", []);

    private static readonly Configuration Configuration = new(
        new("DE", new[] { "DE" }, "90010", "90020", "90030", []),
        new Dictionary<string, string> { ["Deutschland"] = "DE" },
        [Profile]);

    [Fact]
    public void ReadsOrderFromTheRelevantCsvFile()
    {
        var (order, _) = Assemble(("order-1.csv", Csv), ("stock.csv", "a;b\n1;2\n"));

        order.ShouldNotBeNull();
        order.ShipTo.Name.ShouldBe("Beispiel; Erika");
        order.ShipTo.CountryCode.ShouldBe("DE");
        order.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(2);
    }

    [Fact]
    public void MissingFileGivesNoOrder() =>
        Codes(Assemble(("stock.csv", Csv))).ShouldContain(IssueCode.AttachmentMissing);

    [Fact]
    public void TwoMatchingFilesGiveNoOrder() =>
        Codes(Assemble(("order-1.csv", Csv), ("order-2.csv", Csv))).ShouldContain(IssueCode.AttachmentAmbiguous);

    [Theory]
    [InlineData("0")]
    [InlineData("1,5")]
    [InlineData("")]
    public void InvalidQuantityGivesNoOrder(string quantity)
    {
        var csv = Csv.Replace(";A-1;2", ";A-1;" + quantity, StringComparison.Ordinal);

        var result = Assemble(("order.csv", csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.QuantityInvalid);
    }

    [Fact]
    public void RowsThatDisagreeGiveNoOrder()
    {
        var csv = Csv + "B-2;\"Beispiel; Erika\";Weg 1;12345;Stadt;A-2;1\n";

        Codes(Assemble(("order.csv", csv))).ShouldContain(IssueCode.ValueAmbiguous);
    }

    private static IEnumerable<IssueCode> Codes((Order? Order, Extraction.Extraction Read) result) =>
        result.Read.Issues.Select(i => i.Code);

    private static (Order? Order, Extraction.Extraction Read) Assemble(params (string Name, string Text)[] files)
    {
        var attachments = files.Select(f => new Attachment(f.Name, Encoding.UTF8.GetBytes(f.Text))).ToList();
        var mail = new InboundMail("id", "a@example.com", "Order", false, "", attachments, Array.Empty<byte>());
        return OrderAssembler.Assemble(mail, Profile, Configuration);
    }
}
