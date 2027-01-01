using System.Text;
using MailEdi.Mail.Mime;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class MimeMailParserTests
{
    private const string Head = "From: a@example.com\nSubject: Order\nMIME-Version: 1.0\n";

    [Fact]
    public void AnHtmlOnlyMailIsReadLineByLine()
    {
        var mail = Parse(Head + "Content-Type: text/html; charset=utf-8\n\n"
            + "<html><head><title>x</title><style>p { color: red }</style><body>\n"
            + "<p>Bestellnummer:\n B-1</p>Empf&auml;nger: Erika<br>\n"
            + "<table><tr><td>Stra&szlig;e:</td><td>Weg&nbsp;1</td></tr></table></body></html>\n");

        mail.TextBody.ShouldBe("Bestellnummer: B-1\nEmpfänger: Erika\nStraße: Weg 1");
    }

    [Theory]
    [InlineData("<div style=\"display:none\">Artikel 999999</div>")]
    [InlineData("<div style=\"COLOR: red; Display : none !important\"><div>x</div>Artikel 999999</div>")]
    [InlineData("<table><tr style=\"visibility:hidden\"><td>Artikel 999999</td></tr></table>")]
    [InlineData("<span hidden>Artikel 999999</span>")]
    // Left open: the end of the element around it ends it too.
    [InlineData("<div><p style=\"display:none\">Artikel 999999</div>")]
    [InlineData("<ul><li style=\"display:none\">Artikel 999999<li></ul>")]
    public void TextThatIsNotShownIsNotRead(string hidden)
    {
        var mail = Parse(Head + "Content-Type: text/html; charset=utf-8\n\n<body><p>vorher</p>" + hidden + "<p>nachher<br></p></body>\n");

        mail.TextBody.ShouldBe("vorher\nnachher");
    }

    [Theory]
    [InlineData("div")]
    [InlineData("table")]
    [InlineData("ul")]
    [InlineData("h2")]
    public void ABlockEndsAHiddenParagraphLeftOpen(string block)
    {
        var mail = Parse(Head + "Content-Type: text/html; charset=utf-8\n\n"
            + $"<body><div><p style=\"display:none\">versteckt<{block}>sichtbar</{block}></div></body>\n");

        mail.TextBody.ShouldBe("sichtbar");
    }

    [Fact]
    public void AHiddenElementWithoutContentHidesNothing()
    {
        var mail = Parse(Head + "Content-Type: text/html; charset=utf-8\n\n"
            + "<body><img style=\"display:none\" src=\"x\"><br hidden><div style=\"display: block\">sichtbar</div></body>\n");

        mail.TextBody.ShouldBe("sichtbar");
    }

    [Fact]
    public void AnInlineAttachmentIsSeenAndAnInlinePictureIsNot()
    {
        var mail = Parse(Head + "Content-Type: multipart/mixed; boundary=\"p\"\n\n"
            + "--p\nContent-Type: text/plain\n\nHello\n"
            + "--p\nContent-Type: text/csv\nContent-Disposition: inline; filename=\"order.csv\"\n\na;b\n"
            + "--p\nContent-Type: image/png\nContent-Disposition: inline; filename=\"logo.png\"\n\nx\n"
            + "--p--\n");

        mail.TextBody.Trim().ShouldBe("Hello");
        mail.Attachments.ShouldHaveSingleItem().FileName.ShouldBe("order.csv");
    }

    [Fact]
    public void AnAttachmentWithoutANameIsNamedByItsType()
    {
        var mail = Parse(Head + "Content-Type: multipart/mixed; boundary=\"p\"\n\n"
            + "--p\nContent-Type: text/plain\n\nHello\n"
            + "--p\nContent-Type: application/pdf\nContent-Disposition: attachment\n\nx\n"
            + "--p\nContent-Type: message/rfc822\nContent-Disposition: attachment\n\nSubject: Inner\n\ny\n"
            + "--p--\n");

        mail.Attachments.Select(a => a.FileName).ShouldBe(["unnamed.pdf", "unnamed.eml"]);
    }

    private static Application.Mails.InboundMail Parse(string message) =>
        new MimeMailParser().Parse(Encoding.UTF8.GetBytes(message));
}
