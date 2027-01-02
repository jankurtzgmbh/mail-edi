namespace MailEdi.Desktop.Presentation;

/// <summary>Which configuration folder the administration app opens at its start.</summary>
public static class ConfigurationFolder
{
    private const string BesideTheProgram = "config";

    /// <summary>
    /// The folder named on the command line, else the folder <c>config</c> beside the program, else the one this user
    /// had open last. A <c>config</c> folder beside the program wins over the remembered one: whoever starts the app
    /// from a shared folder works with the profiles kept there, not with an older copy of their own.
    /// </summary>
    public static string? AtStart(string? argument, string programFolder, string? remembered)
    {
        if (argument is not null)
        {
            return argument;
        }

        var beside = Path.Combine(programFolder, BesideTheProgram);
        return File.Exists(Path.Combine(beside, "global.json")) ? beside : remembered;
    }
}
