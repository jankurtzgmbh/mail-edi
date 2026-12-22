namespace MailEdi.Application.Mails;

public sealed record Attachment(string FileName, ReadOnlyMemory<byte> Content);
