using System.Text;

namespace MailEdi.Desktop;

/// <summary>Remembers the configuration folder of this user.</summary>
internal sealed class DesktopSettings(string? file)
{
    public static DesktopSettings Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MailEDI", "config-folder.txt"));

    public string? ConfigurationFolder
    {
        get => file is not null && File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8).Trim() : null;
        set
        {
            if (file is null || value is null)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, value, Encoding.UTF8);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Forgetting the folder is no reason to stop working.
            }
        }
    }
}
