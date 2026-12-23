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
        var sender = mime.From.Mailboxes.FirstOrDefault()?.Address
            ?? throw new FormatException("The message has no sender.");
        var subject = mime.Subject?.Trim() ?? "";
        var isReply = !string.IsNullOrEmpty(mime.InReplyTo)
            || mime.References.Count > 0
            || ReplyPrefixes.Any(p => subject.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        var attachments = mime.Attachments.OfType<MimePart>().Select(Read).ToList();
        return new(mime.MessageId ?? "", sender, subject, isReply, mime.TextBody ?? "", attachments, message);
    }

    private static Attachment Read(MimePart part)
    {
        using var content = new MemoryStream();
        part.Content?.DecodeTo(content);
        return new(part.FileName ?? "", content.ToArray());
    }
}
