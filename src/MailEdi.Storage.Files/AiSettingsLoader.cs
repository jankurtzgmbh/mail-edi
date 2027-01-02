using System.Text.Json;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Loads <c>ai.json</c> from the configuration folder. Without the file no mail is sent to a model.</summary>
public static class AiSettingsLoader
{
    // The sign-in token and the mails go to Azure only.
    private static readonly string[] Hosts = [".services.ai.azure.com", ".cognitiveservices.azure.com", ".openai.azure.com"];

    public static async Task<AiSettings?> LoadAsync(string root, CancellationToken cancellationToken)
    {
        var path = Path.Combine(root, "ai.json");
        if (!File.Exists(path))
        {
            return null;
        }

        AiSettings settings;
        try
        {
            await using var stream = File.OpenRead(path);
            settings = await JsonSerializer.DeserializeAsync<AiSettings>(stream, Json.Options, cancellationToken)
                ?? throw new ConfigurationException($"{path}: file is empty");
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException($"{path}: {exception.Message}", exception);
        }

        var problem =
            !Uri.TryCreate(settings.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps
                || !endpoint.IsDefaultPort || !Hosts.Any(h => endpoint.Host.EndsWith(h, StringComparison.OrdinalIgnoreCase))
                ? "endpoint is not the https address of an Azure AI resource"
            : string.IsNullOrWhiteSpace(settings.Reader) ? "empty reader deployment"
            : string.IsNullOrWhiteSpace(settings.Checker) ? "empty checker deployment"
            : settings.MinProbability is not (> 0.5 and <= 1) ? "minProbability needs a value above 0.5 and up to 1"
            : null;
        return problem is null ? settings : throw new ConfigurationException($"{path}: {problem}");
    }
}
