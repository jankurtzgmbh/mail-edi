namespace MailEdi.Application.Ports;

/// <summary>The mailbox cannot be reached or refuses a request.</summary>
public sealed class MailboxException : Exception
{
    public MailboxException()
    {
    }

    public MailboxException(string message)
        : base(message)
    {
    }

    public MailboxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
