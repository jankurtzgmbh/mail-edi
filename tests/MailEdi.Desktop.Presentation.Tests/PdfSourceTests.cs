using MailEdi.Application.Documents;
using Shouldly;
using Xunit;

namespace MailEdi.Desktop.Presentation.Tests;

public sealed class PdfSourceTests
{
    private static readonly PdfSource Source = new(
        ReadOnlyMemory<byte>.Empty,
        [
            Line(1, new(100, 120), "Ort:", "Beispielstadt"),
            Line(2, new(200, 212), "A-100", "Stuhl", "1"),
            new(3, 1, [Segment(0, "Ort: turned")]),
        ]);

    [Fact]
    public void AValueIsMarkedOverItsOwnWordsOnly()
    {
        var area = Source.Find(new(1, 1, "Beispielstadt")).ShouldNotBeNull();

        area.Left.ShouldBe(50);
        area.Right.ShouldBe(90);
        area.Top.ShouldBe(100);
    }

    [Fact]
    public void AWholeWordCountsBeforeAPartOfOne() =>
        Source.Find(new(1, 2, "1")).ShouldNotBeNull().Left.ShouldBe(100);

    [Theory]
    [InlineData(1, "Hamburg")]
    [InlineData(3, "turned")]
    [InlineData(9, "Ort:")]
    public void NothingIsMarkedWithoutAReliablePlace(int line, string value) =>
        Source.Find(new(1, line, value)).ShouldBeNull();

    [Fact]
    public void APointOnAPageGivesItsLineAndRunOfText()
    {
        Source.At(1, 60, 110).ShouldBe((1, 1));
        Source.At(1, 45, 110).ShouldBeNull();
        Source.At(2, 60, 110).ShouldBeNull();
    }

    private static PdfLine Line(int number, (double Top, double Bottom) at, params string[] words) =>
        new(number, 1, words.Select((word, index) => Segment(index, word)).ToList())
        {
            Place = new(at.Top, at.Bottom, 595, 842),
        };

    private static PdfSegment Segment(int index, string text) => new(index * 50, (index * 50) + 40, text)
    {
        Words = [new(index * 50, (index * 50) + 40, text)],
    };
}
