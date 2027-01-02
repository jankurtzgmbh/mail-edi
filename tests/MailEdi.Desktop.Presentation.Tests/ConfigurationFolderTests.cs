using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

public sealed class ConfigurationFolderTests : IDisposable
{
    private readonly string _program = Directory.CreateTempSubdirectory("mailedi-app-").FullName;

    [Fact]
    public void AFolderConfigBesideTheProgramWinsOverTheRememberedOne()
    {
        var beside = WithConfiguration();

        ConfigurationFolder.AtStart(null, _program, "remembered").ShouldBe(beside);
    }

    [Fact]
    public void TheCommandLineWinsOverEverything()
    {
        WithConfiguration();

        ConfigurationFolder.AtStart("named", _program, "remembered").ShouldBe("named");
    }

    [Fact]
    public void WithoutAConfigurationBesideTheProgramTheRememberedFolderCounts()
    {
        Directory.CreateDirectory(Path.Combine(_program, "config"));

        ConfigurationFolder.AtStart(null, _program, "remembered").ShouldBe("remembered");
        ConfigurationFolder.AtStart(null, _program, null).ShouldBeNull();
    }

    public void Dispose() => Directory.Delete(_program, recursive: true);

    private string WithConfiguration()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_program, "config")).FullName;
        File.WriteAllText(Path.Combine(folder, "global.json"), "{}");
        return folder;
    }
}
