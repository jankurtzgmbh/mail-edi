namespace MailEdi.Application.Ports;

/// <summary>One question about a mail with a fixed set of answers. <paramref name="Options"/> maps a key to what it means.</summary>
public sealed record AiQuestion(string Key, string Instructions, IReadOnlyDictionary<string, string> Options);

/// <summary>The option a model chose, and how probable the model holds it to be, from 0 to 1.</summary>
public sealed record AiAnswer(string Choice, double Probability);

/// <summary>
/// A model that only chooses among given options, so that it can never make up a value of an order.
/// Throws <see cref="AiException"/>.
/// </summary>
public interface IMailAi
{
    Task<IReadOnlyDictionary<string, AiAnswer>> ChooseAsync(
        string text, IReadOnlyList<AiQuestion> questions, CancellationToken cancellationToken);
}
