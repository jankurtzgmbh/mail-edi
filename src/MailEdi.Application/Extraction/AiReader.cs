using System.Globalization;
using System.Text.RegularExpressions;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Reads a freely written mail with a model that only chooses lines. Which numbers can be articles and quantities is
/// found here, and every value is taken from the mail itself. What the model cannot tell for sure holds the order.
/// </summary>
public static class AiReader
{
    private const string None = "none";
    private const string Source = "mail text";
    private const string AddressSource = "AI";

    // A longer mail is not asked about: the options of a question would no longer be told apart.
    private const int MostLines = 60;

    // A name may take this many lines above the street.
    private const int MostNameLines = 3;

    // Telephone and mail address of the recipient stand this close below the postcode.
    private const int ContactLines = 4;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex QuantitySign = New(@"(?<![\w.,])(\d+)\s*(?:x|×|stk\.?|stück|st\.|pcs)(?![\p{L}])");
    private static readonly Regex Commission = New(@"^(?:kommission|komm\.?|kom\.?)\s*:?\s+(?<value>.*?\p{L}.*?)\s*:?$");
    private static readonly Regex OrderNumber = New(
        @"^(?:bestell|auftrags)[\s-]*(?:nummer|nr\.?)\s*:?\s*(?<value>\S*\d\S*)$");
    private static readonly Regex Phone = New(@"^(?:tel\.?|telefon|mobil|handy)\s*:?\s*(?<value>[+\d][\d\s/()-]{5,})$");
    private static readonly Regex PhoneLine = New(@"^(?:tel|telefon|telefax|fax|mobil|handy)\b");
    private static readonly Regex MailAddress = New(@"^(?:e-?mail|mail)\s*:?\s*(?<value>\S+@\S+\.\p{L}+)$");

    private static readonly (string Field, string Instructions)[] LineQuestions =
    [
        (OrderFields.Name, "Which line is the first line of the name of the person or company the goods are to be delivered to? Not the sender of the mail, not the person greeted."),
        (OrderFields.Street, "Which line is the street and house number of the delivery address?"),
        (OrderFields.PostCode, "Which line is the postcode and city of the delivery address?"),
        (OrderFields.Country, "Which line is the country of the delivery address?"),
        (OrderFields.CommissionName, "Which line names the commission (Kommission, Kom) of this order?"),
        (OrderFields.OrderNumber, "Which line states the order number of the sender?"),
    ];

    /// <summary>The questions about a mail; empty if the mail is not asked about.</summary>
    public static IReadOnlyList<AiQuestion> Questions(string text, string itemPattern)
    {
        var lines = Lines(text);
        if (lines.Count is 0 or > MostLines)
        {
            return [];
        }

        var all = Options(lines, Enumerable.Range(0, lines.Count));
        var questions = LineQuestions.Select(q => new AiQuestion(q.Field, q.Instructions, all)).ToList();
        var quantities = Enumerable.Range(0, lines.Count).Where(i => QuantitySign.IsMatch(lines[i].Text)).ToList();
        if (quantities.Count > 0)
        {
            questions.AddRange(Items(lines, itemPattern).Select((item, n) => new AiQuestion(
                ItemKey(n),
                $"Which line states how many pieces of the article {item.Number} are ordered? Choose none if it is not an ordered article.",
                Options(lines, quantities))));
        }

        return questions;
    }

    /// <summary>
    /// Fills <paramref name="values"/> and returns the positions. Only answers of at least
    /// <paramref name="minProbability"/> count.
    /// </summary>
    public static IReadOnlyList<OrderLine> Read(
        string text,
        string itemPattern,
        IReadOnlyDictionary<string, AiAnswer> answers,
        double minProbability,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(issues);
        var lines = Lines(text);
        issues.Add(new(IssueCode.AiRead));

        // The index of the chosen line; an unsure or impossible answer holds the order.
        int? Chosen(string key, string subject)
        {
            if (!answers.TryGetValue(key, out var answer) || !(answer.Probability >= minProbability))
            {
                issues.Add(new(IssueCode.AiUnsure, subject));
                return null;
            }

            if (answer.Choice == None)
            {
                return null;
            }

            var index = lines.FindIndex(l => Key(l.Number) == answer.Choice);
            if (index < 0)
            {
                issues.Add(new(IssueCode.AiUnsure, subject));
                return null;
            }

            return index;
        }

        ReadAddress(lines, Chosen(OrderFields.Name, OrderFields.Name), Chosen(OrderFields.Street, OrderFields.Street),
            Chosen(OrderFields.PostCode, OrderFields.PostCode), Chosen(OrderFields.Country, OrderFields.Country), values, issues);
        var commission = Take(
            Chosen(OrderFields.CommissionName, OrderFields.CommissionName), Commission, OrderFields.CommissionName);
        var number = Take(Chosen(OrderFields.OrderNumber, OrderFields.OrderNumber), OrderNumber, OrderFields.OrderNumber);

        // Without an order number the commission stands for it, as it is entered by hand.
        if (number is null && commission is not null && !issues.Any(i => i.Code == IssueCode.AiUnsure && i.Subject == OrderFields.OrderNumber))
        {
            values[OrderFields.OrderNumber] = commission with { Value = "Kom. " + commission.Value };
        }

        return ReadPositions(lines, itemPattern, answers, Chosen, issues);

        ReadValue? Take(int? index, Regex shape, string field)
        {
            if (index is not { } i)
            {
                return null;
            }

            var match = shape.Match(lines[i].Text);
            if (!match.Success)
            {
                issues.Add(new(IssueCode.AiUnsure, field));
                return null;
            }

            return values[field] = new(match.Groups["value"].Value, Source, lines[i].Number);
        }
    }

    private static void ReadAddress(
        List<(string Text, int Number)> lines,
        int? name,
        int? street,
        int? post,
        int? country,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        if (name is null && street is null && post is null)
        {
            return;
        }

        // The three belong together only if they stand as one block.
        if (name is not { } first || street is not { } second || post is not { } third
            || third != second + 1 || first >= second || second - first > MostNameLines
            || (country is { } land && land != third + 1))
        {
            issues.Add(new(IssueCode.AddressBlockUnclear, AddressSource));
            return;
        }

        var end = country ?? third;
        var block = lines.GetRange(first, end - first + 1).Select(l => (l.Text, l.Number)).ToList();
        AddressLines.Take(block, new AddressBlock(AddressSource), Source, values, issues);

        foreach (var (line, at) in lines.Skip(end + 1).Take(ContactLines))
        {
            foreach (var (field, shape) in new[] { (OrderFields.Phone, Phone), (OrderFields.Mail, MailAddress) })
            {
                if (!values.ContainsKey(field) && shape.Match(line) is { Success: true } match)
                {
                    values[field] = new(match.Groups["value"].Value.Trim(), Source, at);
                }
            }
        }
    }

    // Every number that can be an article and every quantity must end up in a position, and a quantity must stand
    // next to its article: on the same side for all of them, with no other article or quantity in between.
    private static List<OrderLine> ReadPositions(
        List<(string Text, int Number)> lines,
        string itemPattern,
        IReadOnlyDictionary<string, AiAnswer> answers,
        Func<string, string, int?> chosen,
        List<Issue> issues)
    {
        var items = Items(lines, itemPattern);
        var signs = lines.Select(l => QuantitySign.Matches(l.Text)).ToList();
        var positions = new List<OrderLine>();
        var used = new HashSet<int>();
        var side = 0;
        for (var n = 0; n < items.Count; n++)
        {
            var (number, item) = items[n];
            var at = answers.ContainsKey(ItemKey(n)) ? chosen(ItemKey(n), number) : null;
            if (at is not { } quantity || signs[quantity].Count != 1 || !used.Add(quantity))
            {
                issues.Add(new(IssueCode.RowUnclear, lines[item].Text));
                continue;
            }

            var (low, high) = (Math.Min(item, quantity), Math.Max(item, quantity));
            var between = Enumerable.Range(low + 1, Math.Max(0, high - low - 1))
                .Any(i => signs[i].Count > 0 || items.Any(other => other.Line == i));
            var direction = Math.Sign(quantity - item);
            if (between || (direction != 0 && side != 0 && direction != side))
            {
                issues.Add(new(IssueCode.RowUnclear, lines[item].Text));
                continue;
            }

            side = direction != 0 ? direction : side;
            var count = TableReader.Quantity(signs[quantity][0].Groups[1].Value, issues);
            positions.Add(new(number, count, Source, lines[item].Number, QuantityLine: lines[quantity].Number));
        }

        issues.AddRange(Enumerable.Range(0, lines.Count)
            .Where(i => signs[i].Count > 0 && !used.Contains(i))
            .Select(i => new Issue(IssueCode.RowUnclear, lines[i].Text)));
        return positions;
    }

    private static List<(string Number, int Line)> Items(List<(string Text, int Number)> lines, string itemPattern)
    {
        var within = New($@"(?<![\w])(?:{itemPattern})(?![\w])");
        // A telephone number written in groups can look like an article number.
        return lines.SelectMany((l, i) => PhoneLine.IsMatch(l.Text) ? [] : within.Matches(l.Text).Select(m => (m.Value, i)))
            .ToList();
    }

    private static List<(string Text, int Number)> Lines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.ReplaceLineEndings("\n").Split('\n')
            .Select((line, index) => (Text: line.Trim(), Number: index + 1))
            .Where(l => l.Text.Length > 0)
            .ToList();
    }

    private static Dictionary<string, string> Options(List<(string Text, int Number)> lines, IEnumerable<int> indexes)
    {
        var options = indexes.ToDictionary(i => Key(lines[i].Number), i => lines[i].Text, StringComparer.Ordinal);
        options[None] = "No line.";
        return options;
    }

    private static string Key(int number) => "line" + number.ToString(CultureInfo.InvariantCulture);

    private static string ItemKey(int index) => "item" + index.ToString(CultureInfo.InvariantCulture);

    private static Regex New(string pattern) =>
        new(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);
}
