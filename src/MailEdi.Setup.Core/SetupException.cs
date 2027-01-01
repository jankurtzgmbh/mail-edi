namespace MailEdi.Setup.Core;

/// <summary>The installation cannot go on; the message is meant for the administrator.</summary>
public sealed class SetupException : Exception
{
    public SetupException()
    {
    }

    public SetupException(string message)
        : base(message)
    {
    }

    public SetupException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
