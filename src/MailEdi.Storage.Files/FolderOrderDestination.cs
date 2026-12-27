using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Delivery into a plain folder. The file appears under its final name only when it is complete.</summary>
public sealed class FolderOrderDestination : IOrderDestination
{
    private readonly string _importFolder;
    private readonly string _trialFolder;

    public FolderOrderDestination(string importFolder, string trialFolder)
    {
        // Two names of one network folder are not recognised; the same path written differently is.
        if (string.Equals(Full(importFolder), Full(trialFolder), StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationException("The import folder and the trial folder must be two different folders.");
        }

        _importFolder = importFolder;
        _trialFolder = trialFolder;
    }

    public async Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken)
    {
        var folder = stage switch
        {
            ProfileStage.Active => _importFolder,
            ProfileStage.Trial => _trialFolder,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "A draft profile delivers nothing."),
        };
        var target = Path.Combine(folder, fileName);
        var temporary = target + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing stands under the final name yet.
            throw new DeliveryFailedException(exception.Message, exception);
        }

        try
        {
            File.Move(temporary, target, overwrite: false);
        }
        catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && File.Exists(temporary))
        {
            // The temporary file is still there, so it was not moved.
            File.Delete(temporary);
            throw new DeliveryFailedException(exception.Message, exception);
        }
    }

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
