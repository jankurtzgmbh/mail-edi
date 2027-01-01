using MailEdi.Application.Profiles;

namespace MailEdi.Setup.Core;

internal static class InstallRequestExtensions
{
    public static bool IsBelow(this InstallRequest request, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        string[] folders = ServiceSettings.IsWebAddress(request.Import) ? [request.Trial] : [request.Import, request.Trial];
        return folders.Any(chosen =>
            (Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen)) + Path.DirectorySeparatorChar)
                .StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }
}
