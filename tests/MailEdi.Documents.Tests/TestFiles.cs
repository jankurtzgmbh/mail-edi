using System.IO.Compression;
using System.Security;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MailEdi.Documents.Tests;

/// <summary>Builds invented PDF and Excel files in memory.</summary>
internal static class TestFiles
{
    /// <summary>Each page is a list of texts with their position.</summary>
    public static byte[] Pdf(params (double X, double Y, string Text)[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var texts in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            foreach (var (x, y, text) in texts)
            {
                page.AddText(text, 10, new PdfPoint(x, y), font);
            }
        }

        return builder.Build();
    }

    /// <summary>A PDF of a page with text, a page that is only a picture and an empty page.</summary>
    public static byte[] PdfWithScanPage()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageSize.A4).AddText("Artikel", 10, new PdfPoint(50, 700), font);

        // One grey pixel stands for the scanned page.
        builder.AddPage(PageSize.A4).AddPng(
            Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR4nGNoAAAAggCBd81ytgAAAABJRU5ErkJggg=="),
            new PdfRectangle(0, 0, 595, 842));
        builder.AddPage(PageSize.A4);
        return builder.Build();
    }

    /// <summary>A string cell is stored as text, a number as number; a number with a format such as 000000 as such.</summary>
    public static byte[] Xlsx(params (string Name, object?[][] Rows)[] sheets)
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006";
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }

            var numbers = Enumerable.Range(1, sheets.Length).ToList();
            Add("[Content_Types].xml", $"""<Types xmlns="{Package}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/></Types>""");
            Add("_rels/.rels", $"""<Relationships xmlns="{Package}/relationships"><Relationship Id="rId1" Type="{Relations}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add("xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Relations}"><sheets>{string.Concat(numbers.Select(n => $"""<sheet name="{sheets[n - 1].Name}" sheetId="{n}" r:id="rId{n}"/>"""))}</sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", $"""<Relationships xmlns="{Package}/relationships">{string.Concat(numbers.Select(n => $"""<Relationship Id="rId{n}" Type="{Relations}/worksheet" Target="worksheets/sheet{n}.xml"/>"""))}<Relationship Id="rId99" Type="{Relations}/styles" Target="styles.xml"/></Relationships>""");
            Add("xl/styles.xml", $"""<styleSheet xmlns="{Main}"><numFmts count="2"><numFmt numFmtId="164" formatCode="000000"/><numFmt numFmtId="165" formatCode="000000;\\-000000"/></numFmts><cellXfs count="3"><xf numFmtId="0"/><xf numFmtId="164" applyNumberFormat="1"/><xf numFmtId="165" applyNumberFormat="1"/></cellXfs></styleSheet>""");
            foreach (var n in numbers)
            {
                var rows = sheets[n - 1].Rows.Select((cells, r) =>
                    $"""<row r="{r + 1}"{(cells is [Hide, ..] ? " hidden=\"1\"" : "")}>{string.Concat(cells.SkipWhile(v => v is Hide).Select((value, c) => Cell($"{(char)('A' + c)}{r + 1}", value)))}</row>""");
                Add($"xl/worksheets/sheet{n}.xml", $"""<worksheet xmlns="{Main}"><sheetData>{string.Concat(rows)}</sheetData></worksheet>""");
            }
        }

        return stream.ToArray();
    }

    private static string Cell(string reference, object? value) => value switch
    {
        null => "",
        string text => $"""<c r="{reference}" t="inlineStr"><is><t>{SecurityElement.Escape(text)}</t></is></c>""",
        Padded padded => FormattableString.Invariant($"""<c r="{reference}" s="{(padded.Sections ? 2 : 1)}"><v>{padded.Number}</v></c>"""),
        _ => FormattableString.Invariant($"""<c r="{reference}"><v>{value}</v></c>"""),
    };

    /// <summary>As first cell it hides its row.</summary>
    public sealed record Hide;

    /// <summary>A number shown with leading zeros.</summary>
    /// <summary>With <paramref name="Sections"/> the format has a second section for negative numbers.</summary>
    public sealed record Padded(int Number, bool Sections = false);
}
