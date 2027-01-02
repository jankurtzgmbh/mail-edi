using System.Reflection;
using NetArchTest.Rules;
using Shouldly;
using Xunit;

namespace MailEdi.Architecture.Tests;

/// <summary>Enforces the dependency direction of the layers (ADR 0001).</summary>
public sealed class LayerRulesTests
{
    private static readonly Assembly Domain = MailEdi.Domain.AssemblyReference.Assembly;
    private static readonly Assembly Application = MailEdi.Application.AssemblyReference.Assembly;

    private static readonly string[] Inner = ["MailEdi.Application", "MailEdi.Domain"];

    public static TheoryData<Assembly, string[]> AllowedProjectReferences => new()
    {
        { Domain, [] },
        { Application, ["MailEdi.Domain"] },
        { MailEdi.Ai.AzureDecision.AssemblyReference.Assembly, Inner },
        { MailEdi.Mail.Graph.AssemblyReference.Assembly, Inner },
        { MailEdi.Mail.Mime.AssemblyReference.Assembly, Inner },
        { MailEdi.Documents.AssemblyReference.Assembly, Inner },
        { MailEdi.Export.Xml.AssemblyReference.Assembly, Inner },
        { MailEdi.Storage.Files.AssemblyReference.Assembly, Inner },
        { MailEdi.Texts.AssemblyReference.Assembly, Inner },
        { MailEdi.Delivery.WebDav.AssemblyReference.Assembly, Inner },
        { MailEdi.Setup.Core.AssemblyReference.Assembly, [.. Inner, "MailEdi.Storage.Files"] },
        { MailEdi.Desktop.Presentation.AssemblyReference.Assembly, [.. Inner, "MailEdi.Texts"] },
    };

    [Theory]
    [MemberData(nameof(AllowedProjectReferences))]
    public void AssemblyReferencesOnlyAllowedProjects(Assembly assembly, string[] allowed)
    {
        var referenced = assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("MailEdi.", StringComparison.Ordinal))
            .ToList();

        referenced.ShouldBeSubsetOf(allowed);
    }

    [Theory]
    [InlineData("System.IO.File")]
    [InlineData("System.IO.Directory")]
    [InlineData("System.Text.Json")]
    [InlineData("System.Xml")]
    [InlineData("System.Net")]
    [InlineData("MimeKit")]
    [InlineData("UglyToad")]
    [InlineData("ExcelDataReader")]
    public void DomainAndApplicationDoNotUseInfrastructure(string forbidden)
    {
        var result = Types.InAssemblies([Domain, Application]).ShouldNot().HaveDependencyOn(forbidden).GetResult();

        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
