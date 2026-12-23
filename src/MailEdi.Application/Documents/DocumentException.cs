namespace MailEdi.Application.Documents;

/// <summary>A PDF or Excel file cannot be read: damaged, protected by a password or not of that kind.</summary>
public sealed class DocumentException : Exception
{
    public DocumentException()
    {
    }

    public DocumentException(string message)
        : base(message)
    {
    }

    public DocumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
