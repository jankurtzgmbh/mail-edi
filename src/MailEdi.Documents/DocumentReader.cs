using System.Globalization;
using System.Text;
using ExcelDataReader;
using MailEdi.Application.Documents;
using MailEdi.Application.Ports;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MailEdi.Documents;

/// <summary>Reads PDF files with PdfPig and Excel files with ExcelDataReader.</summary>
public sealed class DocumentReader : IDocumentReader
{
    // A gap wider than this share of the font size separates two segments; a blank between words is about a quarter.
    private const double SegmentGap = 0.9;

    static DocumentReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content) => Guard(() =>
    {
        using var stream = new MemoryStream(content.ToArray(), writable: false);
        using var reader = ExcelReaderFactory.CreateReader(stream);
        var sheets = new List<Sheet>();
        do
        {
            if (reader.VisibleState is not (null or "visible"))
            {
                continue;
            }

            var rows = new List<TableRow>();
            for (var line = 1; reader.Read(); line++)
            {
                var cells = Enumerable.Range(0, reader.FieldCount).Select(i => Text(reader, i)).ToList();
                if (cells.Any(c => c.Length > 0))
                {
                    rows.Add(new(line, cells) { Hidden = reader.RowHeight == 0 });
                }
            }

            sheets.Add(new(reader.Name, rows));
        }
        while (reader.NextResult());

        return (IReadOnlyList<Sheet>)sheets;
    });

    public IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content) => Guard(() =>
    {
        using var document = PdfDocument.Open(content.ToArray());
        var lines = new List<PdfLine>();
        foreach (var page in document.GetPages())
        {
            foreach (var words in Lines(page))
            {
                lines.Add(new(lines.Count + 1, page.Number, Segments(words)) { Place = Place(page, words) });
            }
        }

        return (IReadOnlyList<PdfLine>)lines;
    });

    public IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content) => Guard(() =>
    {
        using var document = PdfDocument.Open(content.ToArray());
        return (IReadOnlyList<int>)document.GetPages()
            .Where(p => !p.GetWords().Any(w => !string.IsNullOrWhiteSpace(w.Text)) && p.GetImages().Any())
            .Select(p => p.Number)
            .ToList();
    });

    // Words on about the same baseline form a line; lines run from top to bottom.
    private static IEnumerable<List<Word>> Lines(Page page)
    {
        var words = page.GetWords()
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(Baseline);
        var line = new List<Word>();
        foreach (var word in words)
        {
            if (line.Count > 0 && Baseline(line[0]) - Baseline(word) > Size(word) / 2)
            {
                yield return line;
                line = [];
            }

            line.Add(word);
        }

        if (line.Count > 0)
        {
            yield return line;
        }
    }

    // Only for an upright page that is not cut: otherwise a mark could end up beside its value.
    private static PdfLinePlace? Place(Page page, List<Word> words)
    {
        var shown = page.CropBox.Bounds;
        return page.Rotation.Value != 0 || Math.Abs(shown.Left) > 0.5 || Math.Abs(shown.Bottom) > 0.5
            ? null
            : new(
                page.Height - words.Max(w => w.BoundingBox.Top),
                page.Height - words.Min(w => w.BoundingBox.Bottom),
                page.Width,
                page.Height);
    }

    private static List<PdfSegment> Segments(List<Word> words)
    {
        var segments = new List<PdfSegment>();
        foreach (var word in words.OrderBy(w => w.BoundingBox.Left))
        {
            var box = word.BoundingBox;
            if (segments.Count > 0 && box.Left - segments[^1].Right <= Size(word) * SegmentGap)
            {
                var last = segments[^1];
                segments[^1] = new(last.Left, box.Right, $"{last.Text} {word.Text}")
                {
                    Words = [.. last.Words, new(box.Left, box.Right, word.Text)],
                };
            }
            else
            {
                segments.Add(new(box.Left, box.Right, word.Text) { Words = [new(box.Left, box.Right, word.Text)] });
            }
        }

        return segments;
    }

    private static double Baseline(Word word) => word.Letters[0].StartBaseLine.Y;

    private static double Size(Word word) => word.Letters[0].PointSize;

    private static string Text(IExcelDataReader reader, int column) => reader.GetValue(column) switch
    {
        null => "",
        string text => text.Trim(),
        double number => Number(number, reader.GetNumberFormatString(column, CultureInfo.InvariantCulture)),
        DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        var other => Convert.ToString(other, CultureInfo.InvariantCulture)?.Trim() ?? "",
    };

    // A number format of zeros only, such as 000000, shows leading zeros that are part of an item number. The first
    // section of a format, up to a ";", applies to numbers that are not negative.
    private static string Number(double number, string? format)
    {
        var shown = format?.Split(';')[0];
        return shown is { Length: > 1 } && shown.All(c => c == '0') && number >= 0 && number == Math.Floor(number)
            ? number.ToString(shown, CultureInfo.InvariantCulture)
            : number.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
#pragma warning disable CA1031 // The libraries report damaged files with many different exception types.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            throw new DocumentException(exception.Message, exception);
        }
    }
}
