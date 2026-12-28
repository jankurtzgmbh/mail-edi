using System.Globalization;
using System.Text.RegularExpressions;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Reads order lines from the mail text by the line template of a profile, for example <c>{quantity} x {item}</c>.
/// A line that does not fit but carries something that looks like an item number is never passed over.
/// </summary>
public static class MailTextItemReader
{
    private const string Item = "{item}";
    private const string Quantity = "{quantity}";
    private static readonly string[] DocumentTypes = [".pdf", ".csv", ".txt", ".xlsx", ".xls", ".doc", ".docx"];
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
            .Where(a => IsDocument(a.FileName))
            .Select(a => new Issue(IssueCode.AttachmentNotRead, a.FileName)));

        var line = Expression(source.MailTextLine!);
        var itemNumber = new Regex($@"(?<![\w])(?:{itemPattern})(?![\w])", RegexOptions.CultureInvariant, Timeout);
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
            if (match.Success)
            {
                var quantity = match.Groups["quantity"].Value;
                int? count = int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;
                if (count is null)
                {
                    issues.Add(new(IssueCode.QuantityInvalid, quantity));
                }

                lines.Add(new(match.Groups["item"].Value, count, "mail text", i + 1));
            }
            else if (!labels.Any(l => text.StartsWith(l, StringComparison.OrdinalIgnoreCase)) && itemNumber.IsMatch(text))
            {
                issues.Add(new(IssueCode.RowUnclear, text));
            }
        }

        return lines;
    }

    private static bool IsDocument(string fileName) =>
        DocumentTypes.Any(e => fileName.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // Blanks in the template stand for any blanks; a "*" for any text.
    private static Regex Expression(string template)
    {
        var pattern = Regex.Escape(template.Trim())
            .Replace(@"\ ", @"\s*", StringComparison.Ordinal)
            .Replace(@"\*", ".*", StringComparison.Ordinal)
            .Replace(Regex.Escape(Item), @"(?<item>[^\s;,]+)", StringComparison.Ordinal)
            .Replace(Regex.Escape(Quantity), @"(?<quantity>\d+(?:[.,]\d+)?)", StringComparison.Ordinal);
        return new($"^{pattern}$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
    }
}
