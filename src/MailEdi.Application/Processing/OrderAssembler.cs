using System.Globalization;
using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>
/// Turns a mail into an order according to a profile. Problems become notes on the order; only a problem that
/// holds the order (<see cref="PartnerProfile.Holds"/>) leaves it out. Nothing is guessed: a missing value is filled only by a default
/// of the profile, and the order says so.
/// </summary>
public static class OrderAssembler
{
    private static readonly string[] Mandatory =
        [OrderFields.OrderNumber, OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City];

    private static readonly string[] AddressFields =
        [OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City, OrderFields.Country];

    // As partners write dates, day before month.
    private static readonly string[] DateFormats = ["d.M.yyyy", "d.M.yy", "yyyy-MM-dd"];

    public static (Order? Order, Extraction.Extraction Read) Assemble(
        InboundMail mail,
        PartnerProfile profile,
        Configuration configuration,
        IDocumentReader documents)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(configuration);

        var values = new Dictionary<string, ReadValue>(StringComparer.Ordinal);
        var issues = new List<Issue>();
        MailTextReader.Read(mail.TextBody, profile.MailTextLabels, values, issues);
        var lines = AttachmentReader.Read(mail.Attachments, profile.Items, documents, values, issues);

        ApplyDefaults(profile, values, issues);
        issues.AddRange(Mandatory
            .Where(f => !values.ContainsKey(f) && !issues.Any(i => i.Subject == f))
            .Select(f => new Issue(IssueCode.ValueMissing, f)));
        var country = ResolveCountry(values, configuration, issues);
        if (!lines.Any(l => l.ItemNumber.Length > 0))
        {
            issues.Add(new(IssueCode.NoOrderLines));
        }

        string Value(string field) => values.GetValueOrDefault(field)?.Value ?? "";
        var shipTo = new Address(
            Value(OrderFields.Name),
            Value(OrderFields.Street),
            Value(OrderFields.PostCode),
            Value(OrderFields.City),
            country ?? "");
        var result = AssignmentResolver.Resolve(
            profile.CustomerNumber, profile.Rules, configuration.DeliveryRules, values, shipTo);
        if (result.Issue is not null)
        {
            issues.Add(result.Issue);
        }

        // A warehouse is a recipient the ERP system knows by its delivery number, so no address is needed.
        var knownRecipient = result.Assignment is { Kind: OrderKind.Warehouse, DeliveryNumber: not null };
        if (knownRecipient)
        {
            issues.RemoveAll(i => i.Code == IssueCode.ValueMissing && AddressFields.Contains(i.Subject));
        }

        var orderDate = ReadDate(values, issues);
        issues.AddRange(configuration.RequiredFields
            .Where(f => !(knownRecipient && AddressFields.Contains(f)))
            .Where(f => IsEmpty(f, values, shipTo, result.Assignment, lines))
            .Select(f => new Issue(IssueCode.RequiredFieldEmpty, f)));

        var order = issues.Any(i => profile.Holds(i.Code))
            ? null
            : new Order(values.GetValueOrDefault(OrderFields.OrderNumber)?.Value, shipTo, result.Assignment, lines, issues, profile.OrderType,
                profile.InvoicingPartyNumber, profile.CustomerGln, profile.Items.Identifier, orderDate,
                new(Value(OrderFields.Phone), Value(OrderFields.Mail), Value(OrderFields.Mobile)),
                profile.InvoicingPartyGln, values.GetValueOrDefault(OrderFields.ShippingMethod)?.Value ?? profile.ShippingMethod);
        return (order, new(values, lines, issues) { Assignment = result.Assignment, CountryCode = country });
    }

    // A default replaces only a value the mail does not state at all, never one that is contradictory.
    private static void ApplyDefaults(PartnerProfile profile, Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        foreach (var (field, value) in profile.Defaults ?? new Dictionary<string, string>())
        {
            if (!values.ContainsKey(field) && !issues.Any(i => i.Subject == field))
            {
                values[field] = new(value, "profile default", 0);
                issues.Add(new(IssueCode.DefaultAssumed, $"{field} = {value}"));
            }
        }
    }

    private static bool IsEmpty(
        string field,
        Dictionary<string, ReadValue> values,
        Address shipTo,
        Assignment assignment,
        IReadOnlyList<OrderLine> lines) => field switch
        {
            OrderFields.Country => shipTo.CountryCode.Length == 0,
            OrderFields.DeliveryNumber => assignment.DeliveryNumber is null,
            OrderFields.ItemNumber => lines.Any(l => l.ItemNumber.Length == 0),
            OrderFields.Quantity => lines.Any(l => l.Quantity is null),
            _ => !values.ContainsKey(field),
        };

    private static DateOnly? ReadDate(Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        if (!values.TryGetValue(OrderFields.OrderDate, out var read))
        {
            return null;
        }

        if (DateOnly.TryParseExact(read.Value.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        issues.Add(new(IssueCode.DateInvalid, read.Value));
        return null;
    }

    private static string? ResolveCountry(
        Dictionary<string, ReadValue> values,
        Configuration configuration,
        List<Issue> issues)
    {
        if (issues.Any(i => i.Subject == OrderFields.Country))
        {
            return null;
        }

        if (!values.TryGetValue(OrderFields.Country, out var read))
        {
            issues.Add(new(IssueCode.ValueMissing, OrderFields.Country));
            return null;
        }

        var match = configuration.CountryNames.FirstOrDefault(c => TextComparison.AreEqual(c.Key, read.Value));
        if (match.Value is null)
        {
            issues.Add(new(IssueCode.CountryUnknown, read.Value));
        }

        return match.Value;
    }
}
