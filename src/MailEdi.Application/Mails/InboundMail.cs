namespace MailEdi.Application.Mails;

/// <summary>One received mail. <paramref name="Original"/> is the unchanged message, as it goes into the archive.</summary>
public sealed record InboundMail(
    string MessageId,
    string Sender,
    string Subject,
    bool IsReply,
    string TextBody,
    IReadOnlyList<Attachment> Attachments,
    ReadOnlyMemory<byte> Original);
