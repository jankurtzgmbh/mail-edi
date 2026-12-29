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
        // Two names of one network folder are not recognised; the same path written differently or a link is.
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

    // The folder a path leads to: links anywhere on the way are followed, also to folders not yet there.
    private static string Full(string folder)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var parent = Path.GetDirectoryName(path);
        if (parent is null)
        {
            return path;
        }

        var here = Path.Combine(Full(parent), Path.GetFileName(path));
        if (IsBelowAFile(here))
        {
            // Nothing can be there, so there is no link to follow; a delivery reports the failure.
            return here;
        }

        try
        {
            var target = new DirectoryInfo(here).ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? here : Full(target.FullName);
        }
        catch (Exception exception) when (exception is DirectoryNotFoundException or FileNotFoundException)
        {
            // Not there yet: the delivery creates it.
            return here;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It could be a link to the other folder, so it is not taken on trust.
            throw new ConfigurationException($"{here}: this folder cannot be checked: {exception.Message}", exception);
        }
    }

    private static bool IsBelowAFile(string path)
    {
        for (var above = Path.GetDirectoryName(path); above is not null; above = Path.GetDirectoryName(above))
        {
            if (File.Exists(above))
            {
                return true;
            }
        }

        return false;
    }
}
