namespace MailEdi.Application.Documents;

/// <summary>One row of a table. <paramref name="Line"/> is its place in the file.</summary>
public sealed record TableRow(int Line, IReadOnlyList<string> Cells)
{
    /// <summary>A row that Excel does not show, hidden by hand or by a filter.</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// Set by a reader that knows which row ends the table, for example because it has reordered the cells. Null if the
    /// cells decide.
    /// </summary>
    public bool? EndsTable { get; init; }

    /// <summary>The line of the item number, if it stands below the row.</summary>
    public int? ItemLine { get; init; }
}

/// <summary>One visible sheet of a workbook, without its empty rows.</summary>
public sealed record Sheet(string Name, IReadOnlyList<TableRow> Rows);

/// <summary>A run of text of one PDF line that is set apart from its neighbours. Positions are horizontal, in points.</summary>
public sealed record PdfSegment(double Left, double Right, string Text)
{
    /// <summary>The words of the run with their own places, to show where a value stands.</summary>
    public IReadOnlyList<PdfWord> Words { get; init; } = [];
}

/// <summary>One word and its horizontal place, in points.</summary>
public sealed record PdfWord(double Left, double Right, string Text);

/// <summary>
/// Where a line stands on its page, in points from the upper left corner of the page as it is shown.
/// </summary>
public sealed record PdfLinePlace(double Top, double Bottom, double PageWidth, double PageHeight);

/// <summary>One line of a PDF, top to bottom. <paramref name="Number"/> counts across all pages.</summary>
public sealed record PdfLine(int Number, int Page, IReadOnlyList<PdfSegment> Segments)
{
    /// <summary>Null if the place cannot be told reliably, for example on a turned page.</summary>
    public PdfLinePlace? Place { get; init; }
}
