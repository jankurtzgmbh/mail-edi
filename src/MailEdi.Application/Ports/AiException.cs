namespace MailEdi.Application.Ports;

/// <summary>The AI service cannot be reached or refuses a request.</summary>
public sealed class AiException : Exception
{
    public AiException()
    {
    }

    public AiException(string message)
        : base(message)
    {
    }

    public AiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
