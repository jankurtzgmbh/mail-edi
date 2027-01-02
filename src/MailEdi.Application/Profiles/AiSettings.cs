namespace MailEdi.Application.Profiles;

/// <summary>
/// The models for freely written mails, from <c>ai.json</c>: <paramref name="Reader"/> names the deployment of a text
/// model, <paramref name="Checker"/> the one of a decision model. The app registration of the mailbox signs in at
/// <paramref name="Endpoint"/>. A check below <paramref name="MinProbability"/> holds the order.
/// </summary>
public sealed record AiSettings(string Endpoint, string Reader, string Checker, double MinProbability = 0.9);
