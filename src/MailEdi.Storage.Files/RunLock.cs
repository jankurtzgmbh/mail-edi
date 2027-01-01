namespace MailEdi.Storage.Files;

/// <summary>
/// Allows one run over the mailbox at a time for an archive, so that the service and a run started by hand do not
/// take up the same mail. The lock ends with the process, also after a crash.
/// </summary>
public static class RunLock
{
    /// <summary>Returns <see langword="null"/> while another run holds the lock.</summary>
    public static IDisposable? TryAcquire(string archive)
    {
        Directory.CreateDirectory(archive);
        var path = Path.Combine(archive, ".run.lock");
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (File.Exists(path))
        {
            return null;
        }
    }
}
