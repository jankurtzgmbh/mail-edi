using MailEdi.Application.Mails;
using MailEdi.Application.Profiles;
using MailEdi.Desktop.Presentation;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;

namespace MailEdi.Desktop;

/// <summary>The order check: the original on the left, what was read from it on the right (specification section 8).</summary>
internal sealed class MainForm : Form
{
    private readonly DesktopSettings _settings;
    private readonly ComboBox _profiles = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly ComboBox _orders = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Visible = false };
    private readonly Label _orderLabel = new() { Text = DesktopTexts.Get("Label_Order"), AutoSize = true, Margin = new(12, 8, 0, 0), Visible = false };
    private readonly Button _open = Command("Command_OpenMail");
    private readonly Button _recheck = Command("Command_Recheck");
    private readonly Button _preview = Command("Command_ImportFile");
    private readonly Button _partner = Command("Command_NewPartner");
    private readonly Label _header = new() { AutoSize = true, Dock = DockStyle.Top, Padding = new(0, 0, 0, 4) };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly SourceView _source = new() { Dock = DockStyle.Fill, AccessibleName = DesktopTexts.Get("Group_Original") };
    private readonly PdfView _pdf = new() { Dock = DockStyle.Fill, AccessibleName = DesktopTexts.Get("Group_Original") };
    private readonly DataGridView _fields = Grid("Group_Values", ("Column_Field", 24), ("Column_Value", 40), ("Column_Origin", 36));
    private readonly DataGridView _items = Grid("Group_Items", ("Column_Position", 12), ("Column_Item", 68), ("Column_Quantity", 20));
    private readonly ListBox _notes = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = DesktopTexts.Get("Group_Notes") };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(8, 4, 8, 6), UseMnemonic = false };

    private Configuration? _configuration;
    private InboundMail? _mail;
    private OrderCheckView? _view;
    private bool _filling;
    private string? _folder;
    private readonly HashSet<PdfSource> _unshown = [];

    public MainForm(DesktopSettings settings)
    {
        _settings = settings;

        // Controls are laid out in logical pixels; the form scales them to the screen when the layout is resumed.
        SuspendLayout();
        Text = DesktopTexts.Get("Window_Title");
        Icon = AppIcon.Value;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        ClientSize = new(1264, 720);
        MinimumSize = new(1000, 600);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;

        var file = new ToolStripMenuItem(DesktopTexts.Get("Menu_File"));
        file.DropDownItems.Add(new ToolStripMenuItem(DesktopTexts.Get("Command_OpenMail"), null, async (_, _) => await ChooseMailAsync()) { ShortcutKeys = Keys.Control | Keys.O });
        file.DropDownItems.Add(new ToolStripMenuItem(DesktopTexts.Get("Command_ChooseConfig"), null, async (_, _) => await ChooseConfigurationAsync()));
        file.DropDownItems.Add(new ToolStripMenuItem(DesktopTexts.Get("Command_Exit"), null, (_, _) => Close()));
        var menu = new MenuStrip();
        var help = new ToolStripMenuItem(DesktopTexts.Get("Menu_Help"));
        help.DropDownItems.Add(new ToolStripMenuItem(DesktopTexts.Get("Command_About"), null, (_, _) => ShowAbout()));
        menu.Items.Add(file);
        menu.Items.Add(help);
        MainMenuStrip = menu;

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new(6, 4, 6, 4), WrapContents = false };
        _profiles.AccessibleName = DesktopTexts.Get("Label_Profile");
        _profiles.Margin = new(3, 4, 3, 3);
        _orders.AccessibleName = DesktopTexts.Get("Label_Order");
        _orders.Margin = new(3, 4, 3, 3);
        toolbar.Controls.AddRange([
            _open,
            new Label { Text = DesktopTexts.Get("Label_Profile"), AutoSize = true, Margin = new(12, 8, 0, 0) },
            _profiles, _orderLabel, _orders, _recheck, _preview, _partner]);

        var original = new Panel { Dock = DockStyle.Fill };
        original.Controls.Add(_tabs);
        original.Controls.Add(_header);

        var values = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        values.RowStyles.Add(new(SizeType.Percent, 62));
        values.RowStyles.Add(new(SizeType.Percent, 23));
        values.RowStyles.Add(new(SizeType.Percent, 15));
        values.Controls.Add(Frame("Group_Values", _fields), 0, 0);
        values.Controls.Add(Frame("Group_Items", _items), 0, 1);
        values.Controls.Add(Frame("Group_Notes", _notes), 0, 2);

        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new(6, 0, 6, 0) };
        columns.ColumnStyles.Add(new(SizeType.Percent, 44));
        columns.ColumnStyles.Add(new(SizeType.Percent, 56));
        columns.Controls.Add(Frame("Group_Original", original), 0, 0);
        columns.Controls.Add(values, 1, 0);

        Controls.Add(columns);
        Controls.Add(toolbar);
        Controls.Add(menu);
        Controls.Add(_status);

        _open.Click += async (_, _) => await ChooseMailAsync();
        _recheck.Click += async (_, _) => await RecheckAsync();
        _preview.Click += (_, _) => ShowPreview();
        _partner.Click += async (_, _) => await NewPartnerAsync();
        _profiles.SelectedIndexChanged += (_, _) => Check();
        _orders.SelectedIndexChanged += (_, _) => Check(_orders.SelectedIndex);
        _tabs.SelectedIndexChanged += (_, _) => ShowSource(null);
        _source.PlaceClicked += (_, place) => SelectRow(place);
        _pdf.PlaceClicked += (_, place) => SelectRow(place);
        _fields.SelectionChanged += (_, _) => ShowSelected(_fields);
        _items.SelectionChanged += (_, _) => ShowSelected(_items);
        DragEnter += (_, e) => e.Effect = DroppedMail(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        DragDrop += async (_, e) =>
        {
            if (DroppedMail(e) is { } path)
            {
                await OpenMailAsync(path);
            }
        };
        Fill(null);
        ResumeLayout(false);
        PerformLayout();
    }

    public async Task StartAsync(string? configurationFolder, string? mailPath)
    {
        var folder = ConfigurationFolder.AtStart(configurationFolder, AppContext.BaseDirectory, _settings.ConfigurationFolder);
        if (folder is not null)
        {
            await LoadConfigurationAsync(folder);
        }

        if (mailPath is not null)
        {
            await OpenMailAsync(mailPath);
        }
    }

    internal async Task LoadConfigurationAsync(string folder)
    {
        try
        {
            _configuration = await ConfigurationLoader.LoadAsync(folder, CancellationToken.None);
        }
        catch (Exception exception) when (exception is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            ShowError("Error_Configuration", exception);
            return;
        }

        _folder = Path.GetFullPath(folder);
        _settings.ConfigurationFolder = _folder;
        _filling = true;
        _profiles.Items.Clear();
        _profiles.Items.Add(new ProfileChoice(null));
        _profiles.Items.AddRange([.. _configuration.Profiles.Select(p => new ProfileChoice(p))]);
        _profiles.SelectedIndex = 0;
        _filling = false;
        Check();
        ReportBrokenProfiles();
    }

    // The other partners work; this says which do not, and why.
    private void ReportBrokenProfiles()
    {
        if (_configuration?.BrokenProfiles is not { Count: > 0 } broken)
        {
            return;
        }

        var text = string.Join(Environment.NewLine, broken.Select(b => $"{b.Id}: {b.Problem}"));
        MessageBox.Show(this, DesktopTexts.Format("Profiles_Broken", text), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    internal async Task OpenMailAsync(string path)
    {
        try
        {
            _mail = new MimeMailParser().Parse(await File.ReadAllBytesAsync(path));
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
        {
            ShowError("Error_Mail", exception);
            return;
        }

        Check();
    }

    /// <summary>Completes when the PDF page that was asked for last is drawn.</summary>
    internal Task Rendering { get; private set; } = Task.CompletedTask;

    internal void SelectField(string field)
    {
        var row = _fields.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag is FieldRow f && f.Field == field);
        if (row is not null)
        {
            _fields.CurrentCell = row.Cells[0];
            row.Selected = true;
            ShowSelected(_fields);
        }
    }

    private void Check(int order = 0)
    {
        if (_filling)
        {
            return;
        }

        if (_configuration is null || _mail is null)
        {
            Fill(null);
            return;
        }

        try
        {
            var check = new OrderCheck(_configuration, new DocumentReader(), new SalesOrderXmlExporter(_configuration.ErpFormat, SharedTexts.Issue));
            Fill(check.Check(_mail, (_profiles.SelectedItem as ProfileChoice)?.Profile, order));
        }
#pragma warning disable CA1031 // The window reports every unexpected error instead of closing.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            ShowError("Error_Mail", exception);
            Fill(null);
        }
    }

    private void Fill(OrderCheckView? view)
    {
        _view = view;
        _filling = true;
        _orders.Items.Clear();
        _orders.Items.AddRange([.. view?.Orders.Select((file, i) => DesktopTexts.Format("Order_Of", i + 1, view.Orders.Count, file)) ?? []]);
        _orders.SelectedIndex = _orders.Items.Count == 0 ? -1 : view!.Order;
        _orders.Visible = _orderLabel.Visible = _orders.Items.Count > 0;
        _header.Text = view is null ? "" : DesktopTexts.Format("Mail_Header", view.Sender, view.Subject).ReplaceLineEndings();
        _header.UseMnemonic = false;
        // The one source view moves to the selected page; it must not be disposed with a page that goes away.
        _source.Parent = null;
        _pdf.Parent = null;
        _tabs.TabPages.Clear();
        _fields.Rows.Clear();
        _items.Rows.Clear();
        _notes.Items.Clear();
        _preview.Enabled = view?.ImportFile is not null;
        _recheck.Enabled = _configuration is not null && _mail is not null;
        _partner.Enabled = _configuration is not null && _mail is { IsReply: false };
        _status.Text = view is null
            ? DesktopTexts.Get(_configuration is null ? "Empty_NoConfiguration" : "Empty_NoMail")
            : $"{view.Status} · {view.Summary}";
        if (view is not null)
        {
            _tabs.TabPages.AddRange([.. view.Sources.Select(s => new TabPage(s.Title) { UseVisualStyleBackColor = true })]);
            _tabs.SelectedIndex = view.FirstWithText();
            foreach (var field in view.Fields)
            {
                var (value, colour) = field.State switch
                {
                    FieldState.Missing => ($"⛔ {(field.Value.Length == 0 ? DesktopTexts.Get("State_Missing") : field.Value)}", Color.FromArgb(196, 43, 28)),
                    FieldState.Assumed => ($"⚠ {field.Value} ({DesktopTexts.Get("State_Assumed")})", Color.FromArgb(138, 83, 0)),
                    _ => (field.Value, Color.Black),
                };
                var row = _fields.Rows[_fields.Rows.Add(field.Label, value, field.Origin)];
                row.Tag = field;
                row.Cells[1].Style.ForeColor = colour;
                row.Cells[1].Style.SelectionForeColor = colour;
            }

            foreach (var item in view.Items)
            {
                _items.Rows[_items.Rows.Add(item.Position, item.ItemNumber, item.Quantity)].Tag = item;
            }

            _notes.Items.AddRange([.. view.Notes.Select(n => "⚠ " + n)]);
        }

        _fields.ClearSelection();
        _items.ClearSelection();
        _filling = false;
        ShowSource(null);
    }

    private IEnumerable<Place> Places() => _view is null
        ? []
        : _view.Fields.SelectMany(f => f.FurtherPlaces.Prepend(f.Place))
            .Concat(_view.Items.SelectMany(i => new[] { i.Place, i.QuantityPlace }))
            .OfType<Place>();

    private void ShowSource(Place? selected)
    {
        if (_filling)
        {
            return;
        }

        var index = _tabs.SelectedIndex;
        var document = _view is not null && index >= 0 && index < _view.Sources.Count ? _view.Sources[index] : null;
        Place[] places = [.. Places().Where(p => p.Source == index)];
        if (document?.Pdf is { } pdf && !_unshown.Contains(pdf))
        {
            _source.Parent = null;
            _pdf.Parent = _tabs.TabPages[index];
            Rendering = ShowPdfAsync(pdf, places, selected);
            return;
        }

        _pdf.Parent = null;
        if (document is not null)
        {
            _source.Parent = _tabs.TabPages[index];
        }

        _source.Show(document, places, selected);
    }

    // A PDF that Windows cannot draw is shown as text, and the status line says so.
    private async Task ShowPdfAsync(PdfSource pdf, IReadOnlyList<Place> places, Place? selected)
    {
        try
        {
            await _pdf.ShowAsync(pdf, places, selected);
        }
#pragma warning disable CA1031 // Windows reports a PDF it cannot draw with many different exception types.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _unshown.Add(pdf);
            _status.Text = DesktopTexts.Get("Pdf_NoPicture");
            ShowSource(selected);
        }
    }

    private void ShowSelected(DataGridView grid)
    {
        if (_filling || grid.SelectedRows.Count == 0)
        {
            return;
        }

        // Only one value is marked as chosen: a selection in the other table ends.
        _filling = true;
        (grid == _fields ? _items : _fields).ClearSelection();
        _filling = false;

        var place = grid.SelectedRows[0].Tag switch
        {
            FieldRow field => field.Place,
            ItemRow item => item.Place,
            _ => null,
        };
        if (place is not null)
        {
            _tabs.SelectedIndex = place.Source;
        }

        ShowSource(place);
    }

    // A click on a mark selects the field or order line the value belongs to.
    private void SelectRow(Place place)
    {
        foreach (var grid in new[] { _fields, _items })
        {
            var row = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => r.Tag switch
            {
                FieldRow field => field.Place == place || field.FurtherPlaces.Contains(place),
                ItemRow item => item.Place == place || item.QuantityPlace == place,
                _ => false,
            });
            if (row is not null)
            {
                grid.CurrentCell = row.Cells[0];
                row.Selected = true;
                return;
            }
        }
    }

    private async Task ChooseMailAsync()
    {
        using var dialog = new OpenFileDialog { Filter = DesktopTexts.Get("Dialog_MailFilter") };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await OpenMailAsync(dialog.FileName);
        }
    }

    private async Task ChooseConfigurationAsync()
    {
        using var dialog = new FolderBrowserDialog { Description = DesktopTexts.Get("Dialog_ConfigFolder"), UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await LoadConfigurationAsync(dialog.SelectedPath);
        }
    }

    // Reads the configuration again, so that a changed profile can be tried at once.
    private async Task RecheckAsync()
    {
        if (_folder is { } folder && _configuration is not null)
        {
            var chosen = (_profiles.SelectedItem as ProfileChoice)?.Profile?.Id;
            await LoadConfigurationAsync(folder);
            var same = _profiles.Items.Cast<ProfileChoice>().FirstOrDefault(c => c.Profile?.Id == chosen);
            if (same is not null)
            {
                _profiles.SelectedItem = same;
            }
        }
        else
        {
            Check();
        }
    }

    /// <summary>The window to set up a partner from the open mail.</summary>
    internal PartnerForm CreatePartnerForm() =>
        new(new PartnerDraft(_mail!, _configuration!, new DocumentReader()), _mail!, _configuration!, _folder!);

    private async Task NewPartnerAsync()
    {
        using var form = CreatePartnerForm();
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            await RecheckAsync();
            _status.Text = DesktopTexts.Format("Partner_Saved", form.SavedId!);
        }
    }

    private void ShowAbout()
    {
        using var about = new AboutForm();
        about.ShowDialog(this);
    }

    private void ShowPreview()
    {
        if (_view?.ImportFile is { } content)
        {
            using var preview = new PreviewForm(content);
            preview.ShowDialog(this);
        }
    }

    private void ShowError(string key, Exception exception) => TaskDialog.ShowDialog(this, new TaskDialogPage
    {
        Caption = DesktopTexts.Get("Error_Title"),
        Heading = DesktopTexts.Get(key),
        Text = exception.Message,
        Icon = TaskDialogIcon.Warning,
    });

    private static string? DroppedMail(DragEventArgs e) =>
        (e.Data?.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(f => f.EndsWith(".eml", StringComparison.OrdinalIgnoreCase));

    private static Button Command(string key) => new() { Text = DesktopTexts.Get(key), AutoSize = true };

    private static GroupBox Frame(string key, Control content)
    {
        var box = new GroupBox { Text = DesktopTexts.Get(key), Dock = DockStyle.Fill, Padding = new(8, 4, 8, 8) };
        box.Controls.Add(content);
        return box;
    }

    private static DataGridView Grid(string name, params (string Key, int Weight)[] columns)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            AccessibleName = DesktopTexts.Get(name),
        };
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(183, 211, 238);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        foreach (var (key, weight) in columns)
        {
            var column = grid.Columns[grid.Columns.Add(key, DesktopTexts.Get(key))];
            column.FillWeight = weight;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        return grid;
    }

    private sealed record ProfileChoice(PartnerProfile? Profile)
    {
        public override string ToString() => Profile is null
            ? DesktopTexts.Get("Profile_Automatic")
            : DesktopTexts.Format("Profile_Entry", Profile.Id, DesktopTexts.Get("Stage_" + Profile.Stage));
    }
}
