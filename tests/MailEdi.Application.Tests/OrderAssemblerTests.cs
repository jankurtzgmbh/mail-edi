using System.Text;
using MailEdi.Application.Documents;
using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using Shouldly;
using Xunit;

namespace MailEdi.Application.Tests;

public sealed class OrderAssemblerTests
{
    private const string Csv = "Nummer;Empfaenger;Strasse;PLZ;Ort;Artikel;Menge\nB-1;\"Beispiel; Erika\";Weg 1;12345;Stadt;A-1;2\n";

    private static readonly ItemSource Source = new(
        "order*.csv",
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
        [OrderFields.Country],
        new("urn:example:erp", "erp", "NOTE", NoteLayout.Value));

    [Fact]
    public void ReadsOrderFromTheRelevantCsvFile()
    {
        var (order, _) = Assemble(("order-1.csv", Csv), ("stock.csv", "a;b\n1;2\n"));

        order.ShouldNotBeNull();
        order.ShipTo.Name.ShouldBe("Beispiel; Erika");
        order.ShipTo.CountryCode.ShouldBe("DE");
        order.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(2);
    }

    [Theory]
    [InlineData("", new[] { OrderFields.Phone, OrderFields.Mail })]
    [InlineData("Mail: a@example.org", new[] { OrderFields.Phone })]
    [InlineData("Phone: 1\nMail: a@example.org", new string[0])]
    [InlineData("Mobile: 2\nMail: a@example.org", new string[0])]
    public void MissingContactDataIsNotedAndDoesNotHoldTheOrder(string body, string[] missing)
    {
        var profile = Profile with
        {
            MailTextLabels = new Dictionary<string, string>
            {
                [OrderFields.Phone] = "Phone:",
                [OrderFields.Mobile] = "Mobile:",
                [OrderFields.Mail] = "Mail:",
            },
        };

        var (order, read) = Assemble(profile, body, ("order.csv", Csv));

        order.ShouldNotBeNull();
        read.Issues.Where(i => i.Code == IssueCode.ContactMissing).Select(i => i.Subject).ShouldBe(missing);
    }

    [Fact]
    public void ContactDataTheProfileDoesNotReadIsNotNoted()
    {
        var (_, read) = Assemble(("order.csv", Csv));

        read.Issues.ShouldNotContain(i => i.Code == IssueCode.ContactMissing);
    }

    [Fact]
    public void TheItemNumberIsTakenOutOfTheCell()
    {
        var csv = Csv.Replace(";A-1;", ";Xy_123456;", StringComparison.Ordinal);
        var profile = Profile with { Items = Source with { ItemNumberMatch = @"(?i)xy[-_](\d+)" } };

        var (order, _) = Assemble(profile, ("order.csv", csv));

        order.ShouldNotBeNull();
        order.Lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("123456");
    }

    [Fact]
    public void AnItemNumberOfAnotherShapeHoldsTheOrder()
    {
        var profile = Profile with { Items = Source with { ItemNumberMatch = @"(?i)xy[-_](\d+)" } };

        var result = Assemble(profile, ("order.csv", Csv));

        result.Order.ShouldBeNull();
        result.Read.Issues.ShouldContain(new Issue(IssueCode.RowUnclear, "A-1"));
    }

    [Fact]
    public void AFixedRecipientNeedsNoAddress()
    {
        var items = Source with { Fields = new Dictionary<string, string> { [OrderFields.OrderNumber] = "Nummer" } };
        var profile = Profile with { Items = items, Defaults = null, DeliveryNumber = "90500" };

        var (order, _) = Assemble(profile, ("order.csv", Csv));

        order.ShouldNotBeNull();
        order.Assignment.DeliveryNumber.ShouldBe("90500");
        order.Assignment.Kind.ShouldBe(OrderKind.Warehouse);
        order.Notes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Weg 1", OrderFields.Street)]
    [InlineData("12345", OrderFields.PostCode)]
    [InlineData("Stadt", OrderFields.City)]
    public void ADirectShipmentWithAnIncompleteAddressIsHeld(string value, string field)
    {
        var (order, read) = Assemble(("order.csv", Csv.Replace(value, "", StringComparison.Ordinal)));

        order.ShouldBeNull();
        read.Issues.ShouldContain(new Issue(IssueCode.RequiredFieldEmpty, field));
    }

    [Fact]
    public void APdfWithAScannedPageIsHeld()
    {
        var profile = Profile with { Items = new("*.pdf", "Artikel", "Menge") };
        var mail = new InboundMail(
            "id", "a@example.com", "Order", false, "", [new Attachment("1.pdf", new byte[] { 1 })], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, Configuration, new TwoPdfs(true, scanPage: 2));

        order.ShouldBeNull();
        read.Issues.ShouldContain(new Issue(IssueCode.ScanPage, "1.pdf, 2"));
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
    // A second file without any text is a scan that may hold a second order; a readable one without the table is named.
    [InlineData(false, IssueCode.AttachmentWithoutText, false)]
    [InlineData(true, IssueCode.AttachmentIgnored, true)]
    public void ASecondMatchingFileIsNeverPassedOverSilently(bool hasText, IssueCode code, bool usable)
    {
        var profile = Profile with { Items = new("*.pdf", "Artikel", "Menge"), DefaultWarehouse = true };
        var mail = new InboundMail(
            "id", "a@example.com", "Order", false, "", [new Attachment("1.pdf", new byte[] { 1 }), new Attachment("2.pdf", new byte[] { 2 })], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, Configuration, new TwoPdfs(hasText));

        (order is not null).ShouldBe(usable);
        read.Lines.ShouldHaveSingleItem();
        read.Issues.ShouldContain(new Issue(code, "2.pdf"));
    }

    [Theory]
    [InlineData("2 Stück")]
    [InlineData("2 Stk")]
    [InlineData("2 Stk.")]
    [InlineData("2 St.")]
    [InlineData("2 pcs")]
    [InlineData("2,00 St.")]
    [InlineData("2,00")]
    public void AUnitBehindAWholeQuantityIsAccepted(string quantity)
    {
        var csv = Csv.Replace(";A-1;2", ";A-1;" + quantity, StringComparison.Ordinal);

        var (order, _) = Assemble(("order.csv", csv));

        order.ShouldNotBeNull();
        order.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(2);
    }

    [Theory]
    [InlineData("0 Stück")]
    [InlineData("1,50 St.")]
    [InlineData("1.000 Stück")]
    [InlineData("2 Paar")]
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
        var csv = Csv + "B-1;\"Beispiel; Erika\";Weg 1;12345;Dorf;A-2;1\n";

        var (order, read) = Assemble(("order.csv", csv));

        order.ShouldBeNull();
        read.Values.ShouldNotContainKey(OrderFields.City);
        read.Issues.Select(n => n.Code).ShouldContain(IssueCode.ValueAmbiguous);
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

    [Fact]
    public void SeveralNamesMatchButOnlyOneFileHasTheColumns()
    {
        var (order, _) = Assemble(("order-1.csv", Csv), ("order-2.csv", "a;b\n1;2\n"));

        order.ShouldNotBeNull();
        order.Lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("A-1");
    }

    [Fact]
    public void ContradictionInTheMailTextIsNotSettledByTheAttachment()
    {
        var profile = Profile with { MailTextLabels = new Dictionary<string, string> { [OrderFields.City] = "Ort:" } };

        var (order, read) = Assemble(profile, "Ort: Stadt\nOrt: Dorf", ("order.csv", Csv));

        order.ShouldBeNull();
        read.Issues.ShouldContain(new Issue(IssueCode.ValueAmbiguous, OrderFields.City));
    }

    [Fact]
    public void RowsFromTheEndMarkerOnAreNoOrderLines()
    {
        var profile = Profile with { Items = Source with { Fields = new Dictionary<string, string>(), EndOfTable = "Gesamt" } };

        var (_, read) = Assemble(profile, ("order.csv", "Artikel;Menge\nA-1;2\nGesamt;2\n"));

        read.Lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("A-1");
    }

    [Theory]
    [InlineData("Summe Seite 1;\nA-2;5", true)]
    [InlineData("Summe A-2;3 Stk\nA-2;5", true)]
    [InlineData("Summe;2\nVersand frei;", false)]
    public void AnOrderLineBelowTheEndOfTheTableHoldsTheOrder(string rest, bool held)
    {
        var profile = Profile with { Items = Source with { Fields = new Dictionary<string, string>(), EndOfTable = "Summe" }, DefaultWarehouse = true };

        var result = Assemble(profile, ("order.csv", "Artikel;Menge\nA-1;2\n" + rest + "\n"));

        (result.Order is null).ShouldBe(held);
        Codes(result).Contains(IssueCode.RowAfterTableEnd).ShouldBe(held);
    }

    [Fact]
    public void AQuantityWithTooManyDigitsHoldsTheOrder()
    {
        var result = Assemble(("order.csv", Csv.Replace(";A-1;2", ";A-1;4001234567890", StringComparison.Ordinal)));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.QuantityTooLarge);
    }

    [Theory]
    [InlineData("A;B\n1;\"blue\n2;\" grey\n")]
    [InlineData("A;B\n\"x\" y;1\n")]
    public void TextAfterAClosingQuoteIsRejected(string csv) =>
        Should.Throw<DocumentException>(() => CsvText.Parse(csv, ';'));

    [Fact]
    public void BlanksAfterAClosingQuoteAreAllowed() =>
        CsvText.Parse("\"a\" ;\"\" ;c\r\n", ';').ShouldHaveSingleItem().Cells.ShouldBe(["a", "", "c"]);

    [Fact]
    public void TheEndOfAPdfTableIsDecidedOnTheLineAsItStands()
    {
        static PdfLine Line(int number, int page, params string[] cells) =>
            new(number, page, cells.Select((c, i) => new PdfSegment((i * 100) + 50, (i * 100) + 90, c)).ToList());
        var issues = new List<Issue>();

        var lines = PdfContentReader.Read(
            "order.pdf",
            [
                Line(1, 1, "Text", "Artikel", "Menge"), Line(2, 1, "Tisch", "100", "1"),
                Line(3, 2, "Artikel", "Text", "Menge"), Line(4, 2, "200", "Gesamtset", "2"), Line(5, 2, "300", "Stuhl", "4"),
                Line(6, 2, "Gesamt", "", "7"),
            ],
            Source with { Fields = new Dictionary<string, string>(), EndOfTable = "Gesamt" },
            new Dictionary<string, ReadValue>(),
            issues);

        issues.ShouldBeEmpty();
        lines.Select(l => l.ItemNumber).ShouldBe(["100", "200", "300"]);
    }

    [Fact]
    public void AnOrderLineOnAPageBelowTheEndOfAPdfTableIsNoted()
    {
        static PdfLine Line(int number, int page, params string[] cells) =>
            new(number, page, cells.Select((c, i) => new PdfSegment((i * 100) + 50, (i * 100) + 90, c)).ToList());
        var issues = new List<Issue>();

        var lines = PdfContentReader.Read(
            "order.pdf",
            [Line(1, 1, "Artikel", "Menge"), Line(2, 1, "100", "1"), Line(3, 1, "Summe Seite 1"), Line(4, 2, "200", "2")],
            Source with { Fields = new Dictionary<string, string>(), EndOfTable = "Summe" },
            new Dictionary<string, ReadValue>(),
            issues);

        lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("100");
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.RowAfterTableEnd, "200"));
    }

    [Fact]
    public void WarehouseNeedsNoAddress()
    {
        var profile = Profile with
        {
            Defaults = null,
            MailTextLabels = new Dictionary<string, string> { ["DeliveryGln"] = "GLN:" },
            Items = Source with { Fields = new Dictionary<string, string>() },
            Rules = [new("Lager", new Dictionary<string, string> { ["DeliveryGln"] = "4000000000006" }, OrderKind.Warehouse, "90500")],
        };

        var (order, read) = Assemble(profile, "GLN: 4000000000006", ("order.csv", "Artikel;Menge\nA-1;2\n"));

        order.ShouldNotBeNull();
        order.Assignment.DeliveryNumber.ShouldBe("90500");
        read.Issues.Where(i => i.Subject != OrderFields.OrderNumber).ShouldBeEmpty();
    }

    [Fact]
    public void WarehouseRuleWithoutNumberNeedsNoDeliveryData()
    {
        var profile = Profile with
        {
            Defaults = null,
            MailTextLabels = new Dictionary<string, string> { ["DeliveryGln"] = "GLN:" },
            Items = Source with { Fields = new Dictionary<string, string>() },
            Rules = [new("Lager", new Dictionary<string, string> { ["DeliveryGln"] = "4000000000006" }, OrderKind.Warehouse, CustomerNumber: "10002")],
        };

        var (order, read) = Assemble(profile, "GLN: 4000000000006", ("order.csv", "Artikel;Menge\nA-1;2\n"));

        order.ShouldNotBeNull();
        order.Assignment.ShouldBe(new Assignment("10002", null, OrderKind.Warehouse, "Lager"));
        read.Issues.Where(i => i.Subject != OrderFields.OrderNumber).ShouldBeEmpty();
    }

    [Fact]
    public void DefaultWarehouseProfileNeedsNoDeliveryData()
    {
        var profile = Profile with
        {
            Defaults = null,
            MailTextLabels = new Dictionary<string, string>(),
            Items = Source with { Fields = new Dictionary<string, string>() },
            Rules = [],
            DefaultWarehouse = true,
        };

        var (order, read) = Assemble(profile, "", ("order.csv", "Artikel;Menge\nA-1;2\n"));

        order.ShouldNotBeNull();
        order.Assignment.ShouldBe(new Assignment(profile.CustomerNumber, null, OrderKind.Warehouse, null));
        read.Issues.Where(i => i.Subject != OrderFields.OrderNumber).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Nr: 4711\nKunde: Beispiel", "4711, Beispiel")]
    [InlineData("Kunde: Beispiel", "Beispiel")]
    [InlineData("", null)]
    public void CommissionIsNoted(string text, string? note)
    {
        var profile = Profile with
        {
            MailTextLabels = new Dictionary<string, string>(Profile.MailTextLabels)
            {
                [OrderFields.CommissionNumber] = "Nr:",
                [OrderFields.CommissionName] = "Kunde:",
            },
        };

        var (order, read) = Assemble(profile, text, ("order.csv", Csv));

        read.Issues.SingleOrDefault(i => i.Code == IssueCode.Commission)?.Subject.ShouldBe(note);
        read.Issues.Any(i => i.Code == IssueCode.Commission).ShouldBe(note is not null);
    }

    [Theory]
    [InlineData("31.1.2026", true)]
    [InlineData("2026-01-31", true)]
    [InlineData("1/31/2026", false)]
    public void OrderDateIsReadOrNoted(string written, bool readable)
    {
        var profile = Profile with { MailTextLabels = new Dictionary<string, string> { [OrderFields.OrderDate] = "Datum:" } };

        var (order, _) = Assemble(profile, "Datum: " + written, ("order.csv", Csv));

        order!.OrderDate.ShouldBe(readable ? new DateOnly(2026, 1, 31) : null);
        order.Notes.Any(n => n.Code == IssueCode.DateInvalid).ShouldBe(!readable);
    }

    [Fact]
    public void TwoOrderNumbersHoldTheOrder()
    {
        var csv = Csv + "B-2;\"Beispiel; Erika\";Weg 1;12345;Stadt;A-2;1\n";

        var result = Assemble(("order.csv", csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.SeveralOrderNumbers);
    }

    [Fact]
    public void AnOrderNumberInTheFirstRowOnlyIsNotASecondOrder()
    {
        var csv = Csv + ";\"Beispiel; Erika\";Weg 1;12345;Stadt;A-2;1\n";

        var (order, _) = Assemble(("order.csv", csv));

        order.ShouldNotBeNull();
        order.Notes.Select(n => n.Code).ShouldNotContain(IssueCode.SeveralOrderNumbers);
    }

    [Theory]
    [InlineData("Summe;5")]
    [InlineData(";5")]
    public void ADoubtfulOrderLineHoldsTheOrder(string row)
    {
        var profile = Profile with { Items = Source with { Fields = new Dictionary<string, string>() } };

        var result = Assemble(profile, ("order.csv", "Artikel;Menge\nA-1;2\n" + row + "\n"));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.RowUnclear);
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("1234567", true)]
    [InlineData("12345", false)]
    [InlineData("3", false)]
    public void ItemNumbersFitTheConfiguredPattern(string number, bool fits)
    {
        var profile = Profile with { Items = Source with { Fields = new Dictionary<string, string>() }, DefaultWarehouse = true };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "", [new Attachment("order.csv", Encoding.UTF8.GetBytes($"Artikel;Menge\n{number};2\n"))], Array.Empty<byte>());
        var configuration = Configuration with { ItemNumberPattern = @"\d{6,7}" };

        var (order, _) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        (order is not null).ShouldBe(fits);
    }

    [Theory]
    [InlineData("99", true)]
    [InlineData("100", false)]
    public void AQuantityAboveTheConfiguredMaximumHoldsTheOrder(string quantity, bool plausible)
    {
        var csv = Csv.Replace(";A-1;2", ";A-1;" + quantity, StringComparison.Ordinal);
        var mail = new InboundMail("id", "a@example.com", "Order", false, "", [new Attachment("order.csv", Encoding.UTF8.GetBytes(csv))], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, Profile, Configuration with { MaxQuantity = 99 }, new NoDocuments());

        (order is not null).ShouldBe(plausible);
    }

    [Fact]
    public void ALaterPdfPageMayHaveTheColumnsInAnotherOrder()
    {
        static PdfLine Line(int number, int page, string first, string second) =>
            new(number, page, [new(50, 90, first), new(250, 290, second)]);
        var values = new Dictionary<string, ReadValue>();
        var issues = new List<Issue>();

        var lines = PdfContentReader.Read(
            "order.pdf",
            [Line(1, 1, "Artikel", "Menge"), Line(2, 1, "100", "1"), Line(3, 2, "Menge", "Artikel"), Line(4, 2, "3", "7105")],
            Source with { Fields = new Dictionary<string, string>() },
            values,
            issues);

        issues.ShouldBeEmpty();
        lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("100", 1), ("7105", 3)]);
    }

    [Fact]
    public void ALetterheadOnAPageWithoutHeaderIsDoubtful()
    {
        static PdfLine Line(int number, int page, params (double Left, string Text)[] cells) =>
            new(number, page, cells.Select(c => new PdfSegment(c.Left, c.Left + 40, c.Text)).ToList());
        var issues = new List<Issue>();

        PdfContentReader.Read(
            "order.pdf",
            [Line(1, 1, (50, "Artikel"), (250, "Menge")), Line(2, 1, (50, "A-1"), (250, "1")), Line(3, 2, (50, "Seite2"))],
            Source with { Fields = new Dictionary<string, string>() },
            new Dictionary<string, ReadValue>(),
            issues);

        issues.Select(i => i.Code).ShouldContain(IssueCode.RowUnclear);
    }

    [Theory]
    [InlineData("Artikel;Menge;Text\nA-1;2;\"blau\nA-2;1;rot\n")]
    [InlineData("Artikel;Menge;Text\nA-1;2;\"blau\nA-2;1;\"rot\n")]
    public void ABrokenQuoteInCsvHoldsTheOrder(string csv)
    {
        var profile = Profile with { Items = Source with { Fields = new Dictionary<string, string>() } };

        var result = Assemble(profile, ("order.csv", csv));

        result.Order.ShouldBeNull();
        Codes(result).ShouldContain(IssueCode.AttachmentUnreadable);
    }

    [Fact]
    public void ContradictingShippingMethodsAreNotReplacedByTheProfile()
    {
        var profile = Profile with
        {
            ShippingMethod = "Spedition",
            MailTextLabels = new Dictionary<string, string> { [OrderFields.ShippingMethod] = "Versand:" },
        };

        var (order, _) = Assemble(profile, "Versand: Express\nVersand: Paket", ("order.csv", Csv));

        order!.ShippingMethod.ShouldBeNull();
    }

    [Fact]
    public void ARequiredDateThatCannotBeReadHoldsTheOrder()
    {
        var profile = Profile with { MailTextLabels = new Dictionary<string, string> { [OrderFields.OrderDate] = "Datum:" } };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "Datum: 31.02.2026", [new Attachment("order.csv", Encoding.UTF8.GetBytes(Csv))], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, profile, Configuration with { RequiredFields = [OrderFields.OrderDate] }, new NoDocuments());

        order.ShouldBeNull();
    }

    [Theory]
    [InlineData("Paket", true)]
    [InlineData(null, false)]
    public void ARequiredShippingMethodMayComeFromTheProfile(string? method, bool usable)
    {
        var profile = Profile with { ShippingMethod = method };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "", [new Attachment("order.csv", Encoding.UTF8.GetBytes(Csv))], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, profile, Configuration with { RequiredFields = [OrderFields.ShippingMethod] }, new NoDocuments());

        (order is not null).ShouldBe(usable);
    }

    [Fact]
    public void AQuotedValueThatNamesAFieldChangesNothingElse()
    {
        var (_, read) = Assemble(("order.csv", Csv.Replace(";A-1;2", ";A-1;Country", StringComparison.Ordinal)));

        read.CountryCode.ShouldBe("DE");
    }

    [Theory]
    [InlineData("D-27498", "DE", "27498")]
    [InlineData("DE 27498", "Deutschland", "27498")]
    [InlineData("X-27498", "DE", "X-27498")]
    public void CountryLettersBeforeThePostCodeAreRemoved(string written, string country, string expected)
    {
        var profile = Profile with { MailTextLabels = new Dictionary<string, string> { [OrderFields.Country] = "Land:" } };
        var csv = Csv.Replace("12345", written, StringComparison.Ordinal);
        var attachments = new[] { new Attachment("order.csv", Encoding.UTF8.GetBytes(csv)) };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "Land: " + country, attachments, Array.Empty<byte>());
        var configuration = Configuration with
        {
            CountryNames = new Dictionary<string, string> { ["Deutschland"] = "DE", ["DE"] = "DE", ["D"] = "DE" },
        };

        var (order, _) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        order!.ShipTo.PostCode.ShouldBe(expected);
    }

    [Fact]
    public void ARuleOnTheCountryComparesTheCode()
    {
        var profile = Profile with
        {
            MailTextLabels = new Dictionary<string, string> { [OrderFields.Country] = "Land:" },
            Rules = [new("Inland", new Dictionary<string, string> { [OrderFields.Country] = "DE" }, OrderKind.Warehouse, "90500")],
        };

        var (order, _) = Assemble(profile, "Land: Deutschland", ("order.csv", Csv));

        order!.Assignment.DeliveryNumber.ShouldBe("90500");
    }

    [Theory]
    [InlineData("2 x 123456\n10x 234567 (blau)\nViele Grüße\nTel. 1234567", true, 2)]
    [InlineData("2 x 123456\nund bitte noch 3 Stück 234567", false, 1)]
    [InlineData("1,5 x 123456\n123456", false, 1)]
    public void OrderLinesCanStandInTheMailText(string text, bool usable, int count)
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x {item} *", EndOfTable: "Viele Grüße"), DefaultWarehouse = true };
        var configuration = Configuration with { ItemNumberPattern = @"\d{6,7}" };
        var mail = new InboundMail("id", "a@example.com", "Order", false, text, [], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        (order is not null).ShouldBe(usable);
        read.Lines.Count.ShouldBe(count);
    }

    [Theory]
    // A blank between item and quantity must be there: a number alone is not split.
    [InlineData("{item} {quantity}", "123456 3\n7000012", false, 1)]
    [InlineData("{quantity} {item}", "3 123456\n7000012", false, 1)]
    // "*" takes no part of a number.
    [InlineData("* {quantity} x {item}", "Bitte 125 x 123456", false, 1)]
    // A second line or position in the free text is not passed over.
    [InlineData("{quantity} x {item} *", "2 x 123456 und 3 x 234567", false, 1)]
    [InlineData("{quantity} x {item} *", "2 x 123456 und 234567", false, 1)]
    // A line with a quantity but without a usable item number.
    [InlineData("{quantity} x {item}", "2 x 123456\n3 x 40002 Stuhl", false, 1)]
    [InlineData("{quantity} x {item}", "2 x 123456\n1 x Tisch rund", false, 1)]
    [InlineData("{quantity} x {item}", "2 x 123456\nStuhl rund, 3 Stück", false, 1)]
    [InlineData("{quantity} x {item}", "Guten Tag,\n2 x 123456\nMit freundlichen Grüßen", true, 1)]
    // After "*" and a blank the item is a whole word, never the end of one.
    [InlineData("{quantity} x * {item}", "2 x Stuhl AB123456", false, 1)]
    [InlineData("{quantity} x * {item}", "2 x Stuhl, blau - 123456", true, 1)]
    [InlineData("{quantity} x * {item}", "2 x 123456", true, 1)]
    [InlineData("{quantity} x *{item}", "2 x Stuhl AB123456", false, 1)]
    public void NoPositionOfTheMailTextIsChangedOrLost(string template, string text, bool usable, int count)
    {
        var profile = Profile with { Items = new(MailTextLine: template), DefaultWarehouse = true };
        var configuration = Configuration with { ItemNumberPattern = @"\d{6,7}", MaxQuantity = 99 };
        var mail = new InboundMail("id", "a@example.com", "Order", false, text, [], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        (order is not null).ShouldBe(usable);
        read.Lines.Count.ShouldBe(count);
    }

    [Fact]
    public void AnItemAfterFreeTextIsNotCutShort()
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x * {item}"), DefaultWarehouse = true };
        var configuration = Configuration with { ItemNumberPattern = @"(?:[A-Z]{2})?\d{6}" };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "2 x Stuhl AB123456", [], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        order.ShouldNotBeNull();
        order.Lines.ShouldHaveSingleItem().ItemNumber.ShouldBe("AB123456");
    }

    [Theory]
    [InlineData("1 x 123456\nViele Grüße\nBitte zusätzlich:\n3 x 234567", false)]
    [InlineData("1 x 123456\nViele Grüße\nTel. 1234567", true)]
    public void APositionBelowTheEndOfTheTextHoldsTheOrder(string text, bool usable)
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x {item}", EndOfTable: "Viele Grüße"), DefaultWarehouse = true };
        var configuration = Configuration with { ItemNumberPattern = @"\d{6,7}" };
        var mail = new InboundMail("id", "a@example.com", "Order", false, text, [], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        (order is not null).ShouldBe(usable);
        read.Lines.ShouldHaveSingleItem();
        read.Issues.Any(i => i.Code == IssueCode.RowAfterTableEnd).ShouldBe(!usable);
    }

    private const string BlockMail = """
        ========================================
        ORDER 700001
        ========================================
        Order: 700001
        First: Erika
        Last: Beispiel
        Street: Beispielweg
        Number: 5
        Postcode: 12345
        City: Beispielstadt
        Country: Deutschland

        Items:
        Qty: 2
        Article: 123456
        Text: Table 80 x 80
        EAN: 4000000000006
        ========================================

        Our customer number: 10001
        Hotline 1234567
        """;

    private static readonly PartnerProfile BlockProfile = Profile with
    {
        MailTextLabels = new Dictionary<string, string>
        {
            [OrderFields.OrderNumber] = "Order:",
            [OrderFields.FirstName] = "First:",
            [OrderFields.LastName] = "Last:",
            [OrderFields.Street] = "Street:",
            [OrderFields.HouseNumber] = "Number:",
            [OrderFields.PostCode] = "Postcode:",
            [OrderFields.City] = "City:",
            [OrderFields.Country] = "Country:",
        },
        Items = new(
            EndOfTable: "Our customer number:",
            MailTextBlock: new("Article:", "Qty:", "Text:"),
            IgnoredAttachments: ["*.pdf"]),
    };

    private static (Order? Order, Extraction.Extraction Read) AssembleBlock(string text, params string[] files)
    {
        var mail = new InboundMail(
            "id", "a@example.com", "Order", false, text, [.. files.Select(f => new Attachment(f, Array.Empty<byte>()))], Array.Empty<byte>());
        var configuration = Configuration with { ItemNumberPattern = @"\d{6,7}", MaxQuantity = 99 };
        return OrderAssembler.Assemble(mail, BlockProfile, configuration, new NoDocuments());
    }

    [Fact]
    public void APositionOfLabelledLinesAndAnAddressInPartsAreRead()
    {
        var (order, read) = AssembleBlock(BlockMail, "delivery-note.pdf");

        order.ShouldNotBeNull();
        order.ShipTo.Name.ShouldBe("Erika Beispiel");
        order.ShipTo.Street.ShouldBe("Beispielweg 5");
        order.Lines.ShouldHaveSingleItem().ShouldBe(new OrderLine("123456", 2, "mail text", 15, QuantityLine: 14));
        read.Issues.ShouldBeEmpty();
    }

    [Fact]
    public void SeveralPositionsOfLabelledLinesAreRead()
    {
        var (order, _) = AssembleBlock(BlockMail.Replace("EAN: 4000000000006", "Qty: 1\nArticle: 234567", StringComparison.Ordinal));

        order.ShouldNotBeNull();
        order.Lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("123456", 2), ("234567", 1)]);
    }

    [Theory]
    // Half a position, also before a complete one or across the end of an order.
    [InlineData("EAN: 4000000000006", "Qty: 1")]
    [InlineData("EAN: 4000000000006", "Article: 234567")]
    [InlineData("Qty: 2", "Qty: 3\nQty: 2")]
    [InlineData("Article: 123456", "===\nArticle: 123456")]
    [InlineData("Article: 123456", "City: Beispielstadt\nArticle: 123456")]
    // Something that names a position without its labels, or below the end.
    [InlineData("EAN: 4000000000006", "please add 234567")]
    [InlineData("EAN: 4000000000006", "and 3 x the chair")]
    [InlineData("Text: Table 80 x 80", "Text: with 234567")]
    [InlineData("Hotline 1234567", "Qty: 1\nArticle: 234567")]
    [InlineData("Article: 123456", "Article: 123456 and 234567")]
    // A second order in the same mail.
    [InlineData("Our customer number: 10001", "Order: 700002\nQty: 1\nArticle: 234567")]
    public void ADoubtfulBlockMailIsHeld(string line, string replacement)
    {
        var (order, _) = AssembleBlock(BlockMail.Replace(line, replacement, StringComparison.Ordinal));

        order.ShouldBeNull();
    }

    [Fact]
    public void AFileTheProfileDoesNotIgnoreHoldsABlockOrder()
    {
        var (order, read) = AssembleBlock(BlockMail, "note.pdf", "positions.xlsx");

        order.ShouldBeNull();
        read.Issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.AttachmentNotRead, "positions.xlsx"));
    }

    [Fact]
    public void AMissingHouseNumberIsANote()
    {
        var (order, _) = AssembleBlock(BlockMail.Replace("Number: 5", "Number:", StringComparison.Ordinal));

        order.ShouldNotBeNull();
        order.ShipTo.Street.ShouldBe("Beispielweg");
        order.Notes.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.ValueMissing, OrderFields.HouseNumber));
    }

    [Fact]
    public void AContradictoryPartLeavesTheWholeFieldEmpty()
    {
        var (order, read) = AssembleBlock(BlockMail.Replace("Number: 5", "Number: 5\nNumber: 7", StringComparison.Ordinal));

        order.ShouldBeNull();
        read.Values.ShouldNotContainKey(OrderFields.Street);
        read.Issues.ShouldContain(new Issue(IssueCode.ValueAmbiguous, OrderFields.Street));
    }

    [Fact]
    public void AnAnchoredItemPatternStillFindsANumberWithinALine()
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x {item}") };
        var configuration = Configuration with { ItemNumberPattern = @"^\d{6}$" };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "2 x 123456\nund zusätzlich 234567.", [], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, profile, configuration, new NoDocuments());

        order.ShouldBeNull();
    }

    [Theory]
    [InlineData("order.xlsm", true)]
    [InlineData("order.zip", true)]
    [InlineData("logo.png", false)]
    [InlineData("smime.p7s", false)]
    public void AnyAttachmentButPicturesAndSignaturesHoldsAMailTextOrder(string name, bool held)
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x {item}"), DefaultWarehouse = true };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "1 x 123456", [new Attachment(name, Array.Empty<byte>())], Array.Empty<byte>());

        var (order, _) = OrderAssembler.Assemble(mail, profile, Configuration, new NoDocuments());

        (order is null).ShouldBe(held);
    }

    [Fact]
    public void ADocumentBesideOrderLinesInTheTextHoldsTheOrder()
    {
        var profile = Profile with { Items = new(MailTextLine: "{quantity} x {item}") };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "1 x 123456", [new Attachment("more.pdf", Array.Empty<byte>())], Array.Empty<byte>());

        var (order, read) = OrderAssembler.Assemble(mail, profile, Configuration, new NoDocuments());

        order.ShouldBeNull();
        read.Issues.ShouldContain(new Issue(IssueCode.AttachmentNotRead, "more.pdf"));
    }

    [Theory]
    [InlineData("a@example.com", true)]
    [InlineData("other@example.com", false)]
    [InlineData("", false)]
    public void ABrokenProfileHoldsTheMailsOfItsSenders(string brokenSender, bool held)
    {
        IReadOnlyList<string> senders = brokenSender.Length == 0 ? [] : [brokenSender];
        var configuration = Configuration with { BrokenProfiles = [new("X", "broken", senders)] };
        var mail = new InboundMail("id", "a@example.com", "Order", false, "", [new Attachment("order.csv", Encoding.UTF8.GetBytes(Csv))], Array.Empty<byte>());

        var assessment = MailAssessment.Assess(mail, configuration, new NoDocuments());

        assessment.Read.Issues.Any(i => i.Code == IssueCode.ProfileBroken).ShouldBe(held);
        (assessment.Order is null).ShouldBe(held);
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
        return OrderAssembler.Assemble(mail, profile, Configuration, new NoDocuments());
    }
}

// The first PDF has the item table, the second one some other text or none at all.
internal sealed class TwoPdfs(bool secondHasText, int scanPage = 0) : IDocumentReader
{
    public IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content) => scanPage == 0 ? [] : [scanPage];

    public IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content) => throw new DocumentException();

    public IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content) => content.Span[0] == 1
        ? [Line(1, "Artikel", "Menge"), Line(2, "123456", "2")]
        : secondHasText ? [Line(1, "Lagerliste", "Januar")] : [];

    private static PdfLine Line(int number, string first, string second) =>
        new(number, 1, [new(50, 90, first), new(300, 340, second)]);
}

// The CSV tests never reach a PDF or Excel reader.
internal sealed class NoDocuments : IDocumentReader
{
    public IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content) => throw new DocumentException();

    public IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content) => throw new DocumentException();

    public IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content) => throw new DocumentException();
}
