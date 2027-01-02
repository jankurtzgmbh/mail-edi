namespace MailEdi.Desktop.Presentation;

/// <summary>How much attention a value needs. The screen always says it in words too, never by colour alone.</summary>
public enum FieldState
{
    Ok,
    Empty,
    Assumed,
    Missing,
}

/// <summary>A place in the original: the line <paramref name="Line"/> of the source <paramref name="Source"/>.</summary>
public sealed record Place(int Source, int Line, string Value);

public sealed record FieldRow(string Field, string Label, string Value, string Origin, FieldState State, Place? Place)
{
    /// <summary>The places beside <see cref="Place"/> if the value is joined from several.</summary>
    public IReadOnlyList<Place> FurtherPlaces { get; init; } = [];
}

/// <summary>One order line. The item number and the quantity may stand in different lines of the original.</summary>
public sealed record ItemRow(int Position, string ItemNumber, string Quantity, Place? Place, Place? QuantityPlace);

public sealed record SourceLine(int Number, string Text);

/// <summary>One part of the original that can be shown as text: the mail text or an attachment.</summary>
public sealed record SourceDocument(string Title, IReadOnlyList<SourceLine> Lines)
{
    /// <summary>Set for a PDF that can be read: its pages can be shown as pictures.</summary>
    public PdfSource? Pdf { get; init; }
}

/// <summary>Everything the order check screen shows. <paramref name="ImportFile"/> is null if the order is held.</summary>
public sealed record OrderCheckView(
    string Sender,
    string Subject,
    string? ProfileId,
    string Status,
    string Summary,
    IReadOnlyList<SourceDocument> Sources,
    IReadOnlyList<FieldRow> Fields,
    IReadOnlyList<ItemRow> Items,
    IReadOnlyList<string> Notes,
    string? ImportFile)
{
    /// <summary>The notes among <see cref="Notes"/> that are about the order lines.</summary>
    public IReadOnlyList<string> ItemWarnings { get; init; } = [];

    /// <summary>The files of the orders of a mail that holds several, otherwise empty.</summary>
    public IReadOnlyList<string> Orders { get; init; } = [];

    /// <summary>The one among <see cref="Orders"/> that is shown.</summary>
    public int Order { get; init; }

    /// <summary>The original to show first: the mail text, or the first attachment if the mail says nothing.</summary>
    public int FirstWithText()
    {
        var index = Sources.ToList().FindIndex(s => s.Lines.Any(l => !string.IsNullOrWhiteSpace(l.Text)));
        return Math.Max(0, index);
    }
}
