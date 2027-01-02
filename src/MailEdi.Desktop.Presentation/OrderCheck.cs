using System.Globalization;
using System.Text;
using MailEdi.Application.Documents;
using MailEdi.Application.Extraction;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Domain;
using MailEdi.Texts;

namespace MailEdi.Desktop.Presentation;

/// <summary>Reads one mail for the screen. Nothing is stored or delivered.</summary>
public sealed class OrderCheck(Configuration configuration, IDocumentReader documents, IOrderExporter exporter)
{
    // The source names the extraction uses for values that do not come from an attachment.
    private const string MailText = "mail text";
    private const string ProfileDefault = "profile default";

    // The issues that say an order line was not read as it should be.
    private static readonly IssueCode[] LineIssues =
    [
        IssueCode.RowUnclear, IssueCode.RowSkipped, IssueCode.RowAfterTableEnd, IssueCode.HiddenRow,
        IssueCode.QuantityInvalid, IssueCode.QuantityTooLarge,
    ];

    /// <summary><paramref name="order"/> picks one of the orders of a mail that holds several, counted from 0.</summary>
    public OrderCheckView Check(InboundMail mail, PartnerProfile? chosen = null, int order = 0)
    {
        ArgumentNullException.ThrowIfNull(mail);
        var orders = MailAssessment.AssessAll(mail, configuration, documents, chosen);
        order = Math.Clamp(order, 0, orders.Count - 1);
        var assessment = orders[order];
        var read = assessment.Read;
        // The files of the other orders of the mail are not shown with this one.
        var others = orders.Select(o => o.File).Where(f => f is not null && f != assessment.File).ToList();
        var sources = Sources(mail with { Attachments = [.. mail.Attachments.Where(a => !others.Contains(a))] }, assessment.Profile);

        Place? PlaceOf(string source, int line, string value)
        {
            var title = source == MailText ? DesktopTexts.Get("Source_MailText") : source;
            var index = sources.FindIndex(s => s.Title == title);
            return index < 0 ? null : new(index, line, value);
        }

        var fields = assessment.Profile is null || assessment.Status == CaseStatus.Query
            || read.Assignment is null
            ? []
            : Fields(assessment, PlaceOf);
        var items = read.Lines
            .Select((line, index) =>
            {
                var quantity = line.Quantity?.ToString(CultureInfo.CurrentCulture) ?? "";
                return new ItemRow(
                    index + 1,
                    line.ItemNumber,
                    quantity,
                    PlaceOf(line.Source, line.ItemLine ?? line.Line, line.ItemNumber),
                    quantity.Length == 0 ? null : PlaceOf(line.Source, line.QuantityLine ?? line.Line, quantity));
            })
            .ToList();
        var notes = read.Issues.Select(SharedTexts.Issue).ToList();
        var importFile = assessment.Order is { } delivered ? Encoding.UTF8.GetString(exporter.Export(delivered)).TrimStart('\uFEFF') : null;

        return new(
            mail.Sender,
            mail.Subject,
            assessment.Profile?.Id,
            Status(assessment, notes.Count),
            Summary(assessment, notes.Count),
            sources,
            fields,
            items,
            notes,
            importFile)
        {
            Orders = orders.Count > 1 ? [.. orders.Select(o => o.File!.FileName)] : [],
            Order = order,
            ItemWarnings = read.Issues.Where(i => LineIssues.Contains(i.Code)).Select(SharedTexts.Issue).ToList(),
        };
    }

    private static string Status(MailAssessment assessment, int notes) => assessment.Status switch
    {
        CaseStatus.Delivering => DesktopTexts.Get(notes == 0 ? "Status_Ready" : "Status_ReadyWithNotes"),
        CaseStatus.Review => DesktopTexts.Get("Status_Held"),
        _ => SharedTexts.Status(assessment.Status),
    };

    private static string Summary(MailAssessment assessment, int notes) => assessment.Status switch
    {
        CaseStatus.NoProfile => DesktopTexts.Get("Summary_NoProfile"),
        CaseStatus.Query => DesktopTexts.Get("Summary_Query"),
        CaseStatus.Review => DesktopTexts.Get("Summary_Held"),
        _ when notes == 0 => DesktopTexts.Get("Summary_Ready"),
        _ => DesktopTexts.Format("Summary_Notes", notes),
    };

    private static List<FieldRow> Fields(MailAssessment assessment, Func<string, int, string, Place?> placeOf)
    {
        var profile = assessment.Profile!;
        var read = assessment.Read;
        var assignment = read.Assignment!;
        var rows = new List<FieldRow>();

        FieldRow FromMail(string field)
        {
            var problem = read.Issues.Any(i => i.Concerns(field));
            var label = DesktopTexts.Get("Field_" + field);
            if (!read.Values.TryGetValue(field, out var value))
            {
                var missing = problem
                    || read.Issues.Any(i => i.Code is IssueCode.ValueMissing or IssueCode.RequiredFieldEmpty && i.Subject == field);
                var why = DesktopTexts.Get(missing ? "Origin_Missing" : "Origin_NotStated");
                return new(field, label, "", why, missing ? FieldState.Missing : FieldState.Empty, null);
            }

            if (value.Source == ProfileDefault)
            {
                return new(field, label, value.Value, DesktopTexts.Get("Origin_Default"), FieldState.Assumed, null);
            }

            var origin = value.Source == MailText
                ? DesktopTexts.Format("Origin_Line", DesktopTexts.Get("Source_MailText"), value.Line)
                : DesktopTexts.Format("Origin_Line", value.Source, value.Line);
            // A joined value does not stand in the original as a whole: each of its parts is marked.
            var places = (value.Parts ?? [value])
                .Select(p => placeOf(p.Source, p.Line, p.Value))
                .OfType<Place>()
                .ToList();
            return new(field, label, value.Value, origin, FieldState.Ok, places.FirstOrDefault())
            {
                FurtherPlaces = [.. places.Skip(1)],
            };
        }

        FieldRow Fixed(string field, string? value, string origin) => new(
            field,
            DesktopTexts.Get("Field_" + field),
            value ?? "",
            string.IsNullOrEmpty(value) ? DesktopTexts.Get("Origin_Missing") : origin,
            string.IsNullOrEmpty(value) ? FieldState.Missing : FieldState.Ok,
            null);

        rows.Add(FromMail(OrderFields.OrderNumber));
        rows.Add(string.IsNullOrEmpty(assignment.CustomerNumber) && profile.CustomerGln is not null
            ? Fixed("CustomerGln", profile.CustomerGln, DesktopTexts.Get("Origin_Profile"))
            : Fixed(
                "CustomerNumber",
                assignment.CustomerNumber,
                profile.Rules.Any(r => r.Name == assignment.Rule && r.CustomerNumber is not null)
                    ? DesktopTexts.Format("Origin_Rule", assignment.Rule!)
                    : DesktopTexts.Get("Origin_Profile")));
        rows.Add(FromMail(OrderFields.Name));
        rows.Add(FromMail(OrderFields.Street));
        rows.Add(FromMail(OrderFields.PostCode));
        rows.Add(FromMail(OrderFields.City));
        var country = FromMail(OrderFields.Country);
        if (read.CountryCode is { } code && country.Value.Length > 0 && code != country.Value)
        {
            country = country with { Value = $"{country.Value} → {code}" };
        }
        else if (read.CountryCode is null && country.Value.Length > 0)
        {
            country = country with { State = FieldState.Missing };
        }

        rows.Add(country);
        rows.Add(Fixed(
            OrderFields.DeliveryNumber,
            assignment is { Kind: OrderKind.Warehouse, DeliveryNumber: null }
                ? DesktopTexts.Get("Value_DefaultWarehouse")
                : assignment.DeliveryNumber,
            // The central rule reports the country code as its name.
            profile.Rules.Any(r => r.Name == assignment.Rule)
                ? DesktopTexts.Format("Origin_Rule", assignment.Rule!)
                : DesktopTexts.Get(profile.DeliveryNumber is null && !profile.DefaultWarehouse ? "Origin_Central" : "Origin_Profile")));
        rows.Add(FromMail(OrderFields.OrderDate));
        rows.Add(FromMail(OrderFields.Phone));
        rows.Add(FromMail(OrderFields.Mail));
        rows.Add(FromMail(OrderFields.Mobile));
        var shipping = FromMail(OrderFields.ShippingMethod);
        rows.Add(shipping.State == FieldState.Empty && profile.ShippingMethod is { } method
            ? Fixed(OrderFields.ShippingMethod, method, DesktopTexts.Get("Origin_Profile"))
            : shipping);
        return rows;
    }

    // The mail text, then each attachment the extraction can read, line by line as it counts them.
    private List<SourceDocument> Sources(InboundMail mail, PartnerProfile? profile)
    {
        var text = mail.TextBody.ReplaceLineEndings("\n").Split('\n')
            .Select((line, index) => new SourceLine(index + 1, line))
            .ToList();
        var sources = new List<SourceDocument> { new(DesktopTexts.Get("Source_MailText"), text) };
        sources.AddRange(mail.Attachments.SelectMany(a => Source(a, profile?.Items.Delimiter ?? ';')));
        return sources;
    }

    private List<SourceDocument> Source(Attachment attachment, char delimiter)
    {
        var extension = attachment.FileName[(attachment.FileName.LastIndexOf('.') + 1)..].ToUpperInvariant();
        if (extension is "XLSX" or "XLS")
        {
            return Workbook(attachment);
        }

        if (extension != "PDF")
        {
            return [new(attachment.FileName, Lines(attachment, extension, delimiter))];
        }

        try
        {
            var lines = documents.ReadPdf(attachment.Content);
            return
            [
                new(attachment.FileName, lines.Select(l => new SourceLine(l.Number, Join(l.Segments.Select(s => s.Text)))).ToList())
                {
                    Pdf = new(attachment.Content, lines),
                },
            ];
        }
        catch (DocumentException)
        {
            return [new(attachment.FileName, [new(0, DesktopTexts.Get("Source_Unreadable"))])];
        }
    }

    // One source per sheet, named like the values the extraction reads from it.
    private List<SourceDocument> Workbook(Attachment attachment)
    {
        try
        {
            var sheets = documents.ReadWorkbook(attachment.Content);
            return sheets
                .Select(s => new SourceDocument(
                    AttachmentReader.SheetSource(attachment.FileName, s, sheets.Count),
                    s.Rows.Select(r => new SourceLine(r.Line, Join(r.Cells))).ToList()))
                .ToList();
        }
        catch (DocumentException)
        {
            return [new(attachment.FileName, [new(0, DesktopTexts.Get("Source_Unreadable"))])];
        }
    }

    private static List<SourceLine> Lines(Attachment attachment, string extension, char delimiter)
    {
        try
        {
            return extension switch
            {
                "CSV" or "TXT" => CsvText.Parse(Decode(attachment.Content.Span), delimiter)
                    .Select(r => new SourceLine(r.Line, Join(r.Cells)))
                    .ToList(),
                _ => [new(0, DesktopTexts.Get("Source_NotShown"))],
            };
        }
        catch (DocumentException)
        {
            return [new(0, DesktopTexts.Get("Source_Unreadable"))];
        }
    }

    private static string Join(IEnumerable<string> cells) => string.Join("    ", cells);

    private static string Decode(ReadOnlySpan<byte> content)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }
}
