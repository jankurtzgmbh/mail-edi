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

public sealed class AiReaderTests
{
    // With line feeds, so that the replacements below fit however the file was checked out.
    private static readonly string Mail = """
        Hallo Frau Muster,

        bitte liefern Sie:

        Kom Beispiel:
        1x Muster Schreibtisch
        Art. 400001 - Auslieferung Lieferant

        Erika Beispiel
        Beispielweg 5
        12345 Beispielstadt
        Tel.: 030-1234567
        Email: erika@example.com

        Gruß
        Max Muster
        """.ReplaceLineEndings("\n");

    private static readonly PartnerProfile Profile = new(
        "P", 1, ProfileStage.Active, ["a@example.com"], "10001", new Dictionary<string, string>(),
        new ItemSource(ByAi: true), [], Defaults: new Dictionary<string, string> { [OrderFields.Country] = "DE" });

    private static readonly Configuration Configuration = new(
        new("DE", new[] { "DE" }, "90010", "90020", "90030", []),
        new Dictionary<string, string> { ["DE"] = "DE" },
        [Profile],
        [OrderFields.Country],
        new("urn:example:erp", "erp", "NOTE", NoteLayout.Value),
        ItemNumberPattern: "[0-9]{6,7}");

    // What the model chooses, by the start of the line.
    private static readonly Dictionary<string, string> Choices = new()
    {
        [OrderFields.Name] = "Erika",
        [OrderFields.Street] = "Beispielweg",
        [OrderFields.PostCode] = "12345",
        [OrderFields.CommissionName] = "Kom",
        ["item0"] = "1x",
    };

    [Fact]
    public void AFreelyWrittenMailBecomesAnOrderWithValuesOfTheMail()
    {
        var (order, _) = Assemble(Mail, Choices);

        order.ShouldNotBeNull();
        order.OrderNumber.ShouldBe("Kom. Beispiel");
        order.ShipTo.ShouldBe(new Address("Erika Beispiel", "Beispielweg 5", "12345", "Beispielstadt", "DE"));
        order.Lines.ShouldHaveSingleItem().ShouldBe(new OrderLine("400001", 1, "mail text", 7, QuantityLine: 6));
        order.Contact.ShouldBe(new DeliveryContact("030-1234567", "erika@example.com", ""));
        order.Notes.Select(n => n.Code).ShouldContain(IssueCode.AiRead);
        order.Notes.ShouldContain(new Issue(IssueCode.Commission, "Beispiel"));
    }

    [Fact]
    public void AStatedOrderNumberCountsBeforeTheCommission()
    {
        var choices = new Dictionary<string, string>(Choices) { [OrderFields.OrderNumber] = "Bestellnr" };

        var (order, _) = Assemble("Bestellnr: B-77\n" + Mail, choices);

        order.ShouldNotBeNull().OrderNumber.ShouldBe("B-77");
    }

    [Fact]
    public void AnUnsureAnswerHoldsTheOrder()
    {
        var (order, read) = Assemble(Mail, Choices, probability: 0);

        order.ShouldBeNull();
        read.Issues.ShouldContain(new Issue(IssueCode.AiUnsure, OrderFields.Name));
    }

    [Theory]
    [InlineData(OrderFields.Name, "Max")]
    [InlineData(OrderFields.Street, "Hallo")]
    public void AnAddressThatIsNoBlockHoldsTheOrder(string field, string line)
    {
        var choices = new Dictionary<string, string>(Choices) { [field] = line };

        var (order, read) = Assemble(Mail, choices);

        order.ShouldBeNull();
        read.Issues.ShouldContain(i => i.Code == IssueCode.AddressBlockUnclear);
    }

    [Fact]
    public void AnArticleTheModelLeavesOutHoldsTheOrder()
    {
        var (order, read) = Assemble(Mail.Replace("1x Muster Schreibtisch", "1x Muster Schreibtisch\nArt. 400002", StringComparison.Ordinal), Choices);

        order.ShouldBeNull();
        read.Issues.ShouldContain(i => i.Code == IssueCode.RowUnclear);
    }

    [Theory]
    [InlineData("2x Tisch", "3x Stuhl", true)]
    [InlineData("3x Stuhl", "2x Tisch", false)]
    public void QuantitiesMustStandNextToTheirArticles(string first, string second, bool delivered)
    {
        var mail = Mail.Replace("1x Muster Schreibtisch\nArt. 400001", "2x Tisch\nArt. 400001\n3x Stuhl\nArt. 400002", StringComparison.Ordinal);
        var choices = new Dictionary<string, string>(Choices) { ["item0"] = first, ["item1"] = second };

        var (order, _) = Assemble(mail, choices);

        (order is not null).ShouldBe(delivered);
        if (order is not null)
        {
            order.Lines.Select(l => (l.ItemNumber, l.Quantity)).ShouldBe([("400001", 2), ("400002", 3)]);
        }
    }

    [Fact]
    public void WithoutTheModelTheOrderIsHeld()
    {
        var assessment = MailAssessment.Assess(Inbound(Mail), Configuration, new NoDocuments());

        assessment.Order.ShouldBeNull();
        assessment.Read.Issues.ShouldContain(new Issue(IssueCode.AiNotRead));
    }

    [Theory]
    [InlineData("a@example.com", false, ProfileStage.Active, true)]
    [InlineData("a@example.com", false, ProfileStage.Trial, true)]
    [InlineData("a@example.com", false, ProfileStage.Draft, false)]
    [InlineData("a@example.com", true, ProfileStage.Active, false)]
    [InlineData("b@example.com", false, ProfileStage.Active, false)]
    public void OnlyAnOrderMailOfAKnownPartnerIsSentToTheModel(string sender, bool reply, ProfileStage stage, bool sent)
    {
        var configuration = Configuration with { Profiles = [Profile with { Stage = stage }] };
        var mail = Inbound(Mail) with { Sender = sender, IsReply = reply };

        MailAssessment.Questions(mail, configuration).Count.ShouldBe(sent ? 7 : 0);
    }

    [Fact]
    public void TheCheckerIsAskedAboutAddressCompletenessAndEveryPosition()
    {
        var order = Assemble(Mail, Choices).Order.ShouldNotBeNull();

        var questions = AiCheck.Questions(order);

        questions.Select(q => q.Key).ShouldBe(["order", "address", "complete", "line0"]);
        questions[1].Instructions.ShouldContain("Erika Beispiel, Beispielweg 5, 12345 Beispielstadt");
        questions[3].Instructions.ShouldContain("1 pieces of article 400001");
    }

    [Theory]
    [InlineData("yes", 0.95, null)]
    [InlineData("yes", 0.5, "400001")]
    [InlineData("no", 0.99, "400001")]
    public void AnythingButASureYesIsADoubt(string choice, double probability, string? concern)
    {
        var order = Assemble(Mail, Choices).Order.ShouldNotBeNull();
        var answers = AiCheck.Questions(order).ToDictionary(q => q.Key, _ => new AiAnswer("yes", 0.99));
        answers["line0"] = new(choice, probability);

        var doubts = AiCheck.Doubts(order, answers, 0.9);

        doubts.ShouldBe(concern is null ? [] : [new Issue(IssueCode.AiDoubt, concern)]);
        Profile.Holds(IssueCode.AiDoubt).ShouldBeTrue();
    }

    [Theory]
    [InlineData("yes", CaseStatus.Delivered)]
    [InlineData("no", CaseStatus.Review)]
    public async Task TheCheckerHasTheLastWord(string checkerSays, CaseStatus expected)
    {
        var reader = new FakeModel(q => Choices.TryGetValue(q.Key, out var start)
            ? q.Options.First(o => o.Value.StartsWith(start, StringComparison.Ordinal)).Key
            : "none");
        var checker = new FakeModel(_ => checkerSays);
        var processor = new MailProcessor(
            new NoDocuments(), new FakeExporter(), new FakeArchive(), new FakeDestination(), new(reader, checker, 0.9));

        var result = await processor.ProcessAsync(Inbound(Mail), Configuration, TestContext.Current.CancellationToken);

        result.Status.ShouldBe(expected);
    }

    private sealed class FakeModel(Func<AiQuestion, string> choose) : IMailAi
    {
        public Task<IReadOnlyDictionary<string, AiAnswer>> ChooseAsync(
            string text, IReadOnlyList<AiQuestion> questions, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, AiAnswer>>(
                questions.ToDictionary(q => q.Key, q => new AiAnswer(choose(q), 1)));
    }

    private sealed class FakeExporter : IOrderExporter
    {
        public string FileExtension => ".xml";

        public byte[] Export(Order order) => [];
    }

    private sealed class FakeArchive : ICaseArchive
    {
        public Task<StoredCase> AddAsync(CaseRecord record, ReadOnlyMemory<byte> mail, CancellationToken cancellationToken) =>
            Task.FromResult(new StoredCase("case", null));

        public Task AddExportAsync(string caseId, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task MarkDeliveredAsync(string caseId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task MarkFailedAsync(string caseId, Issue reason, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeDestination : IOrderDestination
    {
        public Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private static InboundMail Inbound(string body) =>
        new("id", "a@example.com", "Bestellung", false, body, [], ReadOnlyMemory<byte>.Empty);

    private static (Order? Order, Extraction.Extraction Read) Assemble(
        string body, Dictionary<string, string> choices, double probability = 1)
    {
        var mail = Inbound(body);
        var answers = MailAssessment.Questions(mail, Configuration).ToDictionary(
            q => q.Key,
            q => new AiAnswer(
                choices.TryGetValue(q.Key, out var start)
                    ? q.Options.First(o => o.Value.StartsWith(start, StringComparison.Ordinal)).Key
                    : "none",
                probability));
        return OrderAssembler.Assemble(mail, Profile, Configuration, new NoDocuments(), new(answers));
    }

    private sealed class NoDocuments : IDocumentReader
    {
        public IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content) => [];

        public IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content) => [];

        public IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content) => [];
    }
}
