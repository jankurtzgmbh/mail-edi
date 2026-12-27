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
        while (tokenizer.ReadNextToken(out var token))
        {
            if (token is HtmlTagToken tag)
            {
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
            else if (hidden == 0 && token.Kind == HtmlTokenKind.Data && token is HtmlDataToken data)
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
}
