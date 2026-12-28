using Shouldly;
using Xunit;

namespace MailEdi.Domain.Tests;

public sealed class AssignmentResolverTests
{
    private static readonly DeliveryRules Central = new(
        "DE",
        new[] { "DE", "AT", "ES" },
        "90010",
        "90020",
        "90030",
        [new("DE", "27498", "Helgoland"), new("ES", "35", "Canary Islands")]);

    private static readonly AssignmentRule Warehouse = new(
        "Lager",
        new Dictionary<string, string> { ["Name"] = "Muster Zentrallager", ["Street"] = "Lagerstraße 1" },
        "90500",
        OrderKind.Warehouse);

    [Theory]
    [InlineData("DE", "12345", "90010")]
    [InlineData("AT", "1010", "90020")]
    [InlineData("CH", "8000", "90030")]
    [InlineData("GB", "AB1 2CD", "90030")]
    public void DirectShipmentNumberDependsOnTheCountry(string country, string postCode, string expected)
    {
        var result = Resolve("Erika Beispiel", "Beispielweg 5", country, postCode);

        result.Assignment!.DeliveryNumber.ShouldBe(expected);
        result.Assignment.Kind.ShouldBe(OrderKind.DirectShipment);
    }

    [Theory]
    [InlineData("Lagerstraße 1")]
    [InlineData("LAGERSTR.  1")]
    [InlineData("Lagerstrasse 1")]
    public void WarehouseRuleIgnoresSpelling(string street)
    {
        var result = Resolve("muster zentrallager", street, "DE", "12345");

        result.Assignment!.DeliveryNumber.ShouldBe("90500");
        result.Assignment.Kind.ShouldBe(OrderKind.Warehouse);
    }

    [Theory]
    [InlineData("Muster Zentrallager", "Lagerstraße 2")]
    [InlineData("Erika Beispiel", "Lagerstraße 1")]
    public void PartlyMatchingRuleLeavesTheNumberOpen(string name, string street)
    {
        var result = Resolve(name, street, "DE", "12345");

        result.Assignment.DeliveryNumber.ShouldBeNull();
        result.Assignment.Kind.ShouldBeNull();
        result.Issue!.Code.ShouldBe(IssueCode.RuleOnlyPartlyMatches);
    }

    [Theory]
    [InlineData("DE", "27498")]
    [InlineData("ES", "35001")]
    public void SpecialTerritoryLeavesTheNumberOpen(string country, string postCode)
    {
        var result = Resolve("Erika Beispiel", "Beispielweg 5", country, postCode);

        result.Assignment.DeliveryNumber.ShouldBeNull();
        result.Issue!.Code.ShouldBe(IssueCode.SpecialTerritory);
    }

    [Theory]
    [InlineData("", "12345")]
    [InlineData("ES", "")]
    public void MissingCountryOrPostCodeGivesNoNumber(string country, string postCode) =>
        Resolve("Erika Beispiel", "Beispielweg 5", country, postCode).Assignment.DeliveryNumber.ShouldBeNull();

    [Fact]
    public void APostCodeThatStartsWithLettersGivesNoNumberWhereTerritoriesExist()
    {
        var result = Resolve("Erika Beispiel", "Beispielweg 5", "DE", "X-27498");

        result.Assignment.DeliveryNumber.ShouldBeNull();
        result.Issue!.Code.ShouldBe(IssueCode.PostCodeUnclear);
    }

    [Theory]
    [InlineData("Muster Zentrallager", "DE", IssueCode.RuleOnlyPartlyMatches)]
    [InlineData("Erika Beispiel", "DE", null)]
    public void TheCountryAloneDoesNotMatchARulePartly(string name, string country, IssueCode? expected)
    {
        var rule = new AssignmentRule(
            "Lager",
            new Dictionary<string, string> { ["Country"] = "DE", ["Name"] = "Muster Zentrallager", ["City"] = "Lagerstadt" },
            "90500",
            OrderKind.Warehouse);
        var values = new Dictionary<string, ReadValue> { ["Name"] = new(name, "test", 1), ["Country"] = new(country, "test", 2) };

        var result = AssignmentResolver.Resolve("10001", [rule], Central, values, new(name, "Weg 1", "12345", "Stadt", country));

        (result.Issue?.Code).ShouldBe(expected);
        (result.Assignment.DeliveryNumber is null).ShouldBe(expected is not null);
    }

    [Fact]
    public void ABlankInThePostCodeDoesNotHideASpecialTerritory() =>
        Resolve("Erika Beispiel", "Beispielweg 5", "DE", "27 498").Issue!.Code.ShouldBe(IssueCode.SpecialTerritory);

    [Theory]
    [InlineData("Testweg 1-2", "Testweg 1/2", false)]
    [InlineData("Testweg 1\u20132", "Testweg 1-2", true)]
    [InlineData("Testweg 1-2", "Testweg 12", false)]
    [InlineData("Testweg 1/2", "Testweg 12", false)]
    [InlineData("Testweg 1 - 2", "Testweg 1-2", true)]
    [InlineData("Testweg 12 a", "Testweg 12a", true)]
    [InlineData("Lager-Str. 1", "Lagerstraße 1", true)]
    public void HouseNumbersKeepTheirSeparator(string left, string right, bool equal) =>
        TextComparison.AreEqual(left, right).ShouldBe(equal);

    private static AssignmentResult Resolve(string name, string street, string country, string postCode)
    {
        var values = new Dictionary<string, ReadValue>
        {
            ["Name"] = new(name, "test", 1),
            ["Street"] = new(street, "test", 2),
        };
        var shipTo = new Address(name, street, postCode, "Beispielstadt", country);
        return AssignmentResolver.Resolve("10001", [Warehouse], Central, values, shipTo);
    }
}
