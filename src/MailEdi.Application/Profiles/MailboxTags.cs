namespace MailEdi.Application.Profiles;

/// <summary>
/// The category names the service gives a mail (specification section 3.1). A mail with one of them is not
/// processed again; removing the category in the mail program lets the next run take it up.
/// </summary>
public sealed record MailboxTags(
    string Processed = "MailEDI verarbeitet",
    string Review = "MailEDI prüfen",
    string Query = "MailEDI Rückfrage",
    string NoProfile = "MailEDI ohne Profil",
    string Trial = "MailEDI Probebetrieb")
{
    public IReadOnlyList<string> All => [Processed, Review, Query, NoProfile, Trial];
}
