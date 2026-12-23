namespace MailEdi.Application.Documents;

/// <summary>One row of a table. <paramref name="Line"/> is its place in the file.</summary>
public sealed record TableRow(int Line, IReadOnlyList<string> Cells);

/// <summary>One visible sheet of a workbook, without its empty rows.</summary>
public sealed record Sheet(string Name, IReadOnlyList<TableRow> Rows);

/// <summary>A run of text of one PDF line that is set apart from its neighbours. Positions are horizontal, in points.</summary>
public sealed record PdfSegment(double Left, double Right, string Text);

/// <summary>One line of a PDF, top to bottom. <paramref name="Number"/> counts across all pages.</summary>
public sealed record PdfLine(int Number, int Page, IReadOnlyList<PdfSegment> Segments);
