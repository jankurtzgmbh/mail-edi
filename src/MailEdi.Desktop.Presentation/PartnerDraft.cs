using System.Text.RegularExpressions;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Desktop.Presentation;

/// <summary>
/// A new partner while it is set up from an example mail (specification section 8). It is always a draft, so the
/// service writes no file for it until somebody activates it.
/// </summary>
public sealed partial class PartnerDraft
{
    public static readonly IReadOnlyList<string> Fields =
    [
        OrderFields.OrderNumber, OrderFields.Name, OrderFields.Street, OrderFields.PostCode, OrderFields.City,
        OrderFields.Country, OrderFields.OrderDate, OrderFields.Phone, OrderFields.Mail, OrderFields.Mobile,
        OrderFields.ShippingMethod,
    ];

    private static readonly char[] Delimiters = [';', '\t', ','];

    private readonly InboundMail _mail;
    private readonly Configuration _configuration;
    private readonly IDocumentReader _documents;

    // A field is read by a label either from the mail text or from the PDF with the order lines.
    private readonly Dictionary<string, (string Label, bool InPdf)> _labels = new(StringComparer.Ordinal);

    public PartnerDraft(InboundMail mail, Configuration configuration, IDocumentReader documents)
    {
        ArgumentNullException.ThrowIfNull(mail);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(documents);
        _mail = mail;
        _configuration = configuration;
        _documents = documents;
        Sender = mail.Sender;
        Attachments = mail.Attachments.Select(a => a.FileName).ToList();
        var first = Attachments.ToList().FindIndex(IsTable);
        Attachment = first < 0 ? null : first;
    }

    public string Id { get; set; } = "";

    public string Sender { get; set; }

    public string CustomerNumber { get; set; } = "";

    public string CustomerGln { get; set; } = "";

    public IReadOnlyList<string> Attachments { get; }

    /// <summary>The attachment with the order lines. Choosing one proposes the file name pattern and the columns.</summary>
    public int? Attachment
    {
        get => field;
        set
        {
            field = value;
            Pattern = value is { } index ? Generalise(Attachments[index]) : "";
            var columns = Columns();
            // A header such as "Artikelmenge" names the quantity, not the item.
            QuantityColumn = columns.FirstOrDefault(c => c.Contains("menge", StringComparison.OrdinalIgnoreCase)) ?? "";
            ItemColumn = columns.FirstOrDefault(c => c != QuantityColumn && c.Contains("artikel", StringComparison.OrdinalIgnoreCase)) ?? "";

            // Labels of another PDF do not apply to this one.
            foreach (var name in _labels.Where(l => l.Value.InPdf).Select(l => l.Key).ToList())
            {
                _labels.Remove(name);
            }
        }
    }

    public string Pattern { get; set; } = "";

    public string ItemColumn { get; set; } = "";

    public string QuantityColumn { get; set; } = "";

    public string EndOfTable { get; set; } = "";

    public string Label(string field) => _labels.GetValueOrDefault(field).Label ?? "";

    public bool IsInPdf(string field) => _labels.GetValueOrDefault(field).InPdf;

    /// <summary>A label typed by hand. An empty one takes the field out again.</summary>
    public void SetLabel(string field, string label, bool inPdf)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (string.IsNullOrWhiteSpace(label))
        {
            _labels.Remove(field);
        }
        else
        {
            _labels[field] = (label.Trim(), inPdf && HasPdfItems);
        }
    }

    public bool HasPdfItems => Attachment is { } index && Attachments[index].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Takes the label from a clicked line: the text up to the colon, in the clicked run of text or the one before it.
    /// Returns the key of a message if nothing can be taken.
    /// </summary>
    public string? TakeLabel(string field, OrderCheckView view, int source, int line, int segment)
    {
        ArgumentNullException.ThrowIfNull(view);
        var document = view.Sources[source];
        var pdf = source > 0 && Attachment == source - 1 ? document.Pdf : null;
        if (source > 0 && pdf is null)
        {
            return "Partner_WrongSource";
        }

        var segments = pdf?.Segments(line)
            ?? document.Lines.Where(l => l.Number == line).Select(l => l.Text.Trim()).ToList();
        for (var i = Math.Min(segment, segments.Count - 1); i >= 0; i--)
        {
            var colon = segments[i].IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                SetLabel(field, segments[i][..(colon + 1)], pdf is not null);
                return null;
            }
        }

        return "Partner_NoColon";
    }

    /// <summary>The cells of the chosen attachment that could name a column.</summary>
    public IReadOnlyList<string> Columns()
    {
        if (Attachment is not { } index)
        {
            return [];
        }

        var file = _mail.Attachments[index];
        var delimiter = Delimiter();
        try
        {
            var cells = file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                ? _documents.ReadPdf(file.Content).SelectMany(l => l.Segments.Select(s => s.Text))
                : IsWorkbook(file.FileName)
                    ? _documents.ReadWorkbook(file.Content).SelectMany(s => s.Rows).SelectMany(r => r.Cells)
                    : Application.Extraction.CsvText.Parse(Text(file), delimiter).Take(1).SelectMany(r => r.Cells);
            return cells.Where(c => c.Length > 0 && !c.Contains(':', StringComparison.Ordinal)).Distinct().Take(200).ToList();
        }
        catch (Application.Documents.DocumentException)
        {
            return [];
        }
    }

    /// <summary>The profile as it stands, also while it is incomplete, to show what it reads.</summary>
    public PartnerProfile ToProfile()
    {
        var labels = _labels.Where(l => !l.Value.InPdf).ToDictionary(l => l.Key, l => l.Value.Label, StringComparer.Ordinal);
        var pdfLabels = _labels.Where(l => l.Value.InPdf).ToDictionary(l => l.Key, l => l.Value.Label, StringComparer.Ordinal);
        var items = new ItemSource(
            Pattern.Trim(),
            ItemColumn.Trim(),
            QuantityColumn.Trim(),
            new Dictionary<string, string>(),
            Delimiter(),
            pdfLabels.Count == 0 ? null : pdfLabels,
            string.IsNullOrWhiteSpace(EndOfTable) ? null : EndOfTable.Trim());
        return new(
            Id.Trim(),
            1,
            ProfileStage.Draft,
            [Sender.Trim()],
            CustomerNumber.Trim(),
            labels,
            items,
            [],
            CustomerGln: string.IsNullOrWhiteSpace(CustomerGln) ? null : CustomerGln.Trim());
    }

    /// <summary>
    /// What the window says below the example: a message about the last action, how many order lines are read and
    /// which, what is wrong with them and why the profile cannot be saved yet.
    /// </summary>
    public string Status(OrderCheckView view, string? message)
    {
        ArgumentNullException.ThrowIfNull(view);
        // The text stands below the fields to fill in, so it must stay short whatever the example contains.
        const int Shown = 6;
        const int ShownWarnings = 3;
        static string Short(string text) => text.Length <= 24 ? text : text[..23] + "…";
        var lines = new List<string>();
        if (message is not null)
        {
            lines.Add(message);
        }

        lines.Add(DesktopTexts.Format("Partner_Result", DesktopTexts.Get("Partner_Hint"), view.Items.Count));
        if (view.Items.Count > 0)
        {
            var items = view.Items.Take(Shown).Select(i =>
                $"{(i.ItemNumber.Length == 0 ? DesktopTexts.Get("Partner_NoNumber") : Short(i.ItemNumber))} × {(i.Quantity.Length == 0 ? "?" : i.Quantity)}");
            var list = string.Join(" · ", items);
            if (view.Items.Count > Shown)
            {
                list += " · " + DesktopTexts.Format("Partner_MoreItems", view.Items.Count - Shown);
            }

            lines.Add(DesktopTexts.Format("Partner_Items", list));
        }

        var warnings = view.ItemWarnings.Distinct().ToList();
        lines.AddRange(warnings.Take(ShownWarnings).Select(w => "⚠ " + (w.Length <= 100 ? w : w[..99] + "…")));
        if (warnings.Count > ShownWarnings)
        {
            lines.Add("⚠ " + DesktopTexts.Format("Partner_MoreWarnings", warnings.Count - ShownWarnings));
        }

        lines.AddRange(Problems(view).Select(p => "⚠ " + p));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Why the profile cannot be saved yet, in German. Empty if it can.</summary>
    public IReadOnlyList<string> Problems(OrderCheckView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var problems = new List<string>();
        var id = Id.Trim();
        var sender = Sender.Trim();
        if (!IdPattern().IsMatch(id) || id.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(DesktopTexts.Get("Problem_Id"));
        }
        else if (_configuration.Profiles.Select(p => p.Id).Concat((_configuration.BrokenProfiles ?? []).Select(b => b.Id))
            .Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add(DesktopTexts.Format("Problem_IdUsed", id));
        }

        if (sender.Length == 0)
        {
            problems.Add(DesktopTexts.Get("Problem_Sender"));
        }
        else if (_configuration.Profiles.FirstOrDefault(p => p.Matches(sender)) is { } other)
        {
            problems.Add(DesktopTexts.Format("Problem_SenderUsed", other.Id));
        }

        else if (_configuration.BrokenProfiles?.FirstOrDefault(b => b.Senders.Contains(sender, StringComparer.OrdinalIgnoreCase)) is { } broken)
        {
            problems.Add(DesktopTexts.Format("Problem_SenderUsed", broken.Id));
        }

        if (string.IsNullOrWhiteSpace(CustomerNumber) && string.IsNullOrWhiteSpace(CustomerGln))
        {
            problems.Add(DesktopTexts.Get("Problem_Customer"));
        }

        if (!string.IsNullOrWhiteSpace(CustomerGln) && !IsGln(CustomerGln.Trim()))
        {
            problems.Add(DesktopTexts.Get("Problem_Gln"));
        }

        if (Attachment is null || string.IsNullOrWhiteSpace(Pattern))
        {
            problems.Add(DesktopTexts.Get("Problem_Attachment"));
        }
        else if (string.IsNullOrWhiteSpace(ItemColumn) || string.IsNullOrWhiteSpace(QuantityColumn))
        {
            problems.Add(DesktopTexts.Get("Problem_Columns"));
        }
        else if (string.Equals(ItemColumn.Trim(), QuantityColumn.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(DesktopTexts.Get("Problem_SameColumn"));
        }
        else if (!view.Items.Any(i => i.ItemNumber.Length > 0))
        {
            problems.Add(DesktopTexts.Get("Problem_NoLines"));
        }

        return problems;
    }

    private char Delimiter()
    {
        if (Attachment is not { } index || IsWorkbook(Attachments[index]))
        {
            return ';';
        }

        var header = Text(_mail.Attachments[index]).Split('\n')[0];
        return Delimiters.MaxBy(d => header.Count(c => c == d));
    }

    // Only the header and its separators matter here, and those are plain characters in either encoding.
    private static string Text(Attachment file) => System.Text.Encoding.Latin1.GetString(file.Content.Span) is var latin
        && System.Text.Unicode.Utf8.IsValid(file.Content.Span)
            ? System.Text.Encoding.UTF8.GetString(file.Content.Span).TrimStart('\uFEFF')
            : latin;

    private static bool IsWorkbook(string name) =>
        name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".xls", StringComparison.OrdinalIgnoreCase);

    private static bool IsTable(string name) =>
        IsWorkbook(name) || name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

    // Numbers and dates in a file name change from order to order.
    private static string Generalise(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 ? name : Digits().Replace(name[..dot], "*") + name[dot..];
    }

    private static bool IsGln(string value) =>
        value.Length == 13
        && value.All(char.IsAsciiDigit)
        && value.Select((digit, index) => (digit - '0') * (index % 2 == 0 ? 1 : 3)).Sum() % 10 == 0;

    [GeneratedRegex("^[A-Za-z0-9_]{1,30}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\d+([-_. ]\d+)*")]
    private static partial Regex Digits();
}
