using MailEdi.Desktop.Presentation;

namespace MailEdi.Desktop;

/// <summary>The original as text, with the places of the recognised values marked. A click on a mark reports it.</summary>
internal sealed class SourceView : ScrollableControl
{
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    private readonly List<(Rectangle Area, Place Place)> _marks = [];
    private SourceDocument? _document;
    private IReadOnlyList<Place> _places = [];
    private Place? _selected;

    public SourceView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        BackColor = Color.White;
    }

    public event EventHandler<Place>? PlaceClicked;

    public event EventHandler<LineClick>? LineClicked;

    public void Show(SourceDocument? document, IReadOnlyList<Place> places, Place? selected)
    {
        _document = document;
        _places = places;
        _selected = selected;
        var lineHeight = Font.Height + LogicalToDeviceUnits(6);
        var width = document?.Lines.Select(l => TextRenderer.MeasureText(l.Text, Font, Size.Empty, Flags).Width).DefaultIfEmpty(0).Max() ?? 0;
        AutoScrollMinSize = new(width + LogicalToDeviceUnits(24), ((document?.Lines.Count ?? 0) * lineHeight) + LogicalToDeviceUnits(16));
        if (selected is not null && document is not null)
        {
            var index = document.Lines.ToList().FindIndex(l => l.Number == selected.Line);
            if (index >= 0)
            {
                AutoScrollPosition = new(0, Math.Max(0, (index * lineHeight) - (ClientSize.Height / 2)));
            }
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _marks.Clear();
        if (_document is null)
        {
            return;
        }

        var lineHeight = Font.Height + LogicalToDeviceUnits(6);
        var left = LogicalToDeviceUnits(12) + AutoScrollPosition.X;
        var top = LogicalToDeviceUnits(8) + AutoScrollPosition.Y;
        foreach (var line in _document.Lines)
        {
            foreach (var place in _places.Where(p => p.Line == line.Number && p.Value.Length > 0).Distinct())
            {
                var start = line.Text.IndexOf(place.Value, StringComparison.Ordinal);
                if (start < 0)
                {
                    continue;
                }

                var before = TextRenderer.MeasureText(e.Graphics, line.Text[..start], Font, Size.Empty, Flags).Width;
                var size = TextRenderer.MeasureText(e.Graphics, place.Value, Font, Size.Empty, Flags);
                var area = new Rectangle(left + before - 2, top, size.Width + 4, lineHeight - 2);
                var selected = place == _selected;
                using var fill = new SolidBrush(selected ? Color.FromArgb(183, 211, 238) : Color.FromArgb(220, 235, 248));
                using var frame = new Pen(Color.FromArgb(0, 95, 184), selected ? 2 : 1);
                e.Graphics.FillRectangle(fill, area);
                e.Graphics.DrawRectangle(frame, area);
                _marks.Add((area, place));
            }

            TextRenderer.DrawText(e.Graphics, line.Text, Font, new Point(left, top + 2), Color.Black, Flags);
            top += lineHeight;
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        var lineHeight = Font.Height + LogicalToDeviceUnits(6);
        var y = e.Y - AutoScrollPosition.Y - LogicalToDeviceUnits(8);
        var index = y < 0 ? -1 : y / lineHeight;
        if (_document is not null && index >= 0 && index < _document.Lines.Count)
        {
            LineClicked?.Invoke(this, new(_document.Lines[index].Number, 0));
        }

        var hit = _marks.FirstOrDefault(m => m.Area.Contains(e.Location));
        if (hit.Place is not null)
        {
            PlaceClicked?.Invoke(this, hit.Place);
        }
    }
}
