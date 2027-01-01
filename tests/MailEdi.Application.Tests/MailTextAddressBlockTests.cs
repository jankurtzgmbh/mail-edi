using MailEdi.Application.Extraction;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using Shouldly;
using Xunit;

namespace MailEdi.Application.Tests;

public sealed class MailTextAddressBlockTests
{
    private static readonly AddressBlock Address = new("Kontaktdaten:");

    [Theory]
    [InlineData("Hallo,\nKontaktdaten:\n\nErika Beispiel\nWeg 1\n12345 Stadt\n\nTel.:01\nerika@example.com")]
    [InlineData("Kontaktdaten:\nErika Beispiel, Weg 1, 12345 Stadt\nTel.:01")]
    [InlineData("Kontaktdaten:\nErika Beispiel\nWeg 1\n12345 Stadt\nerika@example.com")]
    public void ReadsTheLinesBelowTheAnchor(string text)
    {
        var (values, issues) = Read(text);

        issues.ShouldBeEmpty();
        values[OrderFields.Name].Value.ShouldBe("Erika Beispiel");
        values[OrderFields.Street].Value.ShouldBe("Weg 1");
        values[OrderFields.PostCode].Value.ShouldBe("12345");
        values[OrderFields.City].Value.ShouldBe("Stadt");
    }

    [Fact]
    public void ANameOnSeveralLinesKeepsThePlaceOfEach()
    {
        var values = new Dictionary<string, ReadValue>();

        MailTextReader.ReadAddressBlock(
            "Kontaktdaten:\nMuster GmbH\nErika Beispiel\nBeispielweg 5\n12345 Beispielstadt\n", Address, ["Tel.:"], values, []);

        var name = values[OrderFields.Name];
        name.Value.ShouldBe("Muster GmbH\nErika Beispiel");
        name.Parts.ShouldNotBeNull().Select(p => (p.Value, p.Line)).ShouldBe([("Muster GmbH", 2), ("Erika Beispiel", 3)]);
    }

    [Fact]
    public void AFourthPartIsTheCountry()
    {
        var (values, _) = Read("Kontaktdaten:\nErika Beispiel, Weg 1, 1010 Wien, Österreich");

        values[OrderFields.Country].Value.ShouldBe("Österreich");
    }

    // A block is read as a whole: a line left off at its end could be the country.
    [Fact]
    public void ALongBlockKeepsItsCountry()
    {
        var (values, issues) = Read("Kontaktdaten:\nFirma\nAbteilung\nErika Beispiel\nWeg 8\n75012 Stadt\nFrankreich");

        issues.ShouldBeEmpty();
        values[OrderFields.Name].Value.ShouldBe("Firma\nAbteilung\nErika Beispiel");
        values[OrderFields.PostCode].Value.ShouldBe("75012");
        values[OrderFields.Country].Value.ShouldBe("Frankreich");
    }

    [Theory]
    // Longer than any address, and a second address below the first.
    [InlineData("Kontaktdaten:\nA\nB\nC\nD\nE\nF\nWeg 1\n12345 Stadt\nFrankreich")]
    [InlineData("Kontaktdaten:\nErika Beispiel\nWeg 1\n12345 Stadt\nViele Grüße\nWeg 9\n54321 Ort")]
    [InlineData("Erika Beispiel\nWeg 1\n12345 Stadt")]
    [InlineData("Kontaktdaten:\nFirma\nErika Beispiel\nWeg 1\nHinterhaus\n12345 Stadt")]
    [InlineData("Kontaktdaten:\nErika BeispielWeg 112345 StadtTel.:01")]
    [InlineData("Kontaktdaten:\nErika Beispiel\nWeg 1\n1010 Wien")]
    [InlineData("Kontaktdaten:\nErika Beispiel\nWeg 1\n12345 Stadt\nViele Grüße\nMax")]
    [InlineData("Kontaktdaten:\nKontaktdaten:\nErika Beispiel\nWeg 1\n12345 Stadt")]
    public void AnAddressThatCannotBeToldForSureIsNotTaken(string text)
    {
        var (values, issues) = Read(text);

        values.ShouldBeEmpty();
        issues.ShouldHaveSingleItem().ShouldBe(new Issue(IssueCode.AddressBlockUnclear, "Kontaktdaten:"));
    }

    private static (Dictionary<string, ReadValue> Values, List<Issue> Issues) Read(string text)
    {
        var values = new Dictionary<string, ReadValue>();
        var issues = new List<Issue>();
        MailTextReader.ReadAddressBlock(text, Address, ["Tel.:"], values, issues);
        return (values, issues);
    }
}
