using System.IO.Compression;
using System.Reflection;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Delivery.WebDav;
using MailEdi.Mail.Graph;
using MailEdi.Setup.Core;
using MailEdi.Setup.Resources;
using MailEdi.Storage.Files;

namespace MailEdi.Setup;

/// <summary>The steps behind the buttons; each returns what the administrator should read.</summary>
internal sealed class Setup
{
    private readonly WindowsMachine _machine = new(TimeProvider.System);

    public InstallPaths Paths { get; } = Installer.DefaultPaths(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

    private Installer Installer => new(_machine, Paths);

    public bool IsInstalled => File.Exists(Path.Combine(Paths.Configuration, "mailbox.json"));

    /// <summary>What an earlier installation was set to.</summary>
    public Task<ServiceSettings> InstalledSettingsAsync(CancellationToken cancellationToken) =>
        ServiceSettingsLoader.LoadAsync(Paths.Configuration, cancellationToken);

    public async Task<string> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var ran = _machine.ServiceRuns(Installer.ServiceName);
        var certificate = await Installer.InstallAsync(request, Unpack, cancellationToken);
        var file = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"MailEDI-{Environment.MachineName}.cer");
        await File.WriteAllBytesAsync(file, certificate.PublicPart, cancellationToken);
        var lines = new List<string>();
        if (ran && !certificate.Created)
        {
            Installer.Start();
            lines.Add(Messages.Get("Status_Updated"));
        }
        else
        {
            lines.Add(Messages.Get("Status_Installed"));
            lines.Add(Messages.Get(certificate.Created ? "Status_Certificate" : "Status_CertificateKept"));
            lines.Add(file);
            lines.Add(Messages.Get("Status_Next"));
        }

        return string.Join(Environment.NewLine + Environment.NewLine, lines);
    }

    public async Task<string> TestAsync(CancellationToken cancellationToken)
    {
        var settings = await MailboxSettingsLoader.LoadAsync(Paths.Configuration, cancellationToken);
        using var certificate = CertificateStore.Find(settings.CertificateThumbprint);
        using var client = new HttpClient();
        var mailbox = new GraphMailbox(client, settings, certificate, TimeProvider.System);
        var waiting = await MailboxProcessor.WaitingAsync(mailbox, settings, cancellationToken);
        var result = $"{Messages.Get("Status_Connected")} {waiting.Count}";
        var service = await InstalledSettingsAsync(cancellationToken);
        if (!ServiceSettings.IsWebAddress(service.Import))
        {
            return result;
        }

        // Only asks for the folder: nothing is written into a folder the ERP system imports from.
        using var erpCertificate = CertificateStore.Find(service.ImportCertificate!);
        using var erp = WebDavConnection.Open(erpCertificate);
        await WebDavConnection.CheckAsync(erp, new Uri(service.Import), cancellationToken);
        return result + Environment.NewLine + Messages.Get("Status_Erp");
    }

    public string Start()
    {
        Installer.Start();
        return Messages.Get("Status_Started");
    }

    public string Remove()
    {
        Installer.Remove();
        return Messages.Get("Status_Removed");
    }

    /// <summary>Writes the licence texts of everything in this file into a folder and returns it.</summary>
    public static string ExtractLicences()
    {
        var folder = Directory.CreateTempSubdirectory("MailEDI-licences-").FullName;
        using var package = new ZipArchive(Package());
        foreach (var entry in package.Entries.Where(e => e.FullName.Replace('\\', '/').StartsWith("licenses/", StringComparison.Ordinal) && e.Name.Length > 0))
        {
            entry.ExtractToFile(Path.Combine(folder, entry.Name));
        }

        return folder;
    }

    private static Stream Package() =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream("service.zip")
        ?? throw new SetupException(Messages.Get("Error_NoPackage"));

    private static void Unpack(string folder)
    {
        using var package = Package();
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        ZipFile.ExtractToDirectory(package, folder);
    }
}
