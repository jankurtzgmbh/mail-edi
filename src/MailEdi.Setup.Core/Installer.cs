using System.Text.Json;
using MailEdi.Application.Profiles;
using MailEdi.Setup.Core.Resources;
using MailEdi.Storage.Files;

namespace MailEdi.Setup.Core;

/// <summary>
/// Installs and updates the Windows service. The service is not started: the certificate of a new computer has to be
/// uploaded to the app registration first.
/// </summary>
public sealed class Installer(IMachine machine, InstallPaths paths)
{
    public const string ServiceName = "MailEDI";

    private const string ServiceAccount = @"NT SERVICE\" + ServiceName;

    private static readonly JsonSerializerOptions Written = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    // Well-known accounts by number: their names differ with the language of Windows.
    private const string Administrators = "*S-1-5-32-544";
    private const string System = "*S-1-5-18";

    /// <summary>Installs the program files that <paramref name="unpack"/> writes and returns the certificate to upload.</summary>
    public async Task<MachineCertificate> InstallAsync(
        InstallRequest request,
        Action<string> unpack,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(unpack);

        var source = request.ConfigurationSource;
        var current = string.IsNullOrWhiteSpace(source) ? paths.Configuration : source;

        // Everything that can be wrong with the choices is found before anything changes.
        var mailbox = await CheckAsync(request, current, cancellationToken);
        var web = ServiceSettings.IsWebAddress(request.Import);
        var erp = web && request.ImportCertificate is null ? await InstalledImportCertificateAsync(cancellationToken) : null;
        var folders = web ? new[] { request.Trial } : [request.Import, request.Trial];

        var exists = machine.ServiceExists(ServiceName);
        if (exists)
        {
            machine.StopService(ServiceName);
        }

        unpack(paths.Program);
        Directory.CreateDirectory(paths.Data);
        Directory.CreateDirectory(paths.Archive);
        foreach (var folder in folders)
        {
            Directory.CreateDirectory(folder);
        }

        // Only administrators and the service may read the orders, addresses and profiles kept here.
        Directory.CreateDirectory(paths.Configuration);
        machine.Run("icacls.exe", paths.Data, "/inheritance:r", "/grant:r",
            Administrators + ":(OI)(CI)F", System + ":(OI)(CI)F");

        if (!SameFolder(current, paths.Configuration))
        {
            Replace(current, paths.Configuration, withProfiles: request.Profiles is null);
        }

        var certificate = machine.EnsureCertificate(mailbox.CertificateThumbprint);
        MailboxFile.Write(Path.Combine(paths.Configuration, "mailbox.json"), certificate.Thumbprint, request.ReceivedSince ?? mailbox.ReceivedSince);
        if (web && request.ImportCertificate is { } file)
        {
            erp = machine.ImportCertificate(file);
        }

        WriteServiceSettings(request, erp?.Thumbprint);

        var command = $"\"{paths.Executable}\" --config \"{paths.Configuration}\"";
        if (exists)
        {
            // An account the administrator has set instead stays.
            machine.Run("sc.exe", "config", ServiceName, "binPath=", command);
        }
        else
        {
            machine.Run("sc.exe", "create", ServiceName, "binPath=", command, "obj=", ServiceAccount);
            machine.Run("sc.exe", "config", ServiceName, "start=", "demand");
            machine.Run("sc.exe", "description", ServiceName, Messages.Get("Description_Service"));
        }

        machine.Run("sc.exe", "failure", ServiceName, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/600000");
        machine.Run("powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            $"if (-not [System.Diagnostics.EventLog]::SourceExists('{ServiceName}')) {{ New-EventLog -LogName Application -Source '{ServiceName}' }}");

        // The account of the service exists only once the service is registered.
        machine.Run("icacls.exe", paths.Data, "/grant", ServiceAccount + ":(RX)");
        machine.Run("icacls.exe", paths.Configuration, "/grant", ServiceAccount + ":(OI)(CI)R");
        machine.Run("icacls.exe", paths.Archive, "/grant", ServiceAccount + ":(OI)(CI)M");
        foreach (var folder in folders.Where(f => !f.StartsWith(@"\\", StringComparison.Ordinal)))
        {
            machine.Run("icacls.exe", folder, "/grant", ServiceAccount + ":(OI)(CI)M");
        }

        // The rights on a network share are set on its server.
        if (request.Profiles is { } shared && !shared.StartsWith(@"\\", StringComparison.Ordinal))
        {
            machine.Run("icacls.exe", shared, "/grant", ServiceAccount + ":(OI)(CI)R");
        }

        machine.Run("icacls.exe", certificate.KeyFile, "/grant", ServiceAccount + ":R");
        if (erp is not null)
        {
            machine.Run("icacls.exe", erp.KeyFile, "/grant", ServiceAccount + ":R");
        }

        return certificate;
    }

    /// <summary>Starts the service, now and with every start of the computer.</summary>
    public void Start()
    {
        machine.Run("sc.exe", "config", ServiceName, "start=", "delayed-auto");
        if (!machine.ServiceRuns(ServiceName))
        {
            machine.Run("sc.exe", "start", ServiceName);
        }
    }

    /// <summary>Removes service and program. Configuration, archive and certificate stay.</summary>
    public void Remove()
    {
        if (machine.ServiceExists(ServiceName))
        {
            machine.StopService(ServiceName);
            machine.Run("sc.exe", "delete", ServiceName);
        }

        if (Directory.Exists(paths.Program))
        {
            Directory.Delete(paths.Program, recursive: true);
        }
    }

    /// <summary>The data folder below the folder for the data of all users.</summary>
    public static InstallPaths DefaultPaths(string programFiles, string programData) =>
        new(Path.Combine(programFiles, ServiceName), Path.Combine(programData, ServiceName));

    private async Task<MailboxSettings> CheckAsync(InstallRequest request, string configuration, CancellationToken cancellationToken)
    {
        var web = ServiceSettings.IsWebAddress(request.Import);
        if (web && !(Uri.TryCreate(request.Import, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps))
        {
            throw new SetupException(Messages.Get("Error_Https"));
        }

        if ((!web && !Path.IsPathFullyQualified(request.Import)) || !Path.IsPathFullyQualified(request.Trial))
        {
            throw new SetupException(Messages.Get("Error_FullPath"));
        }

        if (request.Profiles is { } profiles)
        {
            if (!Path.IsPathFullyQualified(profiles))
            {
                throw new SetupException(Messages.Get("Error_ProfilesPath"));
            }

            if (machine.IsMappedDrive(profiles))
            {
                throw new SetupException(Messages.Get("Error_MappedDrive"));
            }
        }

        if (request.IntervalMinutes is < 1 or > 1440)
        {
            throw new SetupException(Messages.Get("Error_Interval"));
        }

        if (request.IsBelow(paths.Program) || request.IsBelow(paths.Configuration) || request.IsBelow(paths.Archive))
        {
            throw new SetupException(Messages.Get("Error_Inside"));
        }

        try
        {
            if (!web)
            {
                // Rejects the same folder for both.
                _ = new FolderOrderDestination(request.Import, request.Trial);
            }
            else if (request.ImportCertificate is { } file)
            {
                machine.CheckCertificateFile(file);
            }
            else if (await InstalledImportCertificateAsync(cancellationToken) is null)
            {
                throw new SetupException(Messages.Get("Error_ImportCertificate"));
            }

            var loaded = await ConfigurationLoader.LoadAsync(request.Profiles ?? configuration, cancellationToken);
            if (loaded.BrokenProfiles is [var broken, ..])
            {
                throw new SetupException($"{Messages.Get("Error_Profile")} {broken.Id}: {broken.Problem}");
            }

            var mailbox = await MailboxSettingsLoader.LoadAsync(configuration, cancellationToken);
            _ = await AiSettingsLoader.LoadAsync(configuration, cancellationToken);
            var installed = Path.Combine(paths.Configuration, "mailbox.json");
            if (!File.Exists(installed))
            {
                return mailbox;
            }

            // Certificate and start date of this computer count, not those of the one the configuration comes from.
            var here = await MailboxSettingsLoader.LoadAsync(paths.Configuration, cancellationToken);
            return mailbox with { CertificateThumbprint = here.CertificateThumbprint, ReceivedSince = here.ReceivedSince };
        }
        catch (ConfigurationException exception)
        {
            throw new SetupException(exception.Message, exception);
        }
    }

    // The certificate of an earlier installation with a web address, as long as its key is still there.
    private async Task<MachineCertificate?> InstalledImportCertificateAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(Path.Combine(paths.Configuration, "service.json")))
        {
            return null;
        }

        var installed = await ServiceSettingsLoader.LoadAsync(paths.Configuration, cancellationToken);
        return installed.ImportCertificate is { } thumbprint ? machine.FindCertificate(thumbprint) : null;
    }

    private void WriteServiceSettings(InstallRequest request, string? importCertificate)
    {
        var settings = new ServiceSettings(
            paths.Archive, request.Import, request.Trial, request.IntervalMinutes, importCertificate, request.Profiles);
        File.WriteAllText(Path.Combine(paths.Configuration, "service.json"), JsonSerializer.Serialize(settings, Written));
    }

    private static bool SameFolder(string first, string second) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
        StringComparison.OrdinalIgnoreCase);

    // Only the files MailEDI reads are taken over, and partners that are gone in the source do not stay.
    private static void Replace(string source, string target, bool withProfiles)
    {
        File.Copy(Path.Combine(source, "mailbox.json"), Path.Combine(target, "mailbox.json"), overwrite: true);

        // Without ai.json no mail goes to a model, so a file that is gone in the source must not stay.
        var model = Path.Combine(source, "ai.json");
        if (File.Exists(model))
        {
            File.Copy(model, Path.Combine(target, "ai.json"), overwrite: true);
        }
        else
        {
            File.Delete(Path.Combine(target, "ai.json"));
        }

        if (!withProfiles)
        {
            return;
        }

        File.Copy(Path.Combine(source, "global.json"), Path.Combine(target, "global.json"), overwrite: true);
        var partners = Path.Combine(target, "partners");
        if (Directory.Exists(partners))
        {
            Directory.Delete(partners, recursive: true);
        }

        var from = Path.Combine(source, "partners");
        foreach (var file in Directory.GetFiles(from, "*.json", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(partners, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }
}
