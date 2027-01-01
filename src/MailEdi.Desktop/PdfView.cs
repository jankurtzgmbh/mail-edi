using System.Drawing.Drawing2D;
using System.Runtime.InteropServices.WindowsRuntime;
using MailEdi.Desktop.Presentation;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MailEdi.Desktop;

/// <summary>
/// The pages of a PDF as pictures, drawn by Windows (docs/adr/0002), with the places of the recognised values marked.
/// The pages fill the width; Ctrl with plus, minus, 0 or the mouse wheel changes the size. This is the only class
/// that uses the PDF interface of Windows.
/// </summary>
internal sealed class PdfView : ScrollableControl
{
    private const int MaxFileBytes = 20 * 1024 * 1024;
    private const int MaxPages = 30;
    private string? _note;
    private const int MaxWidth = 2000;
    private const double MaxShape = 4;

    private readonly List<(Rectangle Area, Place Place)> _marks = [];
    private readonly List<Bitmap> _pages = [];
    private PdfSource? _document;
    private IReadOnlyList<Place> _places = [];
    private Place? _selected;
    private double _zoom = 1;
    private int _drawnWidth;
    private int _version;
    private Task _drawing = Task.CompletedTask;

    public PdfView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        BackColor = Color.FromArgb(200, 200, 200);
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    public event EventHandler<Place>? PlaceClicked;

    public event EventHandler<LineClick>? LineClicked;

    private int Gap => LogicalToDeviceUnits(8);

    private int PageWidth => Math.Clamp(
        (int)((Width - SystemInformation.VerticalScrollBarWidth - (2 * Gap)) * _zoom), 100, MaxWidth);

    /// <exception cref="Exception">Windows cannot draw the file (damaged, protected, too large).</exception>
    public async Task ShowAsync(PdfSource document, IReadOnlyList<Place> places, Place? selected)
    {
        // Every new reading of the mail brings a new object for the same file. Its pages stay as drawn, so that
        // a click does not throw the view back to the top.
        var changed = _document is null || !document.Content.Span.SequenceEqual(_document.Content.Span);
        _document = document;
        _places = places;
        _selected = selected;
        if (changed)
        {
            _drawnWidth = 0;
            Clear();
        }

        if (_drawnWidth != PageWidth)
        {
            _drawnWidth = PageWidth;
            _drawing = DrawPagesAsync(document, _drawnWidth, ++_version);
        }

        await _drawing;
        ScrollToSelected();
        Invalidate();
    }

    private async Task DrawPagesAsync(PdfSource document, int width, int version)
    {
        if (document.Content.Length > MaxFileBytes)
        {
            throw new InvalidDataException("The file is too large to show.");
        }

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(document.Content.ToArray().AsBuffer());
        stream.Seek(0);
        var pdf = await PdfDocument.LoadFromStreamAsync(stream);
        var pages = new List<Bitmap>();
        for (uint index = 0; index < Math.Min(pdf.PageCount, MaxPages); index++)
        {
            using var page = pdf.GetPage(index);
            var shape = page.Size.Height / page.Size.Width;
            if (shape > MaxShape)
            {
                throw new InvalidDataException("A page is too long to show.");
            }

            using var output = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(output, new PdfPageRenderOptions
            {
                DestinationWidth = (uint)width,
                DestinationHeight = (uint)Math.Max(1, width * shape),
            });
            output.Seek(0);
            using var picture = output.AsStreamForRead();
            using var decoded = Image.FromStream(picture);
            pages.Add(Sized(decoded, width, (int)Math.Max(1, width * shape)));
        }

        // Another file or size was asked for while this one was drawn.
        if (version != _version || IsDisposed)
        {
            pages.ForEach(p => p.Dispose());
            return;
        }

        Clear();
        _pages.AddRange(pages);
        _note = pdf.PageCount > MaxPages ? DesktopTexts.Format("Pdf_MorePages", MaxPages, pdf.PageCount) : null;
        var noteHeight = _note is null ? 0 : Font.Height + Gap;
        AutoScrollMinSize = new(width + (2 * Gap), pages.Sum(p => p.Height + Gap) + Gap + noteHeight);
        Invalidate();
    }

    // Windows may draw larger than asked for on a scaled screen; the picture gets exactly the size it is shown in.
    private static Bitmap Sized(Image drawn, int width, int height)
    {
        var picture = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(picture);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(drawn, 0, 0, width, height);
        return picture;
    }

    private void Clear()
    {
        _pages.ForEach(p => p.Dispose());
        _pages.Clear();
        _marks.Clear();
        _note = null;
        AutoScrollMinSize = Size.Empty;
        Invalidate();
    }

    // The rectangle of an area on the drawn pages, without the scroll position.
    private Rectangle? OnScreen(PageArea area)
    {
        if (area.Page > _pages.Count)
        {
            return null;
        }

        var picture = _pages[area.Page - 1];
        var scale = picture.Width / area.PageWidth;

        // Marks only where Windows shows the page in the shape the text was read from.
        if (Math.Abs((picture.Height / scale) - area.PageHeight) > 2)
        {
            return null;
        }

        var top = Gap + _pages.Take(area.Page - 1).Sum(p => p.Height + Gap);
        return Rectangle.FromLTRB(
            Gap + (int)(area.Left * scale) - 2,
            top + (int)(area.Top * scale) - 2,
            Gap + (int)Math.Ceiling(area.Right * scale) + 2,
            top + (int)Math.Ceiling(area.Bottom * scale) + 2);
    }

    private void ScrollToSelected()
    {
        if (_selected is not null && _document?.Find(_selected) is { } area && OnScreen(area) is { } target)
        {
            var visible = new Rectangle(-AutoScrollPosition.X, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height);
            if (!visible.Contains(target))
            {
                AutoScrollPosition = new(Math.Max(0, target.Right - ClientSize.Width), Math.Max(0, target.Top - (ClientSize.Height / 3)));
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _marks.Clear();
        var top = Gap + AutoScrollPosition.Y;
        foreach (var page in _pages)
        {
            e.Graphics.DrawImage(page, Gap + AutoScrollPosition.X, top, page.Width, page.Height);
            top += page.Height + Gap;
        }

        if (_note is not null)
        {
            TextRenderer.DrawText(e.Graphics, _note, Font, new Point(Gap + AutoScrollPosition.X, top), ForeColor);
        }

        foreach (var place in _places.Distinct())
        {
            if (_document?.Find(place) is not { } area || OnScreen(area) is not { } target)
            {
                continue;
            }

            target.Offset(AutoScrollPosition);
            var selected = place == _selected;
            using var fill = new SolidBrush(Color.FromArgb(selected ? 72 : 36, 0, 95, 184));
            using var frame = new Pen(Color.FromArgb(0, 95, 184), selected ? 3 : 1);
            e.Graphics.FillRectangle(fill, target);
            e.Graphics.DrawRectangle(frame, target);
            _marks.Add((target, place));
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        ReportLine(e.Location);
        var hit = _marks.FirstOrDefault(m => m.Area.Contains(e.Location));
        if (hit.Place is not null)
        {
            PlaceClicked?.Invoke(this, hit.Place);
        }
    }

    private void ReportLine(Point point)
    {
        var top = Gap + AutoScrollPosition.Y;
        for (var page = 0; page < _pages.Count; page++)
        {
            var picture = _pages[page];
            if (point.Y >= top && point.Y < top + picture.Height && _document is not null)
            {
                // The same scale as for the marks; pages of one file are normally of one width.
                var width = _document.PageWidth(page + 1);
                if (width > 0)
                {
                    var scale = picture.Width / width;
                    if (_document.At(page + 1, (point.X - Gap - AutoScrollPosition.X) / scale, (point.Y - top) / scale) is { } hit)
                    {
                        LineClicked?.Invoke(this, new(hit.Line, hit.Segment));
                    }
                }

                return;
            }

            top += picture.Height + Gap;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys == Keys.Control)
        {
            Zoom(e.Delta > 0 ? _zoom * 1.25 : _zoom / 1.25);
            return;
        }

        base.OnMouseWheel(e);
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = LogicalToDeviceUnits(60);
        var x = -AutoScrollPosition.X;
        var y = -AutoScrollPosition.Y;
        switch (e.KeyData)
        {
            case Keys.Control | Keys.Oemplus or Keys.Control | Keys.Add:
                Zoom(_zoom * 1.25);
                break;
            case Keys.Control | Keys.OemMinus or Keys.Control | Keys.Subtract:
                Zoom(_zoom / 1.25);
                break;
            case Keys.Control | Keys.D0 or Keys.Control | Keys.NumPad0:
                Zoom(1);
                break;
            case Keys.Up:
                AutoScrollPosition = new(x, y - step);
                break;
            case Keys.Down:
                AutoScrollPosition = new(x, y + step);
                break;
            case Keys.PageUp:
                AutoScrollPosition = new(x, y - ClientSize.Height);
                break;
            case Keys.PageDown:
                AutoScrollPosition = new(x, y + ClientSize.Height);
                break;
            default:
                return;
        }

        e.Handled = true;
        Invalidate();
    }

    protected override async void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        await RedrawAsync();
    }

    private async void Zoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.5, 4);
        await RedrawAsync();
    }

    // The same file in another size. A failure here keeps the picture that is already there.
    private async Task RedrawAsync()
    {
        if (_document is null || Parent is null || _pages.Count == 0 || _drawnWidth == PageWidth)
        {
            return;
        }

        try
        {
            await ShowAsync(_document, _places, _selected);
        }
#pragma warning disable CA1031 // See above: the first drawing reports a file that cannot be shown.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _drawnWidth = 0;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _version++;
            Clear();
        }

        base.Dispose(disposing);
    }
}
