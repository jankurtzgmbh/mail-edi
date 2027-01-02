using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using MailEdi.Application.Extraction;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Storage.Files;

/// <summary>Loads <c>global.json</c> and <c>partners/&lt;ID&gt;/profile.json</c> from the configuration folder.</summary>
public static class ConfigurationLoader
{
    public static async Task<Configuration> LoadAsync(string root, CancellationToken cancellationToken)
    {
        var global = await ReadAsync<GlobalFile>(Path.Combine(root, "global.json"), cancellationToken);
        var partners = Path.Combine(root, "partners");
        if (!Directory.Exists(partners))
        {
            throw new ConfigurationException($"{partners}: folder is missing");
        }

        // A broken profile stops only its own partner; a broken global.json stops everything.
        var profiles = new List<PartnerProfile>();
        var broken = new List<BrokenProfile>();
        foreach (var folder in Directory.GetDirectories(partners).Order(StringComparer.Ordinal))
        {
            var path = Path.Combine(folder, "profile.json");
            try
            {
                var profile = await ReadAsync<PartnerProfile>(path, cancellationToken);
                Validate(profile, Path.GetFileName(folder), path);
                ValidateDefaults(profile, global.CountryNames, path);
                ValidateFieldNames(profile, path);
                ValidateMailTextItems(profile, global.ItemNumberPattern, path);
                profiles.Add(profile with { Rules = [.. profile.Rules.Select(r => WithCountryCode(r, global.CountryNames, path))] });
            }
            catch (ConfigurationException exception)
            {
                broken.Add(new(Path.GetFileName(folder), exception.Message, await ReadSendersAsync(path, cancellationToken)));
            }
        }

        var unknown = global.RequiredFields.FirstOrDefault(f => !KnownFields.Contains(f, StringComparer.Ordinal));
        if (unknown is not null)
        {
            throw new ConfigurationException($"{Path.Combine(root, "global.json")}: unknown field in requiredFields: {unknown}");
        }

        ValidateErpFormat(global.ErpFormat, Path.Combine(root, "global.json"));
        ValidatePattern(global.ItemNumberPattern, Path.Combine(root, "global.json"));
        if (global.MaxQuantity < 1)
        {
            throw new ConfigurationException($"{Path.Combine(root, "global.json")}: maxQuantity must be at least 1");
        }

        return new(global.DeliveryRules, global.CountryNames, profiles, global.RequiredFields, global.ErpFormat,
            global.ItemNumberPattern, global.MaxQuantity, broken);
    }

    // As far as the file can be read at all, whatever else is wrong with it.
    private static async Task<IReadOnlyList<string>> ReadSendersAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            using var document = await JsonDocument.ParseAsync(stream, options, cancellationToken);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("senders", out var senders)
                && senders.ValueKind == JsonValueKind.Array
                    ? [.. senders.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!)]
                    : [];
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    internal static void Validate(PartnerProfile profile, string folderName, string path)
    {
        var problem =
            !string.Equals(profile.Id, folderName, StringComparison.Ordinal) ? "id differs from the folder name"
            : HasEmptyEntry(profile) ? "empty entry (null) in a list"
            : profile.Senders.Count == 0 ? "no sender"
            : profile.OrderType is { } type && string.IsNullOrWhiteSpace(type) ? "empty order type"
            : string.IsNullOrWhiteSpace(profile.CustomerNumber) && profile.CustomerGln is null ? "no customer number or GLN"
            : profile.CustomerGln is { } gln && !IsGln(gln) ? "customer GLN needs 13 digits with a valid check digit"
            : profile.InvoicingPartyNumber is { } party && string.IsNullOrWhiteSpace(party) ? "empty invoicing party number"
            : profile.InvoicingPartyGln is { } partyGln && !IsGln(partyGln) ? "invoicing party GLN needs 13 digits with a valid check digit"
            : profile.ShippingMethod is { } shipping && string.IsNullOrWhiteSpace(shipping) ? "empty shipping method"
            : profile.MailTextLabels.Values.Any(string.IsNullOrWhiteSpace) ? "empty label"
            : profile.Items.Labels?.Values.Any(string.IsNullOrWhiteSpace) == true ? "empty PDF label"
            : profile.Items.PdfLine is not null && string.IsNullOrWhiteSpace(profile.Items.FileNamePattern)
                ? "pdfLine needs a file name pattern"
            : !profile.Items.InMailText && profile.Items.PdfLine is null
                && new[] { profile.Items.FileNamePattern, profile.Items.ItemNumberColumn, profile.Items.QuantityColumn }
                    .Any(string.IsNullOrWhiteSpace) ? "items need a file name pattern, an item column and a quantity column"
            : profile.Items.ItemNumberColumn.Length > 0
                && string.Equals(profile.Items.ItemNumberColumn, profile.Items.QuantityColumn, StringComparison.OrdinalIgnoreCase)
                ? "item and quantity need two different columns"
            : profile.Items.PdfLine is { } pdfLine && (!MailTextItemReader.IsTemplate(pdfLine) || profile.Items.InMailText
                || profile.Items.ItemNumberColumn.Length > 0 || profile.Items.QuantityColumn.Length > 0 || profile.Items.Fields.Count > 0
                || profile.Items.EndOfTable is not null || profile.Items.ItemNumberLabel is not null || profile.Items.Shops is not null)
                ? "pdfLine needs {item} and {quantity} once each and no columns, endOfTable, itemNumberLabel or shops"
            : profile.Items.MailTextLine is { } line && !MailTextItemReader.IsTemplate(line) ? "mailTextLine needs {item} and {quantity} once each"
            : profile.Items.InMailText && (profile.Items.FileNamePattern.Length > 0 || profile.Items.Fields.Count > 0)
                ? "items stand in the mail text or in an attachment, not both"
            : profile.Items.ByAi && (profile.Items.MailTextLine is not null || profile.Items.MailTextBlock is not null
                || profile.MailTextLabels.Count > 0 || profile.MailTextAddressBlock is not null
                || profile.Items.Identifier != ItemIdentifier.ItemNumber)
                ? "byAi reads the whole mail: no labels, templates or address block, and item numbers only"
            : profile.Items is { MailTextLine: not null, MailTextBlock: not null } ? "mailTextLine or mailTextBlock, not both"
            : profile.Items.MailTextBlock is { } block && (string.IsNullOrWhiteSpace(block.Item)
                || string.IsNullOrWhiteSpace(block.Quantity)
                || block.Description is { } text && string.IsNullOrWhiteSpace(text)) ? "mailTextBlock has an empty label"
            : profile.Items.IgnoredAttachments is not null && !profile.Items.InMailText
                ? "ignoredAttachments applies only to order lines in the mail text"
            : profile.Items.IgnoredAttachments?.Any(string.IsNullOrWhiteSpace) == true ? "empty entry in ignoredAttachments"
            : profile.Reads(OrderFields.FirstName) != profile.Reads(OrderFields.LastName)
                ? "FirstName and LastName are read together"
            : profile.Reads(OrderFields.FirstName) && profile.Reads(OrderFields.Name)
                ? "Name or FirstName and LastName, not both"
            : profile.Reads(OrderFields.HouseNumber) && !profile.Reads(OrderFields.Street) ? "HouseNumber needs Street"
            : profile.Items.EndOfTable is { } end && string.IsNullOrWhiteSpace(end) ? "empty end of table"
            : profile.Items.ItemNumberLabel is { } label && string.IsNullOrWhiteSpace(label) ? "empty item number label"
            : profile.Items.ItemNumberMatch is { } match && (!IsPattern(match) || new Regex(match).GetGroupNumbers().Length < 2)
                ? "itemNumberMatch needs a regular expression with a group"
            : profile.Items.InMailText && profile.Items.ItemNumberMatch is not null ? "itemNumberMatch applies to an attachment only"
            : (profile.DeliveryNumber is not null || profile.DefaultWarehouse)
                && ((profile.DeliveryNumber is { } fixedNumber && (string.IsNullOrWhiteSpace(fixedNumber) || profile.DefaultWarehouse))
                || profile.Rules.Count > 0
                || AddressFieldNames.Any(field => profile.Reads(field) || profile.Defaults?.ContainsKey(field) == true))
                ? "deliveryNumber or defaultWarehouse is for orders without a delivery address: one of them, no rules and no address fields"
            : profile.Items.PositionColumn is { } positions && (string.IsNullOrWhiteSpace(positions) || profile.Items.InMailText)
                ? "positionColumn applies to a PDF attachment only and needs a name"
            : profile.Items.InMailText && (profile.Items.ItemNumberLabel ?? (object?)profile.Items.AddressBlock ?? profile.Items.Shops) is not null
                ? "itemNumberLabel, addressBlock and shops apply to a PDF attachment only"
            : profile.Items.Shops?.Any(s => string.IsNullOrWhiteSpace(s.Key) || s.Value is null
                || string.IsNullOrWhiteSpace(s.Value.Name)) == true
                ? "empty entry in shops"
            : profile.Items.Shops?.Values.GroupBy(s => s.Name).Any(g => g.Distinct().Count() > 1) == true
                ? "one shop name with different order number suffixes"
            : profile.Items.AddressBlock is { } address && (string.IsNullOrWhiteSpace(address.After)
                || !IsPattern(address.PostCodePattern)) ? "addressBlock needs the start of the line above and a valid postcode pattern"
            : profile.Items.AddressBlock?.ContactsUntil is { } until && string.IsNullOrWhiteSpace(until)
                ? "contactsUntil is empty"
            : profile.MailTextAddressBlock?.ContactsUntil is not null ? "contactsUntil applies to a PDF attachment only"
            : profile.MailTextAddressBlock is { } mailAddress && (string.IsNullOrWhiteSpace(mailAddress.After)
                || !IsPattern(mailAddress.PostCodePattern))
                ? "mailTextAddressBlock needs the start of the line above and a valid postcode pattern"
            : profile.Rules.Any(r => r.Conditions.Count == 0) ? "rule without condition"
            : profile.Rules.Any(r => string.IsNullOrWhiteSpace(r.DeliveryNumber)
                && (r.DeliveryNumber is not null || r.Kind != OrderKind.Warehouse)) ? "rule without delivery number"
            : profile.Rules.Any(r => r.CustomerNumber is { } number && string.IsNullOrWhiteSpace(number))
                ? "rule with an empty customer number"
            : profile.Rules.Any(r => r.Conditions.Values.Any(v => TextComparison.Normalize(v).Length == 0)) ? "empty condition"
            : null;
        if (problem is not null)
        {
            throw new ConfigurationException($"{path}: {problem}");
        }
    }

    // The serializer rejects a null property, but not a null within a list or a dictionary.
    private static bool HasEmptyEntry(PartnerProfile profile) =>
        profile.Senders.Any(s => s is null)
        || profile.Items.Fields.Values.Any(v => v is null)
        || profile.Rules.Any(r => r is null || r.Conditions.Values.Any(v => v is null));

    // Without the pattern a line that the template misses could not be told from a greeting.
    private static void ValidateMailTextItems(PartnerProfile profile, string? itemNumberPattern, string path)
    {
        if ((profile.Items.InMailText || profile.Items.PdfLine is not null)
            && profile.Items.Identifier == ItemIdentifier.ItemNumber && itemNumberPattern is null)
        {
            throw new ConfigurationException($"{path}: order lines in the mail text or in PDF lines need itemNumberPattern in global.json");
        }
    }

    // A misspelled field would silently never be filled or never match.
    private static void ValidateFieldNames(PartnerProfile profile, string path)
    {
        var read = profile.MailTextLabels.Keys
            .Concat(profile.Items.Fields.Keys)
            .Concat(profile.Items.Labels?.Keys ?? [])
            .Concat(profile.Items.ByAi ? KnownFields.Where(profile.Reads) : [])
            .Concat(profile.Defaults?.Keys ?? [])
            .Concat(profile.Reads(OrderFields.FirstName) ? [OrderFields.Name] : [])
            .Concat((profile.Items.AddressBlock ?? profile.MailTextAddressBlock) is null
                ? []
                : new[] { OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City, OrderFields.Country })
            .Concat(profile.Items.AddressBlock?.ContactsUntil is null ? [] : new[] { OrderFields.Mail, OrderFields.Phone })
            .ToList();
        var misspelled = read.FirstOrDefault(name => !KnownFields.Contains(name, StringComparer.Ordinal)
            && KnownFields.Contains(name, StringComparer.OrdinalIgnoreCase));
        if (misspelled is not null)
        {
            throw new ConfigurationException($"{path}: field name differs only in case from a known field: {misspelled}");
        }

        var unread = profile.Rules.SelectMany(r => r.Conditions.Keys).FirstOrDefault(c => !read.Contains(c, StringComparer.Ordinal));
        if (unread is not null)
        {
            throw new ConfigurationException($"{path}: a rule uses a field that the profile does not read: {unread}");
        }
    }

    private static readonly string[] AddressFieldNames =
    [
        OrderFields.Name, OrderFields.FirstName, OrderFields.Street, OrderFields.HouseNumber, OrderFields.PostCode,
        OrderFields.City, OrderFields.Country,
    ];

    private static readonly string[] KnownFields =
    [
        OrderFields.OrderNumber, OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City,
        OrderFields.Country, OrderFields.OrderDate, OrderFields.Phone, OrderFields.Mail, OrderFields.Mobile,
        OrderFields.ShippingMethod, OrderFields.DeliveryNumber, OrderFields.ItemNumber, OrderFields.Quantity,
        OrderFields.FirstName, OrderFields.LastName, OrderFields.HouseNumber,
        OrderFields.CommissionNumber, OrderFields.CommissionName,
    ];

    private static void ValidatePattern(string? pattern, string path)
    {
        if (pattern is null)
        {
            return;
        }

        try
        {
            _ = new Regex(pattern);
        }
        catch (ArgumentException exception)
        {
            throw new ConfigurationException($"{path}: itemNumberPattern is not a regular expression", exception);
        }

        if (string.IsNullOrWhiteSpace(pattern))
        {
            throw new ConfigurationException($"{path}: itemNumberPattern is empty");
        }
    }

    private static bool IsPattern(string pattern)
    {
        try
        {
            _ = new Regex(pattern);
            return !string.IsNullOrWhiteSpace(pattern);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsGln(string value) =>
        value.Length == 13
        && value.All(char.IsAsciiDigit)
        && value.Select((digit, index) => (digit - '0') * (index % 2 == 0 ? 1 : 3)).Sum() % 10 == 0;

    private static void ValidateErpFormat(ErpFormat format, string path)
    {
        if (string.IsNullOrWhiteSpace(format.Namespace))
        {
            throw new ConfigurationException($"{path}: erpFormat needs a namespace");
        }

        try
        {
            XmlConvert.VerifyNCName(format.RootElement);
            XmlConvert.VerifyNCName(format.NoteElement);
            if (format.ShippingElement is { } shipping)
            {
                XmlConvert.VerifyNCName(shipping);
            }

            if (format.Contact is { } contact)
            {
                XmlConvert.VerifyNCName(contact.Element);
                XmlConvert.VerifyNCName(contact.Phone);
                XmlConvert.VerifyNCName(contact.Mail);
                XmlConvert.VerifyNCName(contact.Mobile);
            }
        }
        catch (Exception exception) when (exception is XmlException or ArgumentException)
        {
            throw new ConfigurationException($"{path}: erpFormat has an invalid element name", exception);
        }
    }

    // A condition on the country names it as partners do or by its code; rules compare the code.
    private static AssignmentRule WithCountryCode(AssignmentRule rule, IReadOnlyDictionary<string, string> countryNames, string path)
    {
        if (!rule.Conditions.TryGetValue(OrderFields.Country, out var written))
        {
            return rule;
        }

        var code = countryNames.FirstOrDefault(c => TextComparison.AreEqual(c.Key, written) || TextComparison.AreEqual(c.Value, written)).Value
            ?? throw new ConfigurationException($"{path}: unknown country in rule {rule.Name}");
        return rule with
        {
            Conditions = new Dictionary<string, string>(rule.Conditions, StringComparer.Ordinal) { [OrderFields.Country] = code },
        };
    }

    internal static void ValidateDefaults(PartnerProfile profile, IReadOnlyDictionary<string, string> countryNames, string path)
    {
        foreach (var (field, value) in profile.Defaults ?? new Dictionary<string, string>())
        {
            var unknownCountry = field == OrderFields.Country
                && !countryNames.Keys.Any(name => TextComparison.AreEqual(name, value));
            if (string.IsNullOrWhiteSpace(value) || unknownCountry)
            {
                throw new ConfigurationException($"{path}: invalid default for {field}");
            }
        }
    }

    private static async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json.Options, cancellationToken)
                ?? throw new ConfigurationException($"{path}: file is empty");
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException($"{path}: {exception.Message}", exception);
        }
    }

    private sealed record GlobalFile(
        DeliveryRules DeliveryRules,
        IReadOnlyDictionary<string, string> CountryNames,
        IReadOnlyList<string> RequiredFields,
        ErpFormat ErpFormat,
        string? ItemNumberPattern = null,
        int? MaxQuantity = null);
}
