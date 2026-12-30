using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

/// <summary>Every third-party library next to the program is named with its licence.</summary>
public sealed class ShippedLicensesTests
{
    [Fact]
    public void EveryShippedLibraryIsListed()
    {
        var licences = Path.Combine(AppContext.BaseDirectory, "licenses");
        var notices = File.ReadAllText(Path.Combine(licences, "THIRD-PARTY-NOTICES.md"));
        var shipped = notices[..notices.IndexOf("## Development", StringComparison.Ordinal)];
        var texts = File.ReadAllText(Path.Combine(licences, "MIT-LICENSES.txt"))
            + File.ReadAllText(Path.Combine(licences, "PDFPIG-NOTICES.txt"));
        var libraries = typeof(MailEdi.Cli.AssemblyReference).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Concat(["MimeKit", "MimeKit.Core", "MimeKit.Cryptography", "BouncyCastle.Cryptography", "System.Security.Cryptography.Pkcs", "PdfPig", "ExcelDataReader"])
            .Where(n => !n.StartsWith("MailEdi.", StringComparison.Ordinal) && !IsFramework(n))
            .Distinct()
            .ToList();

        libraries.ShouldNotBeEmpty();
        foreach (var library in libraries)
        {
            shipped.ShouldContain($"| {library} |");
            texts.ShouldContain(library);
        }
    }

    private static bool IsFramework(string name) =>
        name is "System.Runtime" or "System.Console" or "System.Linq" or "System.Collections"
            or "System.Resources.ResourceManager" or "System.Memory" or "System.Net.Http" or "System.Security.Cryptography";
}
