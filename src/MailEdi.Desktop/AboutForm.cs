using System.Reflection;
using MailEdi.Desktop.Presentation;

namespace MailEdi.Desktop;

/// <summary>Name, version and developer of the application.</summary>
internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        var assembly = typeof(AboutForm).Assembly;
        // The part after "+" is the commit, which is of no use to a reader.
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company;
        var copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright;

        // Controls are laid out in logical pixels; the form scales them to the screen when the layout is resumed.
        SuspendLayout();
        Text = DesktopTexts.Get("About_Title");
        Icon = AppIcon.Value;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        ClientSize = new(360, 300);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var logo = new PictureBox
        {
            Image = Image.FromStream(assembly.GetManifestResourceStream("jk-logo.png")!),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new(112, 112),
            Anchor = AnchorStyles.None,
            AccessibleName = company,
        };
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(16) };
        content.ColumnStyles.Add(new(SizeType.Percent, 100));
        content.Controls.Add(Line("MailEDI", new Font("Segoe UI", 14f, FontStyle.Bold)));
        content.Controls.Add(Line(DesktopTexts.Format("About_Version", version)));
        content.Controls.Add(logo);
        content.Controls.Add(Line(DesktopTexts.Format("About_Developer", company)));
        content.Controls.Add(Line(copyright));
        var close = new Button { Text = DesktopTexts.Get("Command_Close"), AutoSize = true, Anchor = AnchorStyles.None, DialogResult = DialogResult.Cancel, Margin = new(3, 16, 3, 3) };
        content.Controls.Add(close);
        Controls.Add(content);
        AcceptButton = close;
        CancelButton = close;
        ResumeLayout(false);
        PerformLayout();
    }

    private static Label Line(string text, Font? font = null)
    {
        var label = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.None, UseMnemonic = false };
        if (font is not null)
        {
            label.Font = font;
        }

        return label;
    }
}
