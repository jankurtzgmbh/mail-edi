using System.Globalization;
using System.Text.RegularExpressions;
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

    private static readonly Regex CountryPrefix = new(
        @"^\s*([A-Za-z]{1,3})\s*-?\s*(?=[0-9])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // As partners write dates, day before month.
    private static readonly string[] DateFormats = ["d.M.yyyy", "d.M.yy", "yyyy-MM-dd", "yyyy'/'MM'/'dd"];

    public static (Order? Order, Extraction.Extraction Read) Assemble(
        InboundMail mail,
        PartnerProfile profile,
        Configuration configuration,
        IDocumentReader documents,
        AiAnswers? ai = null)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(configuration);

        var values = new Dictionary<string, ReadValue>(StringComparer.Ordinal);
        var issues = new List<Issue>();
        MailTextReader.Read(mail.TextBody, profile.MailTextLabels, values, issues);
        if (profile.MailTextAddressBlock is { } address)
        {
            MailTextReader.ReadAddressBlock(mail.TextBody, address, [.. profile.MailTextLabels.Values], values, issues);
        }

        var lines = profile.Items.ByAi
            ? ReadByAi(mail, profile, configuration, ai, values, issues)
            : !profile.Items.InMailText
            ? AttachmentReader.Read(
                mail.Attachments,
                profile.Items,
                documents,
                values,
                issues,
                profile.Items.PdfLine is null ? null : configuration.ItemPattern(profile.Items.Identifier))
            : MailTextItemReader.Read(
                mail,
                profile.Items,
                configuration.ItemPattern(profile.Items.Identifier),
                [.. profile.MailTextLabels.Values],
                values.GetValueOrDefault(OrderFields.OrderNumber)?.Value,
                issues);
        JoinParts(profile, values, issues);
        if (profile.Items.ItemNumberMatch is { } match)
        {
            lines = TakeItemNumbers(lines, match, issues);
        }

        CheckItemNumbers(lines, profile.Items.Identifier, configuration.ItemNumberPattern, issues);
        issues.AddRange(lines
            .Where(l => l.Quantity > configuration.MaxQuantity)
            .Select(l => new Issue(IssueCode.QuantityTooLarge, l.Quantity!.Value.ToString(CultureInfo.InvariantCulture))));
        issues.AddRange(values.Where(v => Unreadable(v.Value.Value)).Select(v => v.Key)
            .Concat(lines.Where(l => Unreadable(l.ItemNumber)).Select(l => $"{l.Source} {l.Line}"))
            .Select(subject => new Issue(IssueCode.UnreadableCharacters, subject)));
        ApplyDefaults(profile, values, issues);
        issues.AddRange(Mandatory
            .Where(f => !values.ContainsKey(f) && !issues.Any(i => i.Concerns(f)))
            .Select(f => new Issue(IssueCode.ValueMissing, f)));
        var country = ResolveCountry(values, configuration, issues);
        if (!lines.Any(l => l.ItemNumber.Length > 0))
        {
            issues.Add(new(IssueCode.NoOrderLines));
        }

        RemoveCountryPrefix(values, country, configuration.CountryNames);
        string Value(string field) => values.GetValueOrDefault(field)?.Value ?? "";
        var shipTo = new Address(
            Value(OrderFields.Name),
            Value(OrderFields.Street),
            Value(OrderFields.PostCode),
            Value(OrderFields.City),
            country ?? "");
        var result = profile.DeliveryNumber is not null || profile.DefaultWarehouse
            ? new(new(profile.CustomerNumber, profile.DeliveryNumber, OrderKind.Warehouse, null), null)
            : AssignmentResolver.Resolve(
                profile.CustomerNumber, profile.Rules, configuration.DeliveryRules, ForRules(values, country), shipTo);
        if (result.Issue is not null)
        {
            issues.Add(result.Issue);
        }

        // A warehouse is a recipient the ERP system knows, so no address is needed.
        var knownRecipient = result.Assignment.Kind == OrderKind.Warehouse;
        if (knownRecipient)
        {
            issues.RemoveAll(i => i.Code == IssueCode.ValueMissing && AddressFields.Contains(i.Subject));
        }
        else
        {
            NoteMissingContact(profile, values, issues);
        }

        NoteCommission(values, issues);
        var orderDate = ReadDate(values, issues);
        var shippingMethod = ShippingMethod(values, profile, issues);
        // Without street, postcode or city the ERP system cannot import a direct shipment.
        issues.AddRange(configuration.RequiredFields
            .Union(knownRecipient ? [] : [OrderFields.Street, OrderFields.PostCode, OrderFields.City])
            .Where(f => !(knownRecipient && (AddressFields.Contains(f)
                || (f == OrderFields.DeliveryNumber && result.Assignment.DeliveryNumber is null))))
            .Where(f => IsEmpty(f, values, shipTo, result.Assignment, lines, orderDate, shippingMethod))
            .Select(f => new Issue(IssueCode.RequiredFieldEmpty, f)));

        var order = issues.Any(i => profile.Holds(i.Code))
            ? null
            : new Order(values.GetValueOrDefault(OrderFields.OrderNumber)?.Value, shipTo, result.Assignment, lines, issues, profile.OrderType,
                profile.InvoicingPartyNumber, profile.CustomerGln, profile.Items.Identifier, orderDate,
                new(Value(OrderFields.Phone), Value(OrderFields.Mail), Value(OrderFields.Mobile)),
                profile.InvoicingPartyGln, shippingMethod, ShopSuffix(profile, issues));
        return (order, new(values, lines, issues) { Assignment = result.Assignment, CountryCode = country });
    }

    // Attachments are not sent to the model, so one that may hold positions holds the order.
    private static IReadOnlyList<OrderLine> ReadByAi(
        InboundMail mail,
        PartnerProfile profile,
        Configuration configuration,
        AiAnswers? ai,
        Dictionary<string, ReadValue> values,
        List<Issue> issues)
    {
        issues.AddRange(MailTextItemReader.Unread(mail, profile.Items));
        if (ai is null)
        {
            issues.Add(new(IssueCode.AiNotRead));
            return [];
        }

        return AiReader.Read(
            mail.TextBody, configuration.ItemPattern(profile.Items.Identifier), ai.Answers, ai.MinProbability, values, issues);
    }

    private static void NoteCommission(Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        string[] fields = [OrderFields.CommissionNumber, OrderFields.CommissionName];
        var stated = fields.Where(values.ContainsKey).Select(f => values[f].Value).ToList();
        if (stated.Count > 0)
        {
            issues.Add(new(IssueCode.Commission, string.Join(", ", stated)));
        }
    }

    private static string? ShopSuffix(PartnerProfile profile, List<Issue> issues)
    {
        var name = issues.FirstOrDefault(i => i.Code == IssueCode.Shop)?.Subject;
        return profile.Items.Shops?.Values.FirstOrDefault(s => s.Name == name)?.OrderNumberSuffix;
    }

    // Only what the profile reads can be missing from a mail; a mobile number serves as the phone number. A value
    // that is stated but contradictory has its own note.
    private static void NoteMissingContact(PartnerProfile profile, Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        string[][] contacts = [[OrderFields.Phone, OrderFields.Mobile], [OrderFields.Mail]];
        issues.AddRange(contacts
            .Where(fields => fields.Any(profile.Reads)
                && !fields.Any(f => values.ContainsKey(f) || issues.Any(i => i.Concerns(f))))
            .Select(fields => new Issue(IssueCode.ContactMissing, fields.First(profile.Reads))));
    }

    // A cell that does not have the expected shape holds the order: its number must not be guessed.
    private static List<OrderLine> TakeItemNumbers(IReadOnlyList<OrderLine> lines, string pattern, List<Issue> issues)
    {
        var expression = new Regex($"^(?:{pattern})$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return lines.Select(line =>
        {
            var match = expression.Match(line.ItemNumber);
            if (match.Success && match.Groups[1].Value.Length > 0)
            {
                return line with { ItemNumber = match.Groups[1].Value };
            }

            if (line.ItemNumber.Length > 0)
            {
                issues.Add(new(IssueCode.RowUnclear, line.ItemNumber));
            }

            return line;
        }).ToList();
    }

    private static void JoinParts(PartnerProfile profile, Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        if (profile.Reads(OrderFields.FirstName))
        {
            Join(OrderFields.Name, [OrderFields.FirstName, OrderFields.LastName], values, issues);
        }

        if (profile.Reads(OrderFields.HouseNumber))
        {
            Join(OrderFields.Street, [OrderFields.Street, OrderFields.HouseNumber], values, issues);
        }
    }

    // A contradictory part leaves the whole field empty; a missing part is named in a note.
    private static void Join(string field, string[] parts, Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        if (parts.Any(p => issues.Any(i => i.Concerns(p))))
        {
            values.Remove(field);
            var ambiguous = new Issue(IssueCode.ValueAmbiguous, field);
            if (!issues.Contains(ambiguous))
            {
                issues.Add(ambiguous);
            }

            return;
        }

        var stated = parts.Where(values.ContainsKey).Select(p => values[p]).ToList();
        if (stated.Count == 0)
        {
            return;
        }

        issues.AddRange(parts.Where(p => p != field && !values.ContainsKey(p)).Select(p => new Issue(IssueCode.ValueMissing, p)));

        // A house number alone is no street.
        if (parts.Contains(field) && !values.ContainsKey(field))
        {
            return;
        }

        values[field] = stated[0] with
        {
            Value = string.Join(' ', stated.Select(v => v.Value)),
            Parts = stated.Count > 1 ? stated : null,
        };
    }

    // "D-27498" is the postcode 27498, provided the letters name the delivery country.
    private static void RemoveCountryPrefix(
        Dictionary<string, ReadValue> values,
        string? country,
        IReadOnlyDictionary<string, string> countryNames)
    {
        if (country is null || !values.TryGetValue(OrderFields.PostCode, out var read))
        {
            return;
        }

        var match = CountryPrefix.Match(read.Value);
        var prefix = match.Groups[1].Value;
        if (match.Success
            && (string.Equals(prefix, country, StringComparison.OrdinalIgnoreCase)
                || countryNames.Any(c => c.Value == country && TextComparison.AreEqual(c.Key, prefix))))
        {
            values[OrderFields.PostCode] = read with { Value = read.Value[match.Length..] };
        }
    }

    // Rules compare the country by its code, however the mail writes it.
    private static Dictionary<string, ReadValue> ForRules(Dictionary<string, ReadValue> values, string? country) =>
        country is null || !values.TryGetValue(OrderFields.Country, out var read)
            ? values
            : new Dictionary<string, ReadValue>(values, StringComparer.Ordinal) { [OrderFields.Country] = read with { Value = country } };

    // The value of the profile applies only if the mail names none, never if it names several.
    private static string? ShippingMethod(Dictionary<string, ReadValue> values, PartnerProfile profile, List<Issue> issues) =>
        values.GetValueOrDefault(OrderFields.ShippingMethod)?.Value
        ?? (issues.Any(i => i.Concerns(OrderFields.ShippingMethod)) ? null : profile.ShippingMethod);

    // A number that cannot be an item number points to a totals row, a page footer or swapped columns.
    private static void CheckItemNumbers(
        IReadOnlyList<OrderLine> lines,
        ItemIdentifier identifier,
        string? pattern,
        List<Issue> issues)
    {
        var expression = pattern is null || identifier != ItemIdentifier.ItemNumber
            ? null
            : new Regex($"^(?:{pattern})$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        foreach (var line in lines)
        {
            var doubtful = line.ItemNumber.Length == 0
                ? line.Quantity is not null
                : expression is null ? !line.ItemNumber.Any(char.IsAsciiDigit) : !expression.IsMatch(line.ItemNumber);
            if (doubtful)
            {
                issues.Add(new(IssueCode.RowUnclear, line.ItemNumber.Length == 0 ? line.Source + " " + line.Line : line.ItemNumber));
            }
        }
    }

    // Control characters come from a damaged file; no import file can hold them.
    private static bool Unreadable(string value) => value.Any(c => c < ' ' && c is not ('\t' or '\r' or '\n'));

    // A default replaces only a value the mail does not state at all, never one that is contradictory.
    private static void ApplyDefaults(PartnerProfile profile, Dictionary<string, ReadValue> values, List<Issue> issues)
    {
        foreach (var (field, value) in profile.Defaults ?? new Dictionary<string, string>())
        {
            if (!values.ContainsKey(field) && !issues.Any(i => i.Concerns(field)))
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
        IReadOnlyList<OrderLine> lines,
        DateOnly? orderDate,
        string? shippingMethod) => field switch
        {
            OrderFields.ShippingMethod => shippingMethod is null,
            OrderFields.OrderDate => orderDate is null,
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
        if (issues.Any(i => i.Concerns(OrderFields.Country)))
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
