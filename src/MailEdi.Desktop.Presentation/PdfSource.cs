using MailEdi.Application.Documents;

namespace MailEdi.Desktop.Presentation;

/// <summary>A rectangle on a page, in points from its upper left corner.</summary>
public sealed record PageArea(int Page, double Left, double Top, double Right, double Bottom, double PageWidth, double PageHeight);

/// <summary>A PDF attachment: the file to draw and the places of its lines.</summary>
public sealed class PdfSource(ReadOnlyMemory<byte> content, IReadOnlyList<PdfLine> lines)
{
    public ReadOnlyMemory<byte> Content { get; } = content;

    /// <summary>
    /// Where the value of <paramref name="place"/> stands: the words of its line that carry it. Null if the line has
    /// no reliable place or does not contain the value, so that nothing is marked in the wrong spot.
    /// </summary>
    public PageArea? Find(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);
        var line = lines.FirstOrDefault(l => l.Number == place.Line);
        if (line?.Place is not { } at || place.Value.Length == 0)
        {
            return null;
        }

        var words = line.Segments.SelectMany(s => s.Words).ToList();
        var text = string.Join(' ', words.Select(w => w.Text));
        var start = text.IndexOf(place.Value, StringComparison.Ordinal);

        // A quantity such as 1 also occurs inside other words: a whole word counts first.
        var whole = words.FindLastIndex(w => w.Text == place.Value);
        if (start < 0)
        {
            return null;
        }

        var end = start + place.Value.Length;
        var covered = whole >= 0 ? [words[whole]] : new List<PdfWord>();
        var position = 0;
        foreach (var word in whole >= 0 ? [] : words)
        {
            if (position < end && position + word.Text.Length > start)
            {
                covered.Add(word);
            }

            position += word.Text.Length + 1;
        }

        return new(line.Page, covered.Min(w => w.Left), at.Top, covered.Max(w => w.Right), at.Bottom, at.PageWidth, at.PageHeight);
    }
}
