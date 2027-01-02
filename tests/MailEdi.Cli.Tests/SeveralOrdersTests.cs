using System.Text;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Domain;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

/// <summary>A partner who sends several orders in one mail, one file each.</summary>
public sealed class SeveralOrdersTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-orders-").FullName;

    [Fact]
    public async Task EveryFileIsAnOrderOfItsOwn()
    {
        var result = await ProcessAsync(Mail(Order("B-1", "A-100"), Order("B-2", "A-200")));

        result.Status.ShouldBe(CaseStatus.Delivered);
        result.Orders.Select(o => o.Status).ShouldBe([CaseStatus.Delivered, CaseStatus.Delivered]);
        var files = Delivered();
        files.Length.ShouldBe(2);
        files[0].ShouldContain("B-1");
        files[0].ShouldNotContain("A-200");
        files[1].ShouldContain("B-2");
    }

    [Fact]
    public async Task OneHeldOrderHoldsTheOthers()
    {
        var result = await ProcessAsync(Mail(Order("B-1", "A-100"), Order("B-2", "")));

        result.Status.ShouldBe(CaseStatus.Review);
        result.Orders.Count.ShouldBe(2);
        result.Issues.ShouldContain(new Issue(IssueCode.OtherOrderHeld));
        Delivered().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("B-1")]
    [InlineData("")]
    public async Task FilesWithoutAnOrderNumberOfTheirOwnHoldTheMail(string second)
    {
        var result = await ProcessAsync(Mail(Order("B-1", "A-100"), Order(second, "A-200")));

        result.Status.ShouldBe(CaseStatus.Review);
        result.Orders.ShouldBeEmpty();
        result.Issues.ShouldContain(new Issue(IssueCode.OrdersNotSeparable));
        Delivered().ShouldBeEmpty();
    }

    [Fact]
    public async Task AfterAFailedDeliveryOnlyTheMissingOrderIsSent()
    {
        var mail = Mail(Order("B-1", "A-100"), Order("B-2", "A-200"));

        var first = await ProcessAsync(mail, failFrom: 2);
        var second = await ProcessAsync(mail);

        first.Status.ShouldBe(CaseStatus.Failed);
        second.Status.ShouldBe(CaseStatus.Delivered);
        second.Orders.Select(o => o.Status).ShouldBe([CaseStatus.Delivered, CaseStatus.Delivered]);
        Delivered().Length.ShouldBe(2);
    }

    [Fact]
    public async Task TheSameMailAgainIsHeldAndSendsNothing()
    {
        var mail = Mail(Order("B-1", "A-100"), Order("B-2", "A-200"));

        await ProcessAsync(mail);
        var again = await ProcessAsync(mail);

        again.Status.ShouldBe(CaseStatus.Review);
        again.Issues.ShouldContain(new Issue(IssueCode.DuplicateOrder, "B-1"));
        Delivered().Length.ShouldBe(2);
    }

    [Fact]
    public async Task WithoutTheSettingTwoFittingFilesStillHoldTheMail()
    {
        var result = await ProcessAsync(Mail(Order("B-1", "A-100"), Order("B-2", "A-200")), oneOrderPerFile: false);

        result.Status.ShouldBe(CaseStatus.Review);
        result.Orders.ShouldBeEmpty();
        Delivered().ShouldBeEmpty();
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private static string Order(string number, string item) =>
        $"Artikelnummer;Menge;Bestellnummer\n{item};2;{number}\n";

    private static string Mail(params string[] files)
    {
        var mail = new StringBuilder("""
            From: bestellung@muster.example.com
            Message-ID: <two@muster.example.com>
            MIME-Version: 1.0
            Content-Type: multipart/mixed; boundary="part"

            --part
            Content-Type: text/plain; charset=utf-8

            Empfänger: Erika Beispiel
            Straße: Beispielweg 5
            PLZ: 12345
            Ort: Beispielstadt


            """);
        for (var i = 0; i < files.Length; i++)
        {
            mail.Append("--part\nContent-Type: text/csv; charset=utf-8\n")
                .Append(FormattableString.Invariant($"Content-Disposition: attachment; filename=\"positionen{i + 1}.csv\"\n\n"))
                .Append(files[i]);
        }

        return mail.Append("--part--\n").ToString();
    }

    private string[] Delivered()
    {
        var folder = Path.Combine(_work, "trial");
        return Directory.Exists(folder)
            ? [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(File.ReadAllText)]
            : [];
    }

    private async Task<ProcessingResult> ProcessAsync(string mail, int failFrom = int.MaxValue, bool oneOrderPerFile = true)
    {
        var token = TestContext.Current.CancellationToken;
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        var folder = Path.Combine(_work, "config");
        Directory.CreateDirectory(Path.Combine(folder, "partners", "MUSTER"));
        File.Copy(Path.Combine(samples, "global.json"), Path.Combine(folder, "global.json"), overwrite: true);
        var profile = File.ReadAllText(Path.Combine(samples, "partners", "MUSTER", "profile.json"))
            .Replace("\"OrderNumber\": \"Bestellnummer:\",", "", StringComparison.Ordinal)
            .Replace(
                "\"fields\": {}",
                $"\"fields\": {{ \"OrderNumber\": \"Bestellnummer\" }}, \"oneOrderPerFile\": {(oneOrderPerFile ? "true" : "false")}",
                StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, "partners", "MUSTER", "profile.json"), profile);

        var loaded = await ConfigurationLoader.LoadAsync(folder, token);
        var processor = new MailProcessor(
            new DocumentReader(),
            new SalesOrderXmlExporter(loaded.ErpFormat, SharedTexts.Issue),
            new FolderCaseArchive(Path.Combine(_work, "archive"), TimeProvider.System),
            new Failing(new FolderOrderDestination(Path.Combine(_work, "import"), Path.Combine(_work, "trial")), failFrom));
        return await processor.ProcessAsync(new MimeMailParser().Parse(Encoding.UTF8.GetBytes(mail)), loaded, token);
    }

    // Delivers until the delivery with this number, which certainly does not arrive.
    private sealed class Failing(IOrderDestination inner, int from) : IOrderDestination
    {
        private int _count;

        public Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken) =>
            ++_count >= from
                ? throw new DeliveryFailedException("unreachable")
                : inner.DeliverAsync(fileName, content, stage, cancellationToken);
    }
}
