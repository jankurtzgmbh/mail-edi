using System.IO.Enumeration;
using System.Text;
using MailEdi.Application.Documents;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Application.Extraction;

/// <summary>
/// Picks the one attachment the profile names and reads it by its file type: PDF, Excel (xlsx, xls), otherwise CSV.
/// No file is picked if none or more than one fits.
/// </summary>
public static class AttachmentReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IReadOnlyList<OrderLine> Read(
        IReadOnlyList<Attachment> attachments,
        ItemSource source,
        IDocumentReader documents,
        Dictionary<string, ReadValue> values,
        List<Issue> issues,
        string? itemPattern = null)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(documents);
        var named = attachments
            .Where(a => FileSystemName.MatchesSimpleExpression(source.FileNamePattern, a.FileName))
            .ToList();
        if (named.Count == 0)
        {
            issues.Add(new(IssueCode.AttachmentMissing, source.FileNamePattern));
            return [];
        }

        var files = new List<(string Name, Content Content)>();
        foreach (var attachment in named)
        {
            try
            {
                var content = Open(attachment, source, documents, itemPattern);
                files.Add((attachment.FileName, content));

                // Positions on a scanned page would be missing from the order without anybody noticing.
                issues.AddRange(content.ScanPages.Select(page => new Issue(IssueCode.ScanPage, $"{attachment.FileName}, {page}")));
            }
            catch (DocumentException)
            {
                issues.Add(new(IssueCode.AttachmentUnreadable, attachment.FileName));
                return [];
            }
        }

        // Several names match: the columns decide which file counts.
        var fitting = files.Count == 1 ? files : files.Where(f => f.Content.Fits).ToList();
        if (fitting.Count != 1)
        {
            issues.Add(new(IssueCode.AttachmentAmbiguous, source.FileNamePattern));
            return [];
        }

        // A file with the name of an order must not vanish: a scan may hold one that cannot be read.
        issues.AddRange(files.Except(fitting).Select(f =>
            new Issue(f.Content.Empty ? IssueCode.AttachmentWithoutText : IssueCode.AttachmentIgnored, f.Name)));
        return fitting[0].Content.Read(values, issues);
    }

    private static Content Open(Attachment attachment, ItemSource source, IDocumentReader documents, string? itemPattern)
    {
        var name = attachment.FileName;
        var extension = name[(name.LastIndexOf('.') + 1)..].ToUpperInvariant();
        if (extension == "PDF")
        {
            var pdf = documents.ReadPdf(attachment.Content);
            return new(
                source.PdfLine is not null || PdfContentReader.HasTable(pdf, source),
                (values, issues) => PdfContentReader.Read(name, pdf, source, values, issues, itemPattern))
            {
                Empty = pdf.Count == 0,
                ScanPages = documents.ScanPages(attachment.Content),
            };
        }

        if (extension is "XLSX" or "XLS")
        {
            return OpenWorkbook(name, documents.ReadWorkbook(attachment.Content), source);
        }

        var rows = CsvText.Parse(Decode(attachment.Content.Span), source.Delimiter);
        return new(
            rows.Count > 0 && TableReader.IsHeader(rows[0].Cells, source),
            (values, issues) => TableReader.Read(name, rows, source, values, issues));
    }

    // The table may start below a title, on any sheet. Two sheets with such a table are ambiguous.
    private static Content OpenWorkbook(string name, IReadOnlyList<Sheet> sheets, ItemSource source)
    {
        var tables = sheets
            .Select(s => (Name: SheetSource(name, s, sheets.Count), Rows: s.Rows.SkipWhile(r => !TableReader.IsHeader(r.Cells, source)).ToList()))
            .Where(t => t.Rows.Count > 0)
            .ToList();
        return new(tables.Count > 0, (values, issues) =>
        {
            if (tables.Count == 1)
            {
                return TableReader.Read(tables[0].Name, tables[0].Rows, source, values, issues);
            }

            issues.Add(tables.Count == 0
                ? new(IssueCode.ColumnMissing, $"{source.ItemNumberColumn}, {source.QuantityColumn}")
                : new(IssueCode.AttachmentAmbiguous, name));
            return [];
        });
    }

    /// <summary>
    /// The source name of the values of a sheet: line numbers start again on every sheet, so a workbook with several
    /// needs the sheet in the name.
    /// </summary>
    public static string SheetSource(string fileName, Sheet sheet, int sheets)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return sheets == 1 ? fileName : $"{fileName} / {sheet.Name}";
    }

    /// <summary>UTF-8, otherwise Latin-1 as older export tools write it.</summary>
    private static string Decode(ReadOnlySpan<byte> content)
    {
        try
        {
            return StrictUtf8.GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(content);
        }
    }

    private sealed record Content(
        bool Fits,
        Func<Dictionary<string, ReadValue>, List<Issue>, IReadOnlyList<OrderLine>> Read)
    {
        /// <summary>A PDF without any text, such as a scanned page.</summary>
        public bool Empty { get; init; }

        /// <summary>The pages of a PDF that are only a picture.</summary>
        public IReadOnlyList<int> ScanPages { get; init; } = [];
    }
}
