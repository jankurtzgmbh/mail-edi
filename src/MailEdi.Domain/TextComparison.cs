using System.Text;

namespace MailEdi.Domain;

/// <summary>Levels the differences that must not decide a rule: case, blanks, punctuation, "str." and "straße".</summary>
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
        foreach (var c in lower.Where(char.IsLetterOrDigit))
        {
            result.Append(c);
        }

        return result.ToString();
    }

    public static bool AreEqual(string left, string right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
}
