namespace MailEdi.Application.Profiles;

/// <summary>The element of the order date.</summary>
public enum OrderDateElement
{
    /// <summary>A point in time, at midnight UTC of the order date.</summary>
    Timestamp,

    /// <summary>The date alone.</summary>
    Value,
}
