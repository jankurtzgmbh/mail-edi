namespace MailEdi.Desktop;

/// <summary>A click on a line of the original, and on which of its runs of text.</summary>
internal sealed record LineClick(int Line, int Segment);
