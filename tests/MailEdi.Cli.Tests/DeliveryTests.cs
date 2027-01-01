using System.Text;
using MailEdi.Application.Ports;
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
    public async Task AnExportCopyThatCannotBeWrittenLeavesNothingUnconfirmed()
    {
        var archive = new FolderCaseArchive(Path.Combine(_work, "archive"), TimeProvider.System);

        var first = await ProcessAsync(Sample(), archive: new FullDisk(archive));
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
    public async Task AnOrderNumberInTheFirstRowOnlyIsDeliveredOnce()
    {
        // The second mail repeats the order with another message ID; only the first row names the number.
        var mail = Sample()
            .Replace("Bestellnummer: B-0001", "", StringComparison.Ordinal)
            .Replace("Artikelnummer;Bezeichnung;Menge", "Artikelnummer;Bezeichnung;Menge;Bestellung", StringComparison.Ordinal)
            .Replace("A-100;Stuhl;4", "A-100;Stuhl;4;B-4711", StringComparison.Ordinal);
        var again = mail.Replace("direct-order@", "again@", StringComparison.Ordinal);
        var configuration = Configured(p => p.Replace("\"fields\": {}", "\"fields\": { \"OrderNumber\": \"Bestellung\" }", StringComparison.Ordinal));

        var first = await ProcessAsync(mail, configuration: configuration);
        var second = await ProcessAsync(again, configuration: configuration);

        first.Status.ShouldBe(CaseStatus.Delivered);
        first.Issues.ShouldContain(new Issue(IssueCode.OrderNumberIncomplete, "B-4711"));
        second.Issues.ShouldContain(new Issue(IssueCode.DuplicateOrder, "B-4711"));
    }

    [Fact]
    public async Task ARenamedPartnerDoesNotDeliverTheSameMailAgain()
    {
        var renamed = Configured(p => p.Replace("\"id\": \"MUSTER\"", "\"id\": \"NEU\"", StringComparison.Ordinal), "NEU");

        var first = await ProcessAsync(Sample());
        var second = await ProcessAsync(Sample(), configuration: renamed);

        first.Status.ShouldBe(CaseStatus.Delivered);
        second.Status.ShouldBe(CaseStatus.Review);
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

    [Theory]
    [InlineData("link", "import")]
    [InlineData("link/orders", "import/orders")]
    public void ALinkToTheImportFolderIsNotATrialFolder(string trial, string import)
    {
        Directory.CreateDirectory(Path.Combine(_work, "import"));
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_work, "link"), Path.Combine(_work, "import"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Creating links needs a right this account does not have.");
        }

        Should.Throw<ConfigurationException>(
            () => new FolderOrderDestination(Path.Combine(_work, import), Path.Combine(_work, trial)));
    }

    // Links that lead to each other stand for any folder that cannot be checked, such as one without the right to.
    [Fact]
    public void AFolderThatCannotBeCheckedStopsWithItsNameAndTheReason()
    {
        var first = Path.Combine(_work, "first");
        var second = Path.Combine(_work, "second");
        try
        {
            Directory.CreateSymbolicLink(first, second);
            Directory.CreateSymbolicLink(second, first);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Creating links needs a right this account does not have.");
        }

        var error = Should.Throw<ConfigurationException>(() => new FolderOrderDestination(Path.Combine(_work, "import"), first));

        error.Message.ShouldContain(first);
        error.InnerException.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("missing/import")]
    [InlineData("file/import")]
    [InlineData("file/deeper/import")]
    public async Task AFolderThatIsNotThereYetIsNoConfigurationError(string import)
    {
        await File.WriteAllTextAsync(Path.Combine(_work, "file"), "in the way", TestContext.Current.CancellationToken);

        Should.NotThrow(() => new FolderOrderDestination(Path.Combine(_work, import), Path.Combine(_work, "trial")));
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private static string Sample() => File.ReadAllText(Path.Combine(Samples, "mails", "direct-order.eml"));

    // Everything works except writing the copy of the import file into the case folder.
    private sealed class FullDisk(ICaseArchive inner) : ICaseArchive
    {
        public Task<StoredCase> AddAsync(CaseRecord record, ReadOnlyMemory<byte> mail, CancellationToken cancellationToken) =>
            inner.AddAsync(record, mail, cancellationToken);

        public Task AddExportAsync(string caseId, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
            throw new IOException("disk full");

        public Task MarkDeliveredAsync(string caseId, CancellationToken cancellationToken) =>
            inner.MarkDeliveredAsync(caseId, cancellationToken);

        public Task MarkFailedAsync(string caseId, Issue reason, CancellationToken cancellationToken) =>
            inner.MarkFailedAsync(caseId, reason, cancellationToken);
    }

    // A copy of the sample configuration with only its partner MUSTER, changed.
    private string Configured(Func<string, string> change, string id = "MUSTER")
    {
        var folder = Path.Combine(_work, "config-" + id);
        Directory.CreateDirectory(Path.Combine(folder, "partners", id));
        File.Copy(Path.Combine(Samples, "config", "global.json"), Path.Combine(folder, "global.json"));
        var profile = File.ReadAllText(Path.Combine(Samples, "config", "partners", "MUSTER", "profile.json"));
        File.WriteAllText(Path.Combine(folder, "partners", id, "profile.json"), change(profile));
        return folder;
    }

    private async Task<ProcessingResult> ProcessAsync(string mail, string? import = null, string? trial = null, string? configuration = null, ICaseArchive? archive = null)
    {
        var token = TestContext.Current.CancellationToken;
        var loaded = await ConfigurationLoader.LoadAsync(configuration ?? Path.Combine(Samples, "config"), token);
        var processor = new MailProcessor(
            new DocumentReader(),
            new SalesOrderXmlExporter(loaded.ErpFormat, SharedTexts.Issue),
            archive ?? new FolderCaseArchive(Path.Combine(_work, "archive"), TimeProvider.System),
            new FolderOrderDestination(import ?? Path.Combine(_work, "import"), trial ?? Path.Combine(_work, "trial")));
        return await processor.ProcessAsync(new MimeMailParser().Parse(Encoding.UTF8.GetBytes(mail)), loaded, token);
    }
}
