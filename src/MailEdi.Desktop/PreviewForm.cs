using MailEdi.Desktop.Presentation;

namespace MailEdi.Desktop;

/// <summary>
/// Shows the import file, laid out in lines for reading. It offers no way to save or send it.
/// </summary>
internal sealed class PreviewForm : Form
{
    public PreviewForm(string content)
    {
        // Controls are laid out in logical pixels; the form scales them to the screen when the layout is resumed.
        SuspendLayout();
        Text = DesktopTexts.Get("Preview_Title");
        Icon = AppIcon.Value;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        ClientSize = new(820, 600);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var text = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9.5f),
            BackColor = Color.White,
            Text = ImportFileText.Readable(content).ReplaceLineEndings("\r\n"),
            AccessibleName = DesktopTexts.Get("Preview_Title"),
        };
        text.Select(0, 0);
        var close = new Button { Text = DesktopTexts.Get("Command_Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new(8),
        };
        buttons.Controls.Add(close);
        Controls.Add(text);
        Controls.Add(buttons);
        CancelButton = close;
        ResumeLayout(false);
        PerformLayout();
    }
}
