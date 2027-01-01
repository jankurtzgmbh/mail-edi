using System.Text.RegularExpressions;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// An address without labels: name, street, postcode with city and optionally the country. Any other shape is not
/// guessed at.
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
        var postAndCity = block.Count is 3 or 4 ? PostAndCity.Match(block[2].Text) : Match.Empty;
        var post = postAndCity.Groups["post"].Value;

        // Without a country line the default of the partner applies, so the postcode must be one of that country.
        if (!postAndCity.Success
            || (block.Count == 3 && !Regex.IsMatch(post, $"^(?:{address.PostCodePattern})$", RegexOptions.CultureInvariant, Timeout)))
        {
            issues.Add(new(IssueCode.AddressBlockUnclear, address.After));
            return;
        }

        void Merge(string field, string value, int line) =>
            FieldValues.Merge(field, [new ReadValue(value, source, line)], values, issues);
        Merge(OrderFields.Name, block[0].Text, block[0].Line);
        Merge(OrderFields.Street, block[1].Text, block[1].Line);
        Merge(OrderFields.PostCode, post, block[2].Line);
        Merge(OrderFields.City, postAndCity.Groups["city"].Value, block[2].Line);
        if (block.Count == 4)
        {
            Merge(OrderFields.Country, block[3].Text, block[3].Line);
        }
    }
}
