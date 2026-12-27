using System.Text.Json;
using System.Text.Json.Serialization;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Adds a partner to the configuration folder. An existing partner is never overwritten.</summary>
public static class ProfileWriter
{
    private static readonly JsonSerializerOptions Options = new(Json.Options)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static async Task AddAsync(string root, PartnerProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var folder = Path.Combine(root, "partners", profile.Id);
        var path = Path.Combine(folder, "profile.json");

        // The same checks as for loading, so that a saved profile never stops the service from starting.
        ConfigurationLoader.Validate(profile, Path.GetFileName(folder), path);
        if (Directory.Exists(folder))
        {
            throw new ConfigurationException($"{folder}: the partner exists already");
        }

        // Written beside the folder of the partners and moved there: a partner folder is never seen half written.
        var temporary = Path.Combine(root, ".new-" + Path.GetRandomFileName());
        Directory.CreateDirectory(temporary);
        try
        {
            await File.WriteAllBytesAsync(
                Path.Combine(temporary, "profile.json"), JsonSerializer.SerializeToUtf8Bytes(profile, Options), cancellationToken);
            Directory.CreateDirectory(Path.Combine(root, "partners"));
            Directory.Move(temporary, folder);
        }
        finally
        {
            if (Directory.Exists(temporary))
            {
                Directory.Delete(temporary, recursive: true);
            }
        }
    }
}
