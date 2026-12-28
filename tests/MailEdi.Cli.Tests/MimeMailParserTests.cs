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
