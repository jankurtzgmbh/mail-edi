using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Storage.Files;

/// <summary>Delivery into a plain folder. The file appears under its final name only when it is complete.</summary>
public sealed class FolderOrderDestination(string importFolder, string trialFolder) : IOrderDestination
{
    public async Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken)
    {
        var folder = stage switch
        {
            ProfileStage.Active => importFolder,
            ProfileStage.Trial => trialFolder,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "A draft profile delivers nothing."),
        };
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, fileName);
        var temporary = target + ".tmp";
        await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        File.Move(temporary, target, overwrite: false);
    }
}
