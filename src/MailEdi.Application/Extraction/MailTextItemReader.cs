using System.IO.Enumeration;
using System.Text.RegularExpressions;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Reads order lines from the mail text, by the line template of a profile, for example <c>{quantity} x {item}</c>,
/// or by the labels of positions that take several lines. A line that does not fit but carries an item number or a quantity is never passed over, and neither is a second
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

    /// <remarks>
    /// <paramref name="itemPattern"/> says what an item number looks like, to find one in a line that does not fit.
    /// <paramref name="orderNumber"/> may look like one and stand in a heading.
    /// </remarks>
    public static IReadOnlyList<OrderLine> Read(
        InboundMail mail,
        ItemSource source,
        string itemPattern,
        IReadOnlyCollection<string> labels,
        string? orderNumber,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(issues);

        // The template says nothing about a table in an attachment, so one must not be passed over.
        issues.AddRange(Unread(mail, source));

        var texts = mail.TextBody.ReplaceLineEndings("\n").Split('\n');
        if (source.MailTextBlock is { } block)
        {
            return ReadBlocks(texts, block, source.EndOfTable, new PositionSigns(itemPattern), labels, orderNumber, issues);
        }

        return ReadLines(
            "mail text",
            texts.Select((text, index) => (text, index + 1)),
            source with { PdfLine = null },
            itemPattern,
            labels,
            null,
            issues);
    }

    /// <summary>The attachments of a mail with positions in its text that may hold positions themselves.</summary>
    internal static IEnumerable<Issue> Unread(InboundMail mail, ItemSource source) => mail.Attachments
        .Where(a => !IsHarmless(a.FileName) && !IsIgnored(a.FileName, source))
        .Select(a => new Issue(IssueCode.AttachmentNotRead, a.FileName));

    /// <summary>
    /// The order lines among the given lines, by the template of the profile for a line of the mail text or of a PDF.
    /// The order number may look like an item number and stand in a heading.
    /// </summary>
    internal static IReadOnlyList<OrderLine> ReadLines(
        string sourceName,
        IEnumerable<(string Text, int Number)> texts,
        ItemSource source,
        string itemPattern,
        IReadOnlyCollection<string> labels,
        string? orderNumber,
        List<Issue> issues)
    {
        var positions = new PositionSigns(itemPattern);
        var line = Expression((source.PdfLine ?? source.MailTextLine)!);
        var lines = new List<OrderLine>();
        var ended = false;
        foreach (var (raw, number) in texts)
        {
            var text = raw.Trim();
            ended |= source.EndOfTable is { } end && text.StartsWith(end, StringComparison.OrdinalIgnoreCase);
            var match = line.Match(text);
            if (ended)
            {
                // A signature may hold numbers, but a whole position below the end must not vanish.
                if (match.Success)
                {
                    issues.Add(new(IssueCode.RowAfterTableEnd, text));
                }

                continue;
            }

            var isLabel = labels.Any(l => text.StartsWith(l, StringComparison.OrdinalIgnoreCase));
            if (match.Success)
            {
                var count = TableReader.Quantity(match.Groups["quantity"].Value, issues);

                lines.Add(new(match.Groups["item"].Value, count, sourceName, number));
                if (match.Groups[Wildcard].Captures.Any(c => positions.In(c.Value)))
                {
                    issues.Add(new(IssueCode.RowUnclear, text));
                }
            }
            else if (!isLabel && positions.In(Without(text, orderNumber)))
            {
                issues.Add(new(IssueCode.RowUnclear, text));
            }
        }

        return lines;
    }

    // A position is one line for the item and one for the quantity, in the order the first position has them. Another
    // label of the order or a ruled line between them ends a position, so that two halves are never joined.
    private static List<OrderLine> ReadBlocks(
        string[] texts,
        MailTextBlock block,
        string? endOfTable,
        PositionSigns positions,
        IReadOnlyCollection<string> labels,
        string? orderNumber,
        List<Issue> issues)
    {
        var lines = new List<OrderLine>();
        (bool IsItem, string Value, string Text, int Number)? open = null;
        bool? itemFirst = null;
        var ended = false;

        void Unclear(string text) => issues.Add(new(IssueCode.RowUnclear, text));
        void Close()
        {
            if (open is { } half)
            {
                Unclear(half.Text);
                open = null;
            }
        }

        for (var i = 0; i < texts.Length; i++)
        {
            var text = texts[i].Trim();
            ended |= endOfTable is not null && text.StartsWith(endOfTable, StringComparison.OrdinalIgnoreCase);
            var isItem = Starts(text, block.Item);
            if (isItem || Starts(text, block.Quantity))
            {
                if (ended)
                {
                    issues.Add(new(IssueCode.RowAfterTableEnd, text));
                    continue;
                }

                var value = text[(isItem ? block.Item : block.Quantity).Length..].Trim();
                itemFirst ??= isItem;
                if (open is { } half && half.IsItem != isItem)
                {
                    var item = isItem ? value : half.Value;
                    var count = TableReader.Quantity(isItem ? half.Value : value, issues);
                    if (item.Length == 0 || item.Any(char.IsWhiteSpace))
                    {
                        Unclear(isItem ? text : half.Text);
                    }

                    var itemAt = isItem ? i + 1 : half.Number;
                    var quantityAt = isItem ? half.Number : i + 1;
                    lines.Add(new(item, count, "mail text", itemAt, QuantityLine: quantityAt));
                    open = null;
                }
                else
                {
                    Close();
                    if (isItem == itemFirst)
                    {
                        open = (isItem, value, text, i + 1);
                    }
                    else
                    {
                        Unclear(text);
                    }
                }
            }
            else if (ended)
            {
                continue;
            }
            else if (labels.Any(l => Starts(text, l)) || IsRule(text))
            {
                Close();
            }
            else if (block.Description is { } description && Starts(text, description)
                ? positions.NamesItem(Without(text, orderNumber))
                : positions.In(Without(text, orderNumber)))
            {
                Unclear(text);
            }
        }

        Close();
        return lines;
    }

    private static bool Starts(string text, string label) => text.StartsWith(label, StringComparison.OrdinalIgnoreCase);

    private static bool IsRule(string text) => text.Length >= 3 && text.All(c => c is '=' or '-' or '_' or '*');

    private static string Without(string text, string? orderNumber) => string.IsNullOrEmpty(orderNumber)
        ? text
        : Regex.Replace(text, $@"(?<!\w){Regex.Escape(orderNumber)}(?!\w)", " ", RegexOptions.CultureInvariant, Timeout);

    private static bool IsIgnored(string fileName, ItemSource source) =>
        source.IgnoredAttachments?.Any(p => FileSystemName.MatchesSimpleExpression(p, fileName)) == true;

    private static bool IsHarmless(string fileName) =>
        HarmlessTypes.Any(e => fileName.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // Blanks in the template stand for any blanks, between the two placeholders for at least one; a "*" stands for
    // any text. A placeholder never starts within a number, and behind a "*" never within a word.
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

        // The free text would otherwise take the front of a value, such as the letters of an item number.
        foreach (var placeholder in new[] { Item, Quantity })
        {
            var value = Regex.Escape(Regex.Escape(placeholder));
            escaped = Regex.Replace(
                escaped, $@"(?<={Regex.Escape(@"\*")})(?:\\ )+(?={value})", @"\s+", RegexOptions.CultureInvariant, Timeout);
            escaped = escaped.Replace(
                @"\*" + Regex.Escape(placeholder),
                @"\*(?<![\p{L}\p{N}])" + Regex.Escape(placeholder),
                StringComparison.Ordinal);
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

        public bool In(string text) => _quantity.IsMatch(text) || NamesItem(text);

        public bool NamesItem(string text) =>
            _within.IsMatch(text)
            || _word.Matches(text).Any(w => _whole.IsMatch(w.Value));
    }
}
