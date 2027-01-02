using System.Globalization;
using MailEdi.Application.Ports;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// The last check of an order read by AI: a second model is asked whether the mail really says what the order says.
/// Anything but a sure yes holds the order.
/// </summary>
public static class AiCheck
{
    private const string Yes = "yes";

    private static readonly Dictionary<string, string> YesNo = new(StringComparer.Ordinal)
    {
        [Yes] = "Yes, the mail clearly says so.",
        ["no"] = "No, or it cannot be told.",
    };

    public static IReadOnlyList<AiQuestion> Questions(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var address = order.ShipTo;
        List<AiQuestion> questions =
        [
            Ask("order", "Is this mail a new order, and not a question, a quote request, a complaint, a change or a cancellation?"),
            Ask("address", $"Are the goods to be delivered to {address.Name.ReplaceLineEndings(", ")}, {address.Street}, {address.PostCode} {address.City}?"),
            Ask("complete", "Are these all the articles the mail orders: "
                + string.Join("; ", order.Lines.Select(l => $"{Pieces(l)} of article {l.ItemNumber}")) + "?"),
        ];
        questions.AddRange(order.Lines.Select((line, n) => Ask(
            "line" + n.ToString(CultureInfo.InvariantCulture),
            $"Does the mail order {Pieces(line)} of article {line.ItemNumber}?")));
        return questions;
    }

    /// <summary>One issue for every question that is not answered with a sure yes.</summary>
    public static IReadOnlyList<Issue> Doubts(
        Order order, IReadOnlyDictionary<string, AiAnswer> answers, double minProbability)
    {
        var questions = Questions(order);
        ArgumentNullException.ThrowIfNull(answers);
        return [.. questions
            .Where(q => !(answers.TryGetValue(q.Key, out var a) && a.Choice == Yes && a.Probability >= minProbability))
            .Select(q => new Issue(IssueCode.AiDoubt, Concern(q.Key, order)))];
    }

    // What a person has to look at: an article number, or which part of the order as a whole.
    private static string Concern(string key, Order order) => key switch
    {
        "order" => "Bestellung",
        "address" => "Lieferanschrift",
        "complete" => "Vollständigkeit",
        _ => order.Lines[int.Parse(key.AsSpan("line".Length), CultureInfo.InvariantCulture)].ItemNumber,
    };

    private static string Pieces(OrderLine line) =>
        (line.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "an unknown number of") + " pieces";

    private static AiQuestion Ask(string key, string instructions) => new(key, instructions, YesNo);
}
