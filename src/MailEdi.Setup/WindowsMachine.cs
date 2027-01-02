using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using MailEdi.Setup.Core;
using MailEdi.Setup.Resources;

namespace MailEdi.Setup;

/// <summary>The computer the setup runs on, reached through the tools of Windows.</summary>
internal sealed partial class WindowsMachine(TimeProvider time) : IMachine
{
    private const int Stopped = 1;
    private const int Running = 4;

    private static readonly string[] KeyFolders = ["Keys", "SystemKeys", Path.Combine("RSA", "MachineKeys")];

    public bool ServiceExists(string name) => State(name) is not null;

    public bool ServiceRuns(string name) => State(name) == Running;

    // A mapped drive belongs to the person who mapped it. The elevated setup may not even see it.
    public bool IsMappedDrive(string path) =>
        Path.GetPathRoot(path) is { Length: > 0 } root && !root.StartsWith(@"\\", StringComparison.Ordinal)
        && new DriveInfo(root).DriveType is DriveType.Network or DriveType.NoRootDirectory;

    public void StopService(string name)
    {
        if (State(name) is null or Stopped)
        {
            return;
        }

        // Windows reports a service as stopped while its process is still ending and holds the program files.
        using var running = ProcessOf(name);
        Start("sc.exe", "stop", name);
        var waited = Stopwatch.StartNew();
        // The service finishes the mail in work first.
        while (State(name) is not Stopped)
        {
            if (waited.Elapsed > TimeSpan.FromMinutes(4))
            {
                throw new SetupException(Messages.Get("Error_Stop"));
            }

            Thread.Sleep(500);
        }

        if (running?.WaitForExit(TimeSpan.FromMinutes(1)) == false)
        {
            throw new SetupException(Messages.Get("Error_Stop"));
        }
    }

    public void Run(string program, params string[] arguments)
    {
        var (exit, output) = Start(program, arguments);
        if (exit != 0)
        {
            throw new SetupException(
                $"{Messages.Get("Error_Command")} {program} {string.Join(' ', arguments)}{Environment.NewLine}{output}");
        }
    }

    public MachineCertificate EnsureCertificate(string? thumbprint)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        var now = time.GetLocalNow();
        foreach (var found in store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint ?? "", validOnly: false))
        {
            // One that ends soon is replaced, so that the upload happens now and not when the service stops working.
            if (found.HasPrivateKey && found.NotAfter > now.AddDays(60).LocalDateTime)
            {
                return Describe(found, created: false);
            }
        }

        var parameters = new CngKeyCreationParameters
        {
            Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider,
            KeyCreationOptions = CngKeyCreationOptions.MachineKey,
            ExportPolicy = CngExportPolicies.None,
            KeyUsage = CngKeyUsages.Signing,
            Parameters = { new CngProperty("Length", BitConverter.GetBytes(2048), CngPropertyOptions.None) },
        };
        using var key = CngKey.Create(CngAlgorithm.Rsa, "MailEDI-" + Guid.NewGuid(), parameters);
        using var rsa = new RSACng(key);
        var request = new CertificateRequest(
            "CN=MailEDI " + Environment.MachineName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(now.AddMinutes(-5), now.AddYears(2));
        store.Add(certificate);
        return Describe(certificate, created: true);
    }

    public void CheckCertificateFile(CertificateFile file)
    {
        var certificates = Load(file, X509KeyStorageFlags.EphemeralKeySet);
        try
        {
            WithKey(certificates);
        }
        finally
        {
            Release(certificates);
        }
    }

    public MachineCertificate ImportCertificate(CertificateFile file)
    {
        // Without "Exportable" the key cannot be taken out of the computer again.
        var certificates = Load(file, X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.PersistKeySet);
        try
        {
            var own = WithKey(certificates);
            using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            store.Add(own);

            // Certificates between this one and its root are kept to be sent along; nothing is added to the trusted roots.
            using var between = new X509Store(StoreName.CertificateAuthority, StoreLocation.LocalMachine);
            between.Open(OpenFlags.ReadWrite);
            foreach (var other in certificates.Where(c => !c.HasPrivateKey && c.Subject != c.Issuer))
            {
                between.Add(other);
            }

            return Describe(own, created: false);
        }
        finally
        {
            Release(certificates);
        }
    }

    public MachineCertificate? FindCertificate(string thumbprint)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false)
            .FirstOrDefault(c => c.HasPrivateKey);
        return found is null ? null : Describe(found, created: false);
    }

    private static X509Certificate2Collection Load(CertificateFile file, X509KeyStorageFlags flags)
    {
        try
        {
            return X509CertificateLoader.LoadPkcs12CollectionFromFile(file.Path, file.Password, flags);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new SetupException($"{file.Path}: {exception.Message}", exception);
        }
    }

    private static X509Certificate2 WithKey(X509Certificate2Collection certificates)
    {
        var own = certificates.FirstOrDefault(c => c.HasPrivateKey);
        using var key = own?.GetRSAPrivateKey();
        return key is null ? throw new SetupException(Messages.Get("Error_NoKey")) : own!;
    }

    private static void Release(X509Certificate2Collection certificates)
    {
        foreach (var certificate in certificates)
        {
            certificate.Dispose();
        }
    }

    private static MachineCertificate Describe(X509Certificate2 certificate, bool created)
    {
        using var rsa = certificate.GetRSAPrivateKey();
        var name = (rsa as RSACng)?.Key.UniqueName;
        var crypto = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Crypto");
        var file = KeyFolders
            .Select(folder => Path.Combine(crypto, folder, name ?? ""))
            .FirstOrDefault(File.Exists)
            ?? throw new SetupException(Messages.Get("Error_Key"));
        return new(certificate.Thumbprint, certificate.Export(X509ContentType.Cert), file, created);
    }

    private static int? State(string name)
    {
        var (exit, output) = Start("sc.exe", "query", name);
        var state = StateLine().Match(output);
        return exit == 0 && state.Success ? int.Parse(state.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static Process? ProcessOf(string name)
    {
        var id = ProcessLine().Match(Start("sc.exe", "queryex", name).Output);
        if (!id.Success || id.Groups[1].Value == "0")
        {
            return null;
        }

        try
        {
            var process = Process.GetProcessById(int.Parse(id.Groups[1].Value, CultureInfo.InvariantCulture));
            // Opened now, so that it can still be waited for after the service has let go of it.
            _ = process.SafeHandle;
            return process;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static (int Exit, string Output) Start(string program, params string[] arguments)
    {
        // Windows tools are taken from the system folder only: the setup runs with administrator rights.
        var system = Environment.SystemDirectory;
        var path = program == "powershell.exe"
            ? Path.Combine(system, "WindowsPowerShell", "v1.0", program)
            : Path.Combine(system, program);
        var start = new ProcessStartInfo(path, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        var output = new System.Text.StringBuilder();
        process.OutputDataReceived += (_, line) => output.AppendLine(line.Data);
        process.ErrorDataReceived += (_, line) => output.AppendLine(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        return (process.ExitCode, output.ToString().Trim());
    }

    [GeneratedRegex(@"STATE\s*:\s*(\d+)")]
    private static partial Regex StateLine();

    [GeneratedRegex(@"PID\s*:\s*(\d+)")]
    private static partial Regex ProcessLine();
}
