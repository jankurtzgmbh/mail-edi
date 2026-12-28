using System.Text;
using MailEdi.Application.Processing;
using MailEdi.Documents;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

/// <summary>Nothing is lost and nothing is sent twice when a delivery or a run breaks off.</summary>
public sealed class DeliveryTests : IDisposable
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-delivery-").FullName;

    [Fact]
    public async Task AFailedDeliveryCanBeRepeated()
    {
        var blocked = Path.Combine(_work, "blocked");
        await File.WriteAllTextAsync(blocked, "a file where the folder should be", TestContext.Current.CancellationToken);

        var first = await ProcessAsync(Sample(), Path.Combine(blocked, "import"), Path.Combine(blocked, "trial"));
        var second = await ProcessAsync(Sample());

        first.Status.ShouldBe(CaseStatus.Failed);
        second.Status.ShouldBe(CaseStatus.Delivered);
    }

    [Fact]
    public async Task AnUnconfirmedDeliveryIsNotRepeatedBlindly()
    {
        var first = await ProcessAsync(Sample());
        var record = Path.Combine(_work, "archive", first.CaseId, "case.json");
        var text = await File.ReadAllTextAsync(record, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(record, text.Replace("\"Delivered\"", "\"Delivering\"", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        var second = await ProcessAsync(Sample());

        second.Status.ShouldBe(CaseStatus.Review);
        second.Issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.DeliveryUnconfirmed, first.CaseId));
    }

    [Fact]
    public async Task ACaseFolderLeftByACrashDoesNotStopTheNextOrder()
    {
        Directory.CreateDirectory(Path.Combine(_work, "archive", "2026-01-01-MUSTER-0001"));

        (await ProcessAsync(Sample())).Status.ShouldBe(CaseStatus.Delivered);
    }

    [Fact]
    public async Task TheSameMailWithoutAnyIdentifierIsDeliveredOnce()
    {
        var mail = Sample()
            .Replace("Message-ID: <direct-order@muster.example.com>", "X-None: 1", StringComparison.Ordinal)
            .Replace("Bestellnummer: B-0001", "", StringComparison.Ordinal);

        var first = await ProcessAsync(mail);
        var second = await ProcessAsync(mail);

        first.Status.ShouldBe(CaseStatus.Delivered);
        second.Issues.ShouldContain(new Issue(IssueCode.DuplicateMail));
    }

    [Fact]
    public async Task ControlCharactersHoldTheOrder()
    {
        var result = await ProcessAsync(Sample().Replace("Erika Beispiel", "Erika\u000bBeispiel", StringComparison.Ordinal));

        result.Status.ShouldBe(CaseStatus.Review);
        result.Issues.ShouldContain(new Issue(IssueCode.UnreadableCharacters, OrderFields.Name));
    }

    [Fact]
    public async Task AMailWithoutSenderGetsACase()
    {
        var result = await ProcessAsync(Sample().Replace("From: ", "X-From: ", StringComparison.Ordinal));

        result.Status.ShouldBe(CaseStatus.NoProfile);
        File.Exists(Path.Combine(_work, "archive", result.CaseId, "mail.eml")).ShouldBeTrue();
    }

    [Fact]
    public void NotesNameFieldsInGerman()
    {
        SharedTexts.Issue(new(IssueCode.RequiredFieldEmpty, OrderFields.PostCode)).ShouldEndWith(": PLZ");
        SharedTexts.Issue(new(IssueCode.DefaultAssumed, "Country = DE")).ShouldEndWith(": Land = DE");
    }

    [Fact]
    public void TrialAndImportFolderMustDiffer() =>
        Should.Throw<ConfigurationException>(() => new FolderOrderDestination(_work, _work + Path.DirectorySeparatorChar));

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private static string Sample() => File.ReadAllText(Path.Combine(Samples, "mails", "direct-order.eml"));

    private async Task<ProcessingResult> ProcessAsync(string mail, string? import = null, string? trial = null)
    {
        var token = TestContext.Current.CancellationToken;
        var configuration = await ConfigurationLoader.LoadAsync(Path.Combine(Samples, "config"), token);
        var processor = new MailProcessor(
            new DocumentReader(),
            new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue),
            new FolderCaseArchive(Path.Combine(_work, "archive"), TimeProvider.System),
            new FolderOrderDestination(import ?? Path.Combine(_work, "import"), trial ?? Path.Combine(_work, "trial")));
        return await processor.ProcessAsync(new MimeMailParser().Parse(Encoding.UTF8.GetBytes(mail)), configuration, token);
    }
}
