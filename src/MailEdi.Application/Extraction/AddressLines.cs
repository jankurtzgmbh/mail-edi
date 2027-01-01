using System.Text.RegularExpressions;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// An address without labels: name, street, postcode with city and optionally the country. The name may take several
/// lines; any other shape, such as a second postcode above, is not guessed at.
/// </summary>
internal static class AddressLines
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex PostAndCity = new(
        @"^(?<post>(?:[A-Za-z]{1,3}\s*-\s*)?\d{4,6}(?:\s?[A-Z]{2}\b)?)\s+(?<city>\D.*)$", RegexOptions.CultureInvariant, Timeout);

    public static void Take(
        IReadOnlyList<(string Text, int Line)> block,
        AddressBlock address,
        string source,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        // Read from the bottom: an optional country, postcode with city, street, and above it the name.
        var hasCountry = block.Count > 0 && !PostAndCity.IsMatch(block[^1].Text);
        var postLine = block.Count - (hasCountry ? 2 : 1);
        var postAndCity = postLine >= 2 ? PostAndCity.Match(block[postLine].Text) : Match.Empty;
        var post = postAndCity.Groups["post"].Value;

        // With several lines above, the one taken as the street needs a house number. Without a country line the
        // default of the partner applies, so the postcode must be one of that country.
        if (!postAndCity.Success
            || block.Take(postLine).Any(l => PostAndCity.IsMatch(l.Text))
            || (postLine > 2 && !block[postLine - 1].Text.Any(char.IsAsciiDigit))
            || (!hasCountry && !Regex.IsMatch(post, $"^(?:{address.PostCodePattern})$", RegexOptions.CultureInvariant, Timeout)))
        {
            issues.Add(new(IssueCode.AddressBlockUnclear, address.After));
            return;
        }

        void Merge(string field, string value, int line) =>
            FieldValues.Merge(field, [new ReadValue(value, source, line)], values, issues);
        // A name on several lines does not stand in the original as a whole: each line keeps its place.
        var name = block.Take(postLine - 1).Select(l => new ReadValue(l.Text, source, l.Line)).ToList();
        var whole = new ReadValue(string.Join('\n', name.Select(n => n.Value)), source, block[0].Line)
        {
            Parts = name.Count > 1 ? name : null,
        };
        FieldValues.Merge(OrderFields.Name, [whole], values, issues);
        Merge(OrderFields.Street, block[postLine - 1].Text, block[postLine - 1].Line);
        Merge(OrderFields.PostCode, post, block[postLine].Line);
        Merge(OrderFields.City, postAndCity.Groups["city"].Value, block[postLine].Line);
        if (hasCountry)
        {
            Merge(OrderFields.Country, block[^1].Text, block[^1].Line);
        }
    }
}
