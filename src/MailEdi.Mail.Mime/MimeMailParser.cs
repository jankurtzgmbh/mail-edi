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
        var attachments = mime.BodyParts.Where(IsFile).Select(Read).ToList();
        var text = mime.TextBody;
        if (string.IsNullOrWhiteSpace(text) && mime.HtmlBody is { } html)
        {
            text = HtmlText.Read(html);
        }

        return new(mime.MessageId ?? "", sender, subject, isReply, text ?? "", attachments, message);
    }

    // Some mail programs mark an attached order as shown inside the text ("inline"), so a file name or a type of
    // its own is enough. Pictures shown in the text, such as logos, are left out.
    private static bool IsFile(MimeEntity part) =>
        part.IsAttachment
        || (part is MimePart file && !file.ContentType.IsMimeType("image", "*")
            && (!string.IsNullOrEmpty(file.FileName) || file.ContentType.IsMimeType("application", "*")));

    private static Attachment Read(MimeEntity part)
    {
        using var content = new MemoryStream();
        if (part is MimePart file)
        {
            file.Content?.DecodeTo(content);
        }
        else if (part is MessagePart attached)
        {
            attached.Message?.WriteTo(content);
        }

        return new(Name(part), content.ToArray());
    }

    // A part without a name is named after its type, so that readers and checks see what it is.
    private static string Name(MimeEntity part)
    {
        var name = part.ContentDisposition?.FileName ?? part.ContentType.Name;
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        if (part is MessagePart)
        {
            return "unnamed.eml";
        }

        return MimeTypes.TryGetExtension(part.ContentType.MimeType, out var extension) ? "unnamed" + extension : "unnamed";
    }
}
