using System.Text.Json;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Loads <c>service.json</c> from the configuration folder.</summary>
public static class ServiceSettingsLoader
{
    private const int MinutesPerDay = 24 * 60;

    /// <summary>Relative folders count from the configuration folder: a service starts in the system folder.</summary>
    public static async Task<ServiceSettings> LoadAsync(string root, CancellationToken cancellationToken)
    {
        var path = Path.Combine(root, "service.json");
        ServiceSettings settings;
        try
        {
            await using var stream = File.OpenRead(path);
            settings = await JsonSerializer.DeserializeAsync<ServiceSettings>(stream, Json.Options, cancellationToken)
                ?? throw new ConfigurationException($"{path}: file is empty");
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException($"{path}: {exception.Message}", exception);
        }

        var problem =
            new[] { settings.Archive, settings.Import, settings.Trial }.Any(string.IsNullOrWhiteSpace) ? "empty folder name"
            : settings.IntervalMinutes is < 1 or > MinutesPerDay ? $"intervalMinutes must be between 1 and {MinutesPerDay}"
            : null;
        if (problem is not null)
        {
            throw new ConfigurationException($"{path}: {problem}");
        }

        string Full(string folder) => Path.GetFullPath(folder, Path.GetFullPath(root));
        return settings with { Archive = Full(settings.Archive), Import = Full(settings.Import), Trial = Full(settings.Trial) };
    }
}
