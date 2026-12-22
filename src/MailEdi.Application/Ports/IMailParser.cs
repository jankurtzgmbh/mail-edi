using MailEdi.Application.Mails;

namespace MailEdi.Application.Ports;

public interface IMailParser
{
    InboundMail Parse(ReadOnlyMemory<byte> message);
}
