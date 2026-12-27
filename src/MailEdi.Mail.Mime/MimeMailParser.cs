using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MimeKit;

namespace MailEdi.Mail.Mime;

/// <summary>Reads a message in MIME format (.eml).</summary>
public sealed class MimeMailParser : IMailParser
{
    private static readonly string[] ReplyPrefixes = ["AW:", "RE:", "Antw:"];

    public InboundMail Parse(ReadOnlyMemory<byte> message)
    {
        using var stream = new MemoryStream(message.ToArray(), writable: false);
        using var mime = MimeMessage.Load(stream);
        // Without a sender no profile fits; the mail still gets its case in the archive.
        var sender = mime.From.Mailboxes.FirstOrDefault()?.Address ?? "";
        var subject = mime.Subject?.Trim() ?? "";
        var isReply = !string.IsNullOrEmpty(mime.InReplyTo)
            || mime.References.Count > 0
            || ReplyPrefixes.Any(p => subject.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        var attachments = mime.BodyParts.OfType<MimePart>().Where(IsFile).Select(Read).ToList();
        var text = mime.TextBody;
        if (string.IsNullOrWhiteSpace(text) && mime.HtmlBody is { } html)
        {
            text = HtmlText.Read(html);
        }

        return new(mime.MessageId ?? "", sender, subject, isReply, text ?? "", attachments, message);
    }

    // Some mail programs mark an attached order as shown inside the text ("inline"), so a file name is enough.
    // Pictures shown in the text, such as logos, are left out.
    private static bool IsFile(MimePart part) =>
        part.IsAttachment || (!string.IsNullOrEmpty(part.FileName) && !part.ContentType.IsMimeType("image", "*"));

    private static Attachment Read(MimePart part)
    {
        using var content = new MemoryStream();
        part.Content?.DecodeTo(content);
        return new(part.FileName ?? "", content.ToArray());
    }
}
