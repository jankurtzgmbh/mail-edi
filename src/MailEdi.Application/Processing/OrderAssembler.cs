using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Processing;

/// <summary>Turns a mail into an order according to a profile, or into the list of reasons why it cannot.</summary>
public static class OrderAssembler
{
    private static readonly string[] Mandatory =
        [OrderFields.OrderNumber, OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City];

    public static (Order? Order, Extraction.Extraction Read) Assemble(
        InboundMail mail,
        PartnerProfile profile,
        Configuration configuration)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(configuration);

        var values = new Dictionary<string, ReadValue>(StringComparer.Ordinal);
        var issues = new List<Issue>();
        MailTextReader.Read(mail.TextBody, profile.MailTextLabels, values, issues);
        var lines = CsvReader.Read(mail.Attachments, profile.Items, values, issues);

        issues.AddRange(Mandatory
            .Where(f => !values.ContainsKey(f) && !issues.Any(i => i.Subject == f))
            .Select(f => new Issue(IssueCode.ValueMissing, f)));
        var country = ResolveCountry(values, profile, configuration, issues);
        if (lines.Count == 0 && issues.Count == 0)
        {
            issues.Add(new(IssueCode.NoOrderLines));
        }

        Order? order = null;
        if (issues.Count == 0)
        {
            var shipTo = new Address(
                values[OrderFields.Name].Value,
                values[OrderFields.Street].Value,
                values[OrderFields.PostCode].Value,
                values[OrderFields.City].Value,
                country!);
            var result = AssignmentResolver.Resolve(
                profile.CustomerNumber, profile.Rules, configuration.DeliveryRules, values, shipTo);
            if (result.Assignment is null)
            {
                issues.Add(result.Issue!);
            }
            else
            {
                order = new(values[OrderFields.OrderNumber].Value, shipTo, result.Assignment, lines);
            }
        }

        return (order, new(values, lines, issues));
    }

    private static string? ResolveCountry(
        Dictionary<string, ReadValue> values,
        PartnerProfile profile,
        Configuration configuration,
        List<Issue> issues)
    {
        if (issues.Any(i => i.Subject == OrderFields.Country))
        {
            return null;
        }

        if (!values.TryGetValue(OrderFields.Country, out var read))
        {
            if (profile.AssumedCountry is null)
            {
                issues.Add(new(IssueCode.ValueMissing, OrderFields.Country));
            }

            return profile.AssumedCountry;
        }

        var match = configuration.CountryNames.FirstOrDefault(c => TextComparison.AreEqual(c.Key, read.Value));
        if (match.Value is null)
        {
            issues.Add(new(IssueCode.CountryUnknown, read.Value));
        }

        return match.Value;
    }
}
