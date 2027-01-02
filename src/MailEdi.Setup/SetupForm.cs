using System.Diagnostics;
using MailEdi.Setup.Core;
using MailEdi.Setup.Resources;
using MailEdi.Storage.Files;

namespace MailEdi.Setup;

/// <summary>One window: the choices on top, the buttons in the order they are used, and what happened below.</summary>
internal sealed class SetupForm : Form
{
    private readonly Setup _setup = new();
    private readonly TextBox _source = new() { Dock = DockStyle.Fill };
    private readonly TextBox _import = new() { Dock = DockStyle.Fill };
    private readonly TextBox _trial = new() { Dock = DockStyle.Fill };
    private readonly TextBox _profiles = new() { Dock = DockStyle.Fill };
    private readonly TextBox _certificate = new() { Dock = DockStyle.Fill };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Width = 240 };
    private readonly NumericUpDown _interval = new() { Minimum = 1, Maximum = 1440, Value = 5, Width = 80 };
    private readonly DateTimePicker _since = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm", Width = 180, ShowCheckBox = true };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Fill, AutoSize = true };

    public SetupForm()
    {
        Text = Messages.Get("Title");
        Icon = AppIcon.Value;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(680, 730);
        MinimumSize = new Size(600, 670);
        StartPosition = FormStartPosition.CenterScreen;

        _trial.Text = Path.Combine(_setup.Paths.Data, "trial");
        // Unchecked keeps the date in use, which is what an update wants.
        _since.Checked = !_setup.IsInstalled;
        Shown += async (_, _) => await FillAsync();

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        AddFolder(table, _setup.IsInstalled ? "Label_SourceKeep" : "Label_Source", _source);
        AddFolder(table, "Label_Profiles", _profiles);
        AddFolder(table, "Label_Import", _import);
        AddFile(table, "Label_Certificate", _certificate);
        AddRow(table, "Label_Password", _password);
        AddFolder(table, "Label_Trial", _trial);
        AddRow(table, "Label_Interval", _interval);
        AddRow(table, "Label_Since", _since);

        AddButton("Button_Install", () => _setup.InstallAsync(Request(), CancellationToken.None), "Status_Installing");
        AddButton("Button_Test", () => _setup.TestAsync(CancellationToken.None), "Status_Testing");
        AddButton("Button_Start", () => Task.Run(_setup.Start), null);
        AddButton("Button_Remove", Remove, null);
        AddButton("Button_Licences", Licences, null);
        table.Controls.Add(_buttons);
        table.SetColumnSpan(_buttons, 2);

        table.Controls.Add(_log);
        table.SetColumnSpan(_log, 2);
        table.RowStyles.Clear();
        for (var row = 0; row < table.Controls.Count; row++)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        // The log takes the rest of the window.
        table.RowCount = table.GetRow(_log) + 1;
        table.RowStyles[table.RowCount - 1] = new RowStyle(SizeType.Percent, 100);
        Controls.Add(table);
    }

    private async Task FillAsync()
    {
        if (!_setup.IsInstalled)
        {
            return;
        }

        try
        {
            var installed = await _setup.InstalledSettingsAsync(CancellationToken.None);
            _import.Text = installed.Import;
            _trial.Text = installed.Trial;
            _interval.Value = installed.IntervalMinutes;
            _profiles.Text = installed.Profiles ?? "";
        }
        catch (ConfigurationException exception)
        {
            _log.Text = $"{Messages.Get("Error_Prefix")} {exception.Message}";
        }
    }

    private InstallRequest Request() => new(
        _source.Text.Trim().Length == 0 ? null : _source.Text.Trim(),
        _import.Text.Trim(),
        _trial.Text.Trim(),
        (int)_interval.Value,
        _since.Checked
            ? new DateTimeOffset(_since.Value.Year, _since.Value.Month, _since.Value.Day, _since.Value.Hour, _since.Value.Minute, 0,
                TimeZoneInfo.Local.GetUtcOffset(_since.Value))
            : null,
        _certificate.Text.Trim().Length == 0 ? null : new CertificateFile(_certificate.Text.Trim(), _password.Text),
        _profiles.Text.Trim().Length == 0 ? null : _profiles.Text.Trim());

    private static void AddFile(TableLayoutPanel table, string label, TextBox box) =>
        AddPath(table, label, box, () =>
        {
            using var dialog = new OpenFileDialog { Filter = Messages.Get("Filter_Certificate") };
            return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
        });

    private Task<string> Remove() =>
        MessageBox.Show(this, Messages.Get("Confirm_Remove"), Text, MessageBoxButtons.YesNo) == DialogResult.Yes
            ? Task.Run(_setup.Remove)
            : Task.FromResult("");

    private static Task<string> Licences()
    {
        var folder = Setup.ExtractLicences();
        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        return Task.FromResult(folder);
    }

    private static void AddRow(TableLayoutPanel table, string label, Control control)
    {
        var caption = new Label { Text = Messages.Get(label), AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        table.Controls.Add(caption);
        table.SetColumnSpan(caption, 2);
        table.Controls.Add(control);
        table.SetColumnSpan(control, 2);
    }

    private static void AddFolder(TableLayoutPanel table, string label, TextBox box) =>
        AddPath(table, label, box, () =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = box.Text };
            return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
        });

    private static void AddPath(TableLayoutPanel table, string label, TextBox box, Func<string?> choose)
    {
        var caption = new Label { Text = Messages.Get(label), AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
        table.Controls.Add(caption);
        table.SetColumnSpan(caption, 2);
        table.Controls.Add(box);
        var browse = new Button { Text = Messages.Get("Button_Browse"), AutoSize = true };
        browse.Click += (_, _) => box.Text = choose() ?? box.Text;
        table.Controls.Add(browse);
    }

    private void AddButton(string label, Func<Task<string>> action, string? status)
    {
        var button = new Button { Text = Messages.Get(label), AutoSize = true, Margin = new Padding(0, 12, 8, 8) };
        button.Click += async (_, _) =>
        {
            _buttons.Enabled = false;
            UseWaitCursor = true;
            _log.Text = status is null ? "" : Messages.Get(status);
            try
            {
                _log.Text = await action();
            }
#pragma warning disable CA1031 // Whatever goes wrong is shown to the administrator.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                _log.Text = $"{Messages.Get("Error_Prefix")} {exception.Message}";
            }
            finally
            {
                UseWaitCursor = false;
                _buttons.Enabled = true;
            }
        };
        _buttons.Controls.Add(button);
    }
}
