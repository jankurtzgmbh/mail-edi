using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Ai.Azure;

/// <summary>A decision model in Microsoft Foundry, asked through its System One interface.</summary>
public sealed class DecisionModel(HttpClient client, AiSettings settings, Func<CancellationToken, Task<string>> token)
    : IMailAi
{
    private const string Service = "Azure decision model";

    public async Task<IReadOnlyDictionary<string, AiAnswer>> ChooseAsync(
        string text, IReadOnlyList<AiQuestion> questions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(questions);

        var body = new
        {
            model = settings.Checker,
            state = text,
            questions = questions.ToDictionary(
                q => q.Key,
                q => new { type = "choice", instructions = q.Instructions, criteria = q.Options }),
        };
        var address = new Uri(new Uri(settings.Endpoint), "/providers/microsoft/v1/systemone");
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await token(cancellationToken));

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // The answer of a refused request may repeat the mail, so it is not quoted into the log.
                throw new AiException($"{Service}: {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var answers = document.RootElement.TryGetProperty("answers", out var named) ? named : document.RootElement;

            // A question without an answer stays out and holds the order.
            var chosen = new Dictionary<string, AiAnswer>(StringComparer.Ordinal);
            foreach (var question in questions)
            {
                if (answers.TryGetProperty(question.Key, out var answer))
                {
                    var choice = answer.GetProperty("choice").GetString()!;
                    chosen[question.Key] = new(choice, answer.GetProperty("probabilities").GetProperty(choice).GetDouble());
                }
            }

            return chosen.Count > 0 ? chosen : throw new AiException($"{Service}: the answer holds no choice.");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or IOException or OperationCanceledException
                or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // A parser may quote what it could not read, so its message stays out.
            throw new AiException($"{Service}: no usable answer ({exception.GetType().Name})", exception);
        }
    }
}
