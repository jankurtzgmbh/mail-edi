using System.Text;

namespace MailEdi.Domain;

/// <summary>Levels the differences that must not decide a rule: case, blanks, punctuation, "str." and "straße";
/// punctuation between two numbers stays.</summary>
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
        var punctuated = false;
        foreach (var c in lower)
        {
            if (!char.IsLetterOrDigit(c))
            {
                punctuated |= !char.IsWhiteSpace(c);
                continue;
            }

            // Between two numbers punctuation carries meaning: house number "1-2" is not "12".
            if (punctuated && result.Length > 0 && char.IsDigit(result[^1]) && char.IsDigit(c))
            {
                result.Append('-');
            }

            result.Append(c);
            punctuated = false;
        }

        return result.ToString();
    }

    public static bool AreEqual(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
}
