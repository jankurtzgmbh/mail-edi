using System.Globalization;
using System.Text;

namespace MailEdi.Domain;

/// <summary>Levels the differences that must not decide a rule: case, blanks, punctuation, "str." and "straße";
/// punctuation between two numbers stays as it is, so "1-2" differs from "1/2".</summary>
public static class TextComparison
{
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lower = text.ToUpperInvariant()
            .Replace("STRASSE", "STR", StringComparison.Ordinal)
            .Replace("STRAẞE", "STR", StringComparison.Ordinal)
            .Replace("STRAßE", "STR", StringComparison.Ordinal);
        var result = new StringBuilder(lower.Length);
        char? punctuation = null;
        foreach (var c in lower)
        {
            if (!char.IsLetterOrDigit(c))
            {
                if (!char.IsWhiteSpace(c))
                {
                    // Every kind of dash is the same separator.
                    punctuation ??= char.GetUnicodeCategory(c) == UnicodeCategory.DashPunctuation ? '-' : c;
                }

                continue;
            }

            // Between two numbers punctuation carries meaning: house number "1-2" is not "12".
            if (punctuation is { } separator && result.Length > 0 && char.IsDigit(result[^1]) && char.IsDigit(c))
            {
                result.Append(separator);
            }

            result.Append(c);
            punctuation = null;
        }

        return result.ToString();
    }

    public static bool AreEqual(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
}
