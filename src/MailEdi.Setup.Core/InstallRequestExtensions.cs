namespace MailEdi.Setup.Core;

internal static class InstallRequestExtensions
{
    public static bool IsBelow(this InstallRequest request, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return new[] { request.Import, request.Trial }.Any(chosen =>
            (Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen)) + Path.DirectorySeparatorChar)
                .StartsWith(root, StringComparison.OrdinalIgnoreCase));
    }
}
