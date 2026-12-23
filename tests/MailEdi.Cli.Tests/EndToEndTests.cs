using System.Xml.Linq;
using MailEdi.Cli.Commands;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class EndToEndTests : IDisposable
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    private static readonly XNamespace Erp = "urn:example:erp:sales-order";

    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-").FullName;

    [Theory]
    [InlineData("direct-order", "90010")]
    [InlineData("warehouse-order", "90500")]
    [InlineData("pdf-order", "90010")]
    public async Task SampleOrderBecomesAFileInTheTrialFolder(string mail, string deliveryNumber)
    {
        var (code, output) = await ProcessAsync(mail);

        code.ShouldBe(ExitCodes.Success, output);
        var file = Directory.GetFiles(Path.Combine(_work, "trial")).ShouldHaveSingleItem();
        Path.GetFileName(file).ShouldStartWith("MAILEDI_");
        XDocument.Load(file).Descendants(Erp + "deliveryCustomerData").ShouldHaveSingleItem()
            .Element(Erp + "CustomerPartner")!.Element(Erp + "number")!.Value.ShouldBe(deliveryNumber);
        Directory.Exists(Path.Combine(_work, "import")).ShouldBeFalse();
    }

    [Fact]
    public async Task PdfOrderCarriesItsLinesAndNoNote()
    {
        var (code, output) = await ProcessAsync("pdf-order");

        code.ShouldBe(ExitCodes.Success, output);
        output.ShouldNotContain("Hinweis:");
        var file = Directory.GetFiles(Path.Combine(_work, "trial")).ShouldHaveSingleItem();
        var xml = File.ReadAllText(file);
        xml.ShouldContain("A-100");
        xml.ShouldContain("A-200");
        xml.ShouldContain("Erika Beispiel");
    }

    [Fact]
    public async Task TheSameOrderIsNotDeliveredTwice()
    {
        await ProcessAsync("direct-order");

        var (code, output) = await ProcessAsync("direct-order");

        code.ShouldBe(ExitCodes.NeedsAttention);
        output.ShouldContain("B-0001 wurde schon verarbeitet");
        Directory.GetFiles(Path.Combine(_work, "trial")).Length.ShouldBe(1);
        Directory.GetDirectories(Path.Combine(_work, "archive")).Length.ShouldBe(2);
    }

    [Fact]
    public async Task ReplyIsAQueryAndGivesNoFile()
    {
        var (code, output) = await ProcessAsync("query");

        code.ShouldBe(ExitCodes.NeedsAttention);
        output.ShouldContain("Rückfrage");
        Directory.Exists(Path.Combine(_work, "trial")).ShouldBeFalse();
    }

    [Fact]
    public async Task SampleConfigurationIsValid()
    {
        using var output = new StringWriter();

        var code = await CommandLineApp.RunAsync(
            ["profiles", "validate", "--config", Path.Combine(Samples, "config")], output, output);

        code.ShouldBe(ExitCodes.Success, output.ToString());
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private async Task<(int Code, string Output)> ProcessAsync(string mail)
    {
        using var output = new StringWriter();
        var code = await CommandLineApp.RunAsync(
            [
                "mail", "process", Path.Combine(Samples, "mails", mail + ".eml"),
                "--config", Path.Combine(Samples, "config"),
                "--archive", Path.Combine(_work, "archive"),
                "--import", Path.Combine(_work, "import"),
                "--trial", Path.Combine(_work, "trial"),
            ],
            output,
            output);
        return (code, output.ToString());
    }
}
