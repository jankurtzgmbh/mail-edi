using MailEdi.Application.Documents;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

/// <summary>What a run through the windows with the mouse found.</summary>
public sealed class ClickTestFindingsTests
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    [Fact]
    public async Task AnItemNumberBelowItsPositionIsMarkedInItsOwnLine()
    {
        var configuration = await LoadAsync();
        var profile = configuration.Profiles.Single(p => p.Id == "MUSTER") with
        {
            Items = new ItemSource("*.pdf", "Nr", "Menge", ItemNumberLabel: "Herstellernummer:"),
        };
        var pdf = new FixedPdf(
            Row(20, ("Nr", 50), ("Menge", 400)),
            Row(21, ("X-1", 50), ("4", 400)),
            Row(22, ("Herstellernummer: 499001", 200)));

        var view = Check(configuration, pdf).Check(Mail(new Attachment("note.pdf", new byte[] { 1 })), profile);

        var item = view.Items.ShouldHaveSingleItem();
        item.ItemNumber.ShouldBe("499001");
        var place = item.Place.ShouldNotBeNull();
        place.Line.ShouldBe(22);
        var document = view.Sources[place.Source].Pdf.ShouldNotBeNull();
        document.Find(place).ShouldNotBeNull();
        var quantity = item.QuantityPlace.ShouldNotBeNull();
        quantity.Line.ShouldBe(21);
        document.Find(quantity).ShouldNotBeNull();
    }

    [Fact]
    public void TheImportFileIsShownWithOneElementPerLineAndHtmlStaysAsItIs()
    {
        var shown = ImportFileText.Readable(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><a><b><c>1</c></b><t>x <strong>y</strong></t></a>");

        shown.ReplaceLineEndings("\n").ShouldBe(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<a>\n  <b>\n    <c>1</c>\n  </b>\n  <t>x <strong>y</strong></t>\n</a>");
    }

    [Fact]
    public async Task TheNewPartnerShowsWhichPositionsItReadsAndWhatIsWrongWithThem()
    {
        var configuration = await LoadAsync();
        var mail = Mail(new Attachment("positionen.csv", "Artikelnummer;Menge\nStuhl;2\n"u8.ToArray()));
        var draft = new PartnerDraft(mail, configuration, new DocumentReader()) { Id = "NEU", CustomerNumber = "1" };
        var view = Check(configuration, new DocumentReader()).Check(mail, draft.ToProfile());

        var status = draft.Status(view, null);

        status.ShouldContain("Positionen: 1");
        status.ShouldContain("Stuhl × 2");
        view.ItemWarnings.ShouldNotBeEmpty();
        status.ShouldContain("⚠ " + view.ItemWarnings[0]);
        draft.Problems(view).ShouldBeEmpty();
    }

    [Fact]
    public async Task AMessageAboutAClickKeepsTheCountAndTheWarnings()
    {
        var configuration = await LoadAsync();
        var mail = Mail(new Attachment("positionen.csv", "Artikelnummer;Menge\nA-100;2\n"u8.ToArray()));
        var draft = new PartnerDraft(mail, configuration, new DocumentReader());
        var view = Check(configuration, new DocumentReader()).Check(mail, draft.ToProfile());

        var status = draft.Status(view, "Kein Doppelpunkt.");

        status.ShouldStartWith("Kein Doppelpunkt.");
        status.ShouldContain("Positionen: 1");
        status.ShouldContain(draft.Problems(view)[0]);
    }

    [Fact]
    public async Task ManyBadPositionsDoNotPushTheFieldsAway()
    {
        var configuration = await LoadAsync();
        var rows = string.Concat(Enumerable.Range(1, 12).Select(i => $"{new string('x', 200)} {i};x\n"));
        var mail = Mail(new Attachment("positionen.csv", System.Text.Encoding.UTF8.GetBytes("Artikelnummer;Menge\n" + rows)));
        var draft = new PartnerDraft(mail, configuration, new DocumentReader()) { Id = "NEU", CustomerNumber = "1" };
        var view = Check(configuration, new DocumentReader()).Check(mail, draft.ToProfile());

        var lines = draft.Status(view, null).Split(Environment.NewLine);

        lines.Length.ShouldBeLessThanOrEqualTo(8);
        lines.ShouldAllBe(l => l.Length <= 220);
    }

    private static Task<Configuration> LoadAsync() =>
        ConfigurationLoader.LoadAsync(Path.Combine(Samples, "config"), TestContext.Current.CancellationToken);

    private static OrderCheck Check(Configuration configuration, IDocumentReader documents) =>
        new(configuration, documents, new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue));

    private static InboundMail Mail(Attachment attachment) =>
        new("<test@neu.example.com>", "a@neu.example.com", "Bestellung", false, "", [attachment], default);

    private static PdfLine Row(int number, params (string Text, double Left)[] cells)
    {
        var top = number * 12.0;
        var segments = cells.Select(c =>
        {
            var left = c.Left;
            var words = c.Text.Split(' ').Select(w =>
            {
                var word = new PdfWord(left, left + (w.Length * 5), w);
                left = word.Right + 5;
                return word;
            }).ToList();
            return new PdfSegment(c.Left, words[^1].Right, c.Text) { Words = words };
        }).ToList();
        return new(number, 1, segments) { Place = new(top, top + 10, 600, 800) };
    }

    private sealed class FixedPdf(params PdfLine[] lines) : IDocumentReader
    {
        public IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content) => [];

        public IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content) => lines;

        public IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content) => [];
    }
}
