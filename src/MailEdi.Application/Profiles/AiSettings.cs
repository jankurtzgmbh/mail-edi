namespace MailEdi.Application.Profiles;

/// <summary>
/// The decision model that reads freely written mails, from <c>ai.json</c>. The app registration of the mailbox signs
/// in at <paramref name="Endpoint"/>. An answer below <paramref name="MinProbability"/> counts as not known.
/// </summary>
public sealed record AiSettings(string Endpoint, string Deployment, double MinProbability = 0.9);
