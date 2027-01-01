using System.Text;
using MimeKit.Text;

namespace MailEdi.Mail.Mime;

/// <summary>
/// The text of an HTML body, line by line as it is shown, so that "Label: value" lines are found in a mail without a
/// plain text part. A table row is one line.
/// </summary>
internal static class HtmlText
{
    public static string Read(string html)
    {
        var tokenizer = new HtmlTokenizer(new StringReader(html)) { DecodeCharacterReferences = true };
        var text = new StringBuilder();
        var hidden = 0;
        var open = new List<(HtmlTagId Id, string Name, bool Hides)>();
        while (tokenizer.ReadNextToken(out var token))
        {
            if (token is HtmlTagToken tag)
            {
                Track(open, tag);

                // </head> may be left out in HTML, so the body ends everything that is not shown.
                if (tag.Id == HtmlTagId.Body)
                {
                    hidden = 0;
                }
                else if (tag.Id is HtmlTagId.Style or HtmlTagId.Script or HtmlTagId.Head && !tag.IsEmptyElement)
                {
                    hidden = Math.Max(0, hidden + (tag.IsEndTag ? -1 : 1));
                }
                else if (tag.Id is HtmlTagId.Br or HtmlTagId.P or HtmlTagId.Div or HtmlTagId.TR or HtmlTagId.LI
                    or HtmlTagId.Table or HtmlTagId.H1 or HtmlTagId.H2 or HtmlTagId.H3 or HtmlTagId.H4)
                {
                    text.Append('\n');
                }
                else if (tag.Id is HtmlTagId.TD or HtmlTagId.TH)
                {
                    text.Append(' ');
                }
            }
            else if (hidden == 0 && !open.Any(e => e.Hides) && token.Kind == HtmlTokenKind.Data && token is HtmlDataToken data)
            {
                // Line breaks of the source are blanks on the screen.
                text.Append(data.Data.ReplaceLineEndings(" ").Replace('\u00a0', ' '));
            }
        }

        var lines = text.ToString().Split('\n')
            .Select(line => string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(line => line.Length > 0);
        return string.Join('\n', lines);
    }

    // The elements around the current text. An end tag also ends what was left open inside its element.
    private static void Track(List<(HtmlTagId Id, string Name, bool Hides)> open, HtmlTagToken tag)
    {
        if (tag.IsEndTag)
        {
            var start = open.FindLastIndex(e => string.Equals(e.Name, tag.Name, StringComparison.OrdinalIgnoreCase));
            if (start >= 0)
            {
                open.RemoveRange(start, open.Count - start);
            }

            return;
        }

        // A block also ends a paragraph left open.
        if (tag.Id is HtmlTagId.Div or HtmlTagId.Table or HtmlTagId.UL or HtmlTagId.OL or HtmlTagId.H1 or HtmlTagId.H2
            or HtmlTagId.H3 or HtmlTagId.H4 or HtmlTagId.H5 or HtmlTagId.H6 or HtmlTagId.BlockQuote or HtmlTagId.Pre
            or HtmlTagId.HR or HtmlTagId.Form)
        {
            var paragraph = open.FindLastIndex(e => e.Id == HtmlTagId.P);
            if (paragraph >= 0)
            {
                open.RemoveRange(paragraph, open.Count - paragraph);
            }
        }

        // A paragraph, list item, row or cell ends the one before it, whose end tag may be left out.
        if (tag.Id is HtmlTagId.P or HtmlTagId.LI or HtmlTagId.TR or HtmlTagId.TD or HtmlTagId.TH)
        {
            var before = open.FindLastIndex(e => e.Id == tag.Id);
            var container = open.FindLastIndex(e => e.Id is HtmlTagId.Table or HtmlTagId.UL or HtmlTagId.OL or HtmlTagId.Div);
            if (before > container)
            {
                open.RemoveRange(before, open.Count - before);
            }
        }

        if (!tag.IsEmptyElement && !HasNoContent(tag.Id))
        {
            open.Add((tag.Id, tag.Name, IsHidden(tag)));
        }
    }

    private static bool HasNoContent(HtmlTagId id) =>
        id is HtmlTagId.Area or HtmlTagId.Base or HtmlTagId.Br or HtmlTagId.Col or HtmlTagId.Embed or HtmlTagId.HR
            or HtmlTagId.Image or HtmlTagId.Input or HtmlTagId.Link or HtmlTagId.Meta or HtmlTagId.Source or HtmlTagId.Wbr;

    // Only what the element itself says; rules of a style sheet are not applied.
    private static bool IsHidden(HtmlTagToken tag) => tag.Attributes.Any(a =>
    {
        if (string.Equals(a.Name, "hidden", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var style = a.Id == HtmlAttributeId.Style
            ? string.Concat((a.Value ?? "").Where(c => !char.IsWhiteSpace(c)))
            : "";
        return style.Contains("display:none", StringComparison.OrdinalIgnoreCase)
            || style.Contains("visibility:hidden", StringComparison.OrdinalIgnoreCase);
    });
}
