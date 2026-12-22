namespace MailEdi.Application.Processing;

public enum CaseStatus
{
    /// <summary>The delivery has begun and its end is not confirmed.</summary>
    Delivering,
    Delivered,
    Review,
    Query,
    NoProfile,
}
