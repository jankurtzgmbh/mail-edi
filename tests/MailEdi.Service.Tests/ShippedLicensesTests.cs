using System.Text.Json;
using Shouldly;
using Xunit;

namespace MailEdi.Service.Tests;

/// <summary>Every package that ships with the service is named with its version and licence.</summary>
public sealed class ShippedLicensesTests
{
    [Fact]
    public void EveryShippedPackageIsListed()
    {
        var licences = Path.Combine(AppContext.BaseDirectory, "licenses");
        var notices = File.ReadAllText(Path.Combine(licences, "THIRD-PARTY-NOTICES.md"));
        var shipped = notices[..notices.IndexOf("## Development", StringComparison.Ordinal)];
        var texts = File.ReadAllText(Path.Combine(licences, "MIT-LICENSES.txt"))
            + File.ReadAllText(Path.Combine(licences, "PDFPIG-NOTICES.txt"));
        using var locked = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "service.packages.lock.json")));
        var packages = locked.RootElement.GetProperty("dependencies").GetProperty("net10.0").EnumerateObject()
            .Where(p => p.Value.GetProperty("type").GetString() != "Project"
                // Used only while building.
                && p.Name != "Microsoft.CodeAnalysis.BannedApiAnalyzers")
            .Select(p => (p.Name, Version: p.Value.GetProperty("resolved").GetString()!))
            .ToList();

        packages.ShouldNotBeEmpty();
        var missing = packages
            .Where(p => !shipped.Contains($"| {p.Name} | {p.Version} |", StringComparison.Ordinal)
                || !texts.Contains(p.Name, StringComparison.Ordinal))
            .Select(p => $"{p.Name} {p.Version}");
        missing.ShouldBeEmpty();
    }
}
