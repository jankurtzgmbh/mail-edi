using System.Text.RegularExpressions;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Reads order lines from the mail text by the line template of a profile, for example <c>{quantity} x {item}</c>.
/// A line that does not fit but carries an item number or a quantity is never passed over, and neither is a second
/// position within the free text of a line.
/// </summary>
public static class MailTextItemReader
{
    private const string Item = "{item}";
    private const string Quantity = "{quantity}";
    private const string Wildcard = "rest";

    // Pictures and signatures carry no order lines; every other attachment may.
    private static readonly string[] HarmlessTypes =
        [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".p7s", ".asc", ".sig", ".pgp"];
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>Whether a template names the item and the quantity exactly once.</summary>
    public static bool IsTemplate(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Split(Item).Length == 2 && template.Split(Quantity).Length == 2;
    }

    /// <remarks><paramref name="itemPattern"/> says what an item number looks like, to find one in a line that does not fit.</remarks>
    public static IReadOnlyList<OrderLine> Read(
        InboundMail mail,
        ItemSource source,
        string itemPattern,
        IReadOnlyCollection<string> labels,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(issues);

        // The template says nothing about a table in an attachment, so one must not be passed over.
        issues.AddRange(mail.Attachments
            .Where(a => !IsHarmless(a.FileName))
            .Select(a => new Issue(IssueCode.AttachmentNotRead, a.FileName)));

        var line = Expression(source.MailTextLine!);
        var positions = new PositionSigns(itemPattern);
        var texts = mail.TextBody.ReplaceLineEndings("\n").Split('\n');
        var lines = new List<OrderLine>();
        for (var i = 0; i < texts.Length; i++)
        {
            var text = texts[i].Trim();
            if (source.EndOfTable is { } end && text.StartsWith(end, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            var match = line.Match(text);
            var isLabel = labels.Any(l => text.StartsWith(l, StringComparison.OrdinalIgnoreCase));
            if (match.Success)
            {
                var count = TableReader.Quantity(match.Groups["quantity"].Value, issues);

                lines.Add(new(match.Groups["item"].Value, count, "mail text", i + 1));
                if (match.Groups[Wildcard].Captures.Any(c => positions.In(c.Value)))
                {
                    issues.Add(new(IssueCode.RowUnclear, text));
                }
            }
            else if (!isLabel && positions.In(text))
            {
                issues.Add(new(IssueCode.RowUnclear, text));
            }
        }

        return lines;
    }

    private static bool IsHarmless(string fileName) =>
        HarmlessTypes.Any(e => fileName.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // Blanks in the template stand for any blanks, between the two placeholders for at least one; a "*" stands for
    // any text. A placeholder never starts within a number.
    private static Regex Expression(string template)
    {
        const string NumberStart = @"(?!(?<=\d)\d)(?!(?<=\d[.,])\d)";
        var escaped = Regex.Escape(template.Trim());
        foreach (var (first, second) in new[] { (Item, Quantity), (Quantity, Item) })
        {
            escaped = Regex.Replace(
                escaped,
                $@"(?<={Regex.Escape(Regex.Escape(first))})(?:\\ )+(?={Regex.Escape(Regex.Escape(second))})",
                @"\s+",
                RegexOptions.CultureInvariant,
                Timeout);
        }

        var pattern = escaped
            .Replace(@"\ ", @"\s*", StringComparison.Ordinal)
            .Replace(@"\*", $"(?<{Wildcard}>.*)", StringComparison.Ordinal)
            .Replace(Regex.Escape(Item), NumberStart + @"(?<item>[^\s;,]+)", StringComparison.Ordinal)
            .Replace(Regex.Escape(Quantity), NumberStart + @"(?<quantity>\d+(?:[.,]\d+)?)", StringComparison.Ordinal);
        return new($"^{pattern}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
    }

    // What shows that a text names an order position: an item number or a quantity.
    private sealed class PositionSigns(string itemPattern)
    {
        private readonly Regex _within = new($@"(?<![\w])(?:{itemPattern})(?![\w])", RegexOptions.CultureInvariant, Timeout);

        // A pattern anchored with ^ and $ matches only a word on its own.
        private readonly Regex _whole = new($"^(?:{itemPattern})$", RegexOptions.CultureInvariant, Timeout);

        private readonly Regex _quantity = new(
            @"(?<![\w.,])\d+\s*(?:x|×|stk|stück|st\.|pcs)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
            Timeout);

        private readonly Regex _word = new(@"\w+(?:[-./]\w+)*", RegexOptions.CultureInvariant, Timeout);

        public bool In(string text) =>
            _quantity.IsMatch(text)
            || _within.IsMatch(text)
            || _word.Matches(text).Any(w => _whole.IsMatch(w.Value));
    }
}
