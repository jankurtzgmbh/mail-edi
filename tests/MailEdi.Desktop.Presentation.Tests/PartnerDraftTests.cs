using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

public sealed class PartnerDraftTests : IDisposable
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    private readonly string _root = Directory.CreateTempSubdirectory("mailedi-").FullName;

    [Fact]
    public async Task APartnerIsSetUpByClickingTheLinesOfAPdfAndSavedAsADraft()
    {
        var (mail, configuration) = await LoadAsync("pdf-order");
        var draft = new PartnerDraft(mail, configuration, new DocumentReader()) { Sender = "neu@neu.example.com" };
        var check = Check(configuration);
        draft.Pattern.ShouldBe("lieferauftrag.pdf");
        draft.ItemColumn.ShouldBe("Artikelnummer");
        draft.QuantityColumn.ShouldBe("Menge");
        draft.Id = "NEU";
        draft.CustomerNumber = "10003";
        draft.EndOfTable = "Gesamt";

        var view = check.Check(mail, draft.ToProfile());
        var line = view.Sources[1].Lines.Single(l => l.Text.StartsWith("Bestellnummer:", StringComparison.Ordinal)).Number;
        draft.TakeLabel("OrderNumber", view, 1, line, 1).ShouldBeNull();
        view = check.Check(mail, draft.ToProfile());

        view.Fields.Single(f => f.Field == "OrderNumber").Value.ShouldBe("B-0100");
        draft.Problems(view).ShouldBeEmpty();

        Directory.CreateDirectory(Path.Combine(_root, "partners"));
        File.Copy(Path.Combine(Samples, "config", "global.json"), Path.Combine(_root, "global.json"));
        await ProfileWriter.AddAsync(_root, draft.ToProfile(), TestContext.Current.CancellationToken);
        var saved = (await ConfigurationLoader.LoadAsync(_root, TestContext.Current.CancellationToken)).Profiles.ShouldHaveSingleItem();
        saved.Stage.ShouldBe(ProfileStage.Draft);
        saved.Items.Labels.ShouldNotBeNull()["OrderNumber"].ShouldBe("Bestellnummer:");

        await Should.ThrowAsync<ConfigurationException>(
            () => ProfileWriter.AddAsync(_root, draft.ToProfile(), TestContext.Current.CancellationToken));
        Directory.GetDirectories(_root).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ALineOfTheMailTextGivesItsLabel()
    {
        var (mail, configuration) = await LoadAsync("direct-order");
        var draft = new PartnerDraft(mail, configuration, new DocumentReader());
        var view = Check(configuration).Check(mail, draft.ToProfile());
        var line = view.Sources[0].Lines.Single(l => l.Text.StartsWith("Ort:", StringComparison.Ordinal)).Number;

        draft.TakeLabel("City", view, 0, line, 0).ShouldBeNull();

        draft.Label("City").ShouldBe("Ort:");
        draft.IsInPdf("City").ShouldBeFalse();
        draft.TakeLabel("Name", view, 0, 1, 0).ShouldBe("Partner_NoColon");
        draft.TakeLabel("Name", view, 1, 1, 0).ShouldBe("Partner_WrongSource");
    }

    [Fact]
    public async Task AKnownSenderAndAKnownShortNameAreRefused()
    {
        var (mail, configuration) = await LoadAsync("direct-order");
        var draft = new PartnerDraft(mail, configuration, new DocumentReader()) { Id = "muster", CustomerNumber = "1" };

        var problems = draft.Problems(Check(configuration).Check(mail, draft.ToProfile()));

        problems.ShouldContain(p => p.Contains("schon vergeben", StringComparison.Ordinal));
        problems.ShouldContain(p => p.Contains("Partner MUSTER", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("bestellung_4711.csv", "bestellung_*.csv")]
    [InlineData("PO 2026-12-01.xlsx", "PO *.xlsx")]
    public async Task NumbersInAFileNameBecomeAWildcard(string name, string pattern)
    {
        var (_, configuration) = await LoadAsync("direct-order");
        var mail = new InboundMail("", "a@neu.example.com", "", false, "", [new(name, "x;y"u8.ToArray())], default);

        new PartnerDraft(mail, configuration, new DocumentReader()).Pattern.ShouldBe(pattern);
    }

    [Fact]
    public async Task ItemAndQuantityNeedColumnsOfTheirOwn()
    {
        var (_, configuration) = await LoadAsync("direct-order");
        var mail = new InboundMail("", "a@neu.example.com", "", false, "", [new("a.csv", "Artikelmenge;Artikelnummer\n3;499001"u8.ToArray())], default);
        var draft = new PartnerDraft(mail, configuration, new DocumentReader()) { Id = "NEU", CustomerNumber = "1" };

        draft.ItemColumn.ShouldBe("Artikelnummer");
        draft.QuantityColumn.ShouldBe("Artikelmenge");

        draft.QuantityColumn = "Artikelnummer";

        draft.Problems(Check(configuration).Check(mail, draft.ToProfile()))
            .ShouldContain(p => p.Contains("verschiedene Spalten", StringComparison.Ordinal));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static OrderCheck Check(Configuration configuration) =>
        new(configuration, new DocumentReader(), new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue));

    private static async Task<(InboundMail Mail, Configuration Configuration)> LoadAsync(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var configuration = await ConfigurationLoader.LoadAsync(Path.Combine(Samples, "config"), token);
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Samples, "mails", name + ".eml"), token);
        return (new MimeMailParser().Parse(bytes), configuration);
    }
}
