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
        "P", 1, ProfileStage.Active, ["a@example.com"], "10001", new Dictionary<string, string>(), Source, [], Defaults: new Dictionary<string, string> { [OrderFields.Country] = "DE" });

    private static readonly Configuration Configuration = new(
        new("DE", new[] { "DE" }, "90010", "90020", "90030", []),
        new Dictionary<string, string> { ["Deutschland"] = "DE", ["DE"] = "DE" },
        [Profile],
        [OrderFields.Country]);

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
    public void MissingFileGivesNoOrder()
    {
        var result = Assemble(("stock.csv", Csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.AttachmentMissing);
    }

    [Fact]
    public void TwoMatchingFilesGiveNoOrder()
    {
        var result = Assemble(("order-1.csv", Csv), ("order-2.csv", Csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.AttachmentAmbiguous);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1,5")]
    [InlineData("")]
    public void InvalidQuantityStaysEmptyWithANote(string quantity)
    {
        var csv = Csv.Replace(";A-1;2", ";A-1;" + quantity, StringComparison.Ordinal);

        var (order, _) = Assemble(("order.csv", csv));

        order.ShouldNotBeNull();
        order.Lines.ShouldHaveSingleItem().Quantity.ShouldBeNull();
        order.Notes.Select(n => n.Code).ShouldContain(IssueCode.QuantityInvalid);
    }

    [Fact]
    public void ValuesThatDisagreeStayEmptyWithANote()
    {
        var csv = Csv + "B-2;\"Beispiel; Erika\";Weg 1;12345;Stadt;A-2;1\n";

        var (order, _) = Assemble(("order.csv", csv));

        order.ShouldNotBeNull();
        order.OrderNumber.ShouldBeNull();
        order.Notes.Select(n => n.Code).ShouldContain(IssueCode.ValueAmbiguous);
    }

    [Fact]
    public void ProfileCanHoldOrdersWithACertainNote()
    {
        var strict = Profile with { HoldOn = [IssueCode.QuantityInvalid] };
        var csv = Csv.Replace(";A-1;2", ";A-1;", StringComparison.Ordinal);

        Assemble(strict, ("order.csv", csv)).Order.ShouldBeNull();
    }

    [Fact]
    public void DefaultFillsAMissingValueAndSaysSo()
    {
        var (order, _) = Assemble(("order.csv", Csv));

        order!.ShipTo.CountryCode.ShouldBe("DE");
        order.Notes.ShouldContain(new Issue(IssueCode.DefaultAssumed, "Country = DE"));
    }

    [Fact]
    public void EmptyMandatoryFieldWithoutDefaultHoldsTheOrder()
    {
        var result = Assemble(Profile with { Defaults = null }, ("order.csv", Csv));

        result.Order.ShouldBeNull();
        result.Read.Issues.ShouldContain(new Issue(IssueCode.RequiredFieldEmpty, OrderFields.Country));
    }

    [Fact]
    public void DefaultDoesNotOverrideAnUnknownCountry()
    {
        var profile = Profile with
        {
            MailTextLabels = new Dictionary<string, string> { [OrderFields.Country] = "Land:" },
        };

        var result = Assemble(profile, "Land: Nirgendwo", ("order.csv", Csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.CountryUnknown);
    }

    private static IEnumerable<IssueCode> Codes((Order? Order, Extraction.Extraction Read) result) =>
        result.Read.Issues.Select(i => i.Code);

    private static (Order? Order, Extraction.Extraction Read) Assemble(params (string Name, string Text)[] files) =>
        Assemble(Profile, files);

    private static (Order? Order, Extraction.Extraction Read) Assemble(
        PartnerProfile profile,
        params (string Name, string Text)[] files) => Assemble(profile, "", files);

    private static (Order? Order, Extraction.Extraction Read) Assemble(
        PartnerProfile profile,
        string body,
        params (string Name, string Text)[] files)
    {
        var attachments = files.Select(f => new Attachment(f.Name, Encoding.UTF8.GetBytes(f.Text))).ToList();
        var mail = new InboundMail("id", "a@example.com", "Order", false, body, attachments, Array.Empty<byte>());
        return OrderAssembler.Assemble(mail, profile, Configuration);
    }
}
