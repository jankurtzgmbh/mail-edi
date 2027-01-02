using MailEdi.Setup.Core;
using MailEdi.Storage.Files;
using Shouldly;
using Xunit;

namespace MailEdi.Setup.Tests;

public sealed class InstallerTests : IDisposable
{
    private static readonly DateTimeOffset Since = new(2027, 1, 10, 8, 0, 0, TimeSpan.FromHours(1));

    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-setup-").FullName;

    private readonly FakeMachine _machine = new();

    private InstallPaths Paths => Installer.DefaultPaths(Path.Combine(_work, "programs"), Path.Combine(_work, "data"));

    private static string Source => Path.Combine(AppContext.BaseDirectory, "samples", "config");

    [Fact]
    public async Task ANewInstallationTakesOverTheConfigurationWithTheCertificateOfThisComputer()
    {
        await InstallAsync(Request(Source));

        var token = TestContext.Current.CancellationToken;
        var mailbox = await MailboxSettingsLoader.LoadAsync(Paths.Configuration, token);
        mailbox.CertificateThumbprint.ShouldBe(FakeMachine.NewThumbprint);
        mailbox.ReceivedSince.ShouldBe(Since);
        mailbox.Address.ShouldBe("bestellungen@example.com");
        var service = await ServiceSettingsLoader.LoadAsync(Paths.Configuration, token);
        service.Archive.ShouldBe(Paths.Archive);
        service.Import.ShouldBe(Path.Combine(_work, "import"));
        service.IntervalMinutes.ShouldBe(10);
        (await ConfigurationLoader.LoadAsync(Paths.Configuration, token)).Profiles.ShouldNotBeEmpty();
        _machine.Commands.ShouldContain(c => c.StartsWith("sc.exe create MailEDI", StringComparison.Ordinal));
        _machine.Commands.ShouldContain("sc.exe config MailEDI start= demand");
        _machine.Commands.ShouldContain(@"icacls.exe key-file /grant NT SERVICE\MailEDI:R");
        _machine.Commands.ShouldNotContain(c => c.StartsWith("sc.exe start", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateStopsTheServiceAndKeepsConfigurationAndCertificate()
    {
        await InstallAsync(Request(Source));
        _machine.Commands.Clear();
        _machine.Exists = true;

        await InstallAsync(Request(null));

        _machine.Stopped.ShouldBeTrue();
        _machine.Asked.ShouldBe(FakeMachine.NewThumbprint);
        _machine.Commands.ShouldContain(c => c.StartsWith("sc.exe config MailEDI binPath=", StringComparison.Ordinal));
        _machine.Commands.ShouldNotContain("sc.exe config MailEDI start= demand");
    }

    [Fact]
    public async Task ImportingTheConfigurationAgainKeepsTheCertificateOfThisComputer()
    {
        await InstallAsync(Request(Source));

        await InstallAsync(Request(Source));

        _machine.Asked.ShouldBe(FakeMachine.NewThumbprint);
    }

    [Fact]
    public async Task WithoutAStartDateAnUpdateKeepsTheOneInUseAlsoWhenTheConfigurationIsImportedAgain()
    {
        await InstallAsync(Request(Source));

        await InstallAsync(Request(Source) with { ReceivedSince = null });

        var mailbox = await MailboxSettingsLoader.LoadAsync(Paths.Configuration, TestContext.Current.CancellationToken);
        mailbox.ReceivedSince.ShouldBe(Since);
    }

    [Fact]
    public async Task TheTrialFolderMayLieInTheDataFolder()
    {
        await InstallAsync(Request(Source) with { Trial = Path.Combine(Paths.Data, "trial") });

        Directory.Exists(Path.Combine(Paths.Data, "trial")).ShouldBeTrue();
    }

    [Fact]
    public async Task AWebAddressTakesItsCertificateIntoTheStoreAndKeepsItOnAnUpdate()
    {
        var request = Request(Source) with { Import = "https://erp.example.com/edi/in/" };
        await InstallAsync(request with { ImportCertificate = new("erp.pfx", "secret") });
        var token = TestContext.Current.CancellationToken;
        (await ServiceSettingsLoader.LoadAsync(Paths.Configuration, token)).ImportCertificate.ShouldBe(FakeMachine.ErpThumbprint);
        _machine.Commands.ShouldContain(@"icacls.exe erp-key-file /grant NT SERVICE\MailEDI:R");
        _machine.Commands.Clear();

        await InstallAsync(request);

        var settings = await ServiceSettingsLoader.LoadAsync(Paths.Configuration, token);
        settings.Import.ShouldBe("https://erp.example.com/edi/in/");
        settings.ImportCertificate.ShouldBe(FakeMachine.ErpThumbprint);
        _machine.Commands.ShouldContain(@"icacls.exe erp-key-file /grant NT SERVICE\MailEDI:R");
    }

    [Theory]
    [InlineData("http://erp.example.com/in/", true)]
    [InlineData("https://erp.example.com/in/", false)]
    public async Task AWebAddressNeedsHttpsAndACertificate(string address, bool certificate)
    {
        var request = Request(Source) with { Import = address, ImportCertificate = certificate ? new("erp.pfx", "x") : null };

        await Should.ThrowAsync<SetupException>(() => InstallAsync(request));

        _machine.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("same")]
    [InlineData("relative")]
    [InlineData("inside")]
    [InlineData("missing")]
    public async Task WrongChoicesChangeNothing(string mistake)
    {
        var request = mistake switch
        {
            "same" => Request(Source) with { Trial = Path.Combine(_work, "import") },
            "relative" => Request(Source) with { Import = "import" },
            "inside" => Request(Source) with { Import = Path.Combine(Paths.Archive, "import") },
            _ => Request(Path.Combine(_work, "nothing")),
        };

        await Should.ThrowAsync<SetupException>(() => InstallAsync(request));

        _machine.Commands.ShouldBeEmpty();
        _machine.Unpacked.ShouldBeFalse();
    }

    [Fact]
    public async Task ASharedProfilesFolderIsWrittenIntoTheSettingsAndThePartnersAreNotCopied()
    {
        var shared = SharedProfiles();

        await InstallAsync(Request(Source) with { Profiles = shared });

        var settings = await ServiceSettingsLoader.LoadAsync(Paths.Configuration, TestContext.Current.CancellationToken);
        settings.Profiles.ShouldBe(shared);
        Directory.Exists(Path.Combine(Paths.Configuration, "partners")).ShouldBeFalse();
        File.Exists(Path.Combine(Paths.Configuration, "mailbox.json")).ShouldBeTrue();
        _machine.Commands.ShouldContain($@"icacls.exe {shared} /grant NT SERVICE\MailEDI:(OI)(CI)R");
    }

    [Theory]
    [InlineData("relative")]
    [InlineData("missing")]
    [InlineData("mapped")]
    public async Task AWrongSharedProfilesFolderChangesNothing(string mistake)
    {
        var folder = mistake switch
        {
            "relative" => "profiles",
            "missing" => Path.Combine(_work, "nothing"),
            _ => SharedProfiles(),
        };
        _machine.NetworkDrive = mistake == "mapped";

        await Should.ThrowAsync<SetupException>(() => InstallAsync(Request(Source) with { Profiles = folder }));

        _machine.Commands.ShouldBeEmpty();
        _machine.Unpacked.ShouldBeFalse();
    }

    private string SharedProfiles()
    {
        var shared = Path.Combine(_work, "shared");
        foreach (var file in Directory.GetFiles(Source, "*.json", SearchOption.AllDirectories))
        {
            var target = Path.Combine(shared, Path.GetRelativePath(Source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return shared;
    }

    [Fact]
    public async Task StartingMakesTheServiceStartWithTheComputer()
    {
        await InstallAsync(Request(Source));
        _machine.Commands.Clear();

        new Installer(_machine, Paths).Start();

        _machine.Commands.ShouldBe(["sc.exe config MailEDI start= delayed-auto", "sc.exe start MailEDI"]);
    }

    [Fact]
    public async Task RemovingKeepsConfigurationAndArchive()
    {
        await InstallAsync(Request(Source));
        _machine.Exists = true;

        new Installer(_machine, Paths).Remove();

        _machine.Commands.ShouldContain("sc.exe delete MailEDI");
        Directory.Exists(Paths.Program).ShouldBeFalse();
        Directory.Exists(Paths.Configuration).ShouldBeTrue();
        Directory.Exists(Paths.Archive).ShouldBeTrue();
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private InstallRequest Request(string? source) =>
        new(source, Path.Combine(_work, "import"), Path.Combine(_work, "trial"), 10, Since);

    private Task<MachineCertificate> InstallAsync(InstallRequest request) =>
        new Installer(_machine, Paths).InstallAsync(
            request,
            folder =>
            {
                _machine.Unpacked = true;
                Directory.CreateDirectory(folder);
            },
            TestContext.Current.CancellationToken);

    private sealed class FakeMachine : IMachine
    {
        public const string NewThumbprint = "1111111111111111111111111111111111111111";

        public List<string> Commands { get; } = [];

        public bool Exists { get; set; }

        public bool Stopped { get; private set; }

        public bool Unpacked { get; set; }

        public string? Asked { get; private set; }

        public bool NetworkDrive { get; set; }

        public bool IsMappedDrive(string path) => NetworkDrive;

        public bool ServiceExists(string name) => Exists;

        public bool ServiceRuns(string name) => false;

        public void StopService(string name) => Stopped = true;

        public void Run(string program, params string[] arguments) => Commands.Add($"{program} {string.Join(' ', arguments)}");

        public const string ErpThumbprint = "2222222222222222222222222222222222222222";

        private static MachineCertificate Erp => new(ErpThumbprint, new byte[] { 2 }, "erp-key-file", false);

        public void CheckCertificateFile(CertificateFile file)
        {
        }

        public MachineCertificate ImportCertificate(CertificateFile file) => Erp;

        public MachineCertificate? FindCertificate(string thumbprint) => thumbprint == ErpThumbprint ? Erp : null;

        public MachineCertificate EnsureCertificate(string? thumbprint)
        {
            Asked = thumbprint;
            return new(NewThumbprint, new byte[] { 1 }, "key-file", thumbprint != NewThumbprint);
        }
    }
}
