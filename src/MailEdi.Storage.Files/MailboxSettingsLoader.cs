using System.Text.Json;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Loads <c>mailbox.json</c> from the configuration folder.</summary>
public static class MailboxSettingsLoader
{
    public static async Task<MailboxSettings> LoadAsync(string root, CancellationToken cancellationToken)
    {
        var path = Path.Combine(root, "mailbox.json");
        MailboxSettings settings;
        try
        {
            await using var stream = File.OpenRead(path);
            settings = await JsonSerializer.DeserializeAsync<MailboxSettings>(stream, Json.Options, cancellationToken)
                ?? throw new ConfigurationException($"{path}: file is empty");
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException($"{path}: {exception.Message}", exception);
        }

        var tags = (settings.Tags ?? new MailboxTags()).All;
        var problem =
            !Guid.TryParse(settings.TenantId, out _) ? "tenantId is not a GUID"
            : !Guid.TryParse(settings.ClientId, out _) ? "clientId is not a GUID"
            : !settings.Address.Contains('@', StringComparison.Ordinal) ? "address is not a mail address"
            : settings.CertificateThumbprint.Length != 40 || !settings.CertificateThumbprint.All(char.IsAsciiHexDigit)
                ? "certificateThumbprint needs 40 hex digits"
            : tags.Any(string.IsNullOrWhiteSpace) ? "empty tag name"
            : tags.Distinct(StringComparer.OrdinalIgnoreCase).Count() != tags.Count ? "two tags with the same name"
            : null;
        return problem is null ? settings : throw new ConfigurationException($"{path}: {problem}");
    }
}
