using MailEdi.Desktop.Presentation;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Storage.Files;
using MailEdi.Texts;

namespace MailEdi.Desktop;

/// <summary>
/// Sets up a partner from an example mail: the original on the left, the profile on the right. What the profile reads
/// is shown at once.
/// </summary>
internal sealed class PartnerForm : Form
{
    private readonly PartnerDraft _draft;
    private readonly string _folder;
    private readonly OrderCheck _check;
    private readonly Application.Mails.InboundMail _mail;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly SourceView _source = new() { Dock = DockStyle.Fill, AccessibleName = DesktopTexts.Get("Group_Original") };
    private readonly PdfView _pdf = new() { Dock = DockStyle.Fill, AccessibleName = DesktopTexts.Get("Group_Original") };
    private readonly TextBox _id = Box("Partner_Id");
    private readonly TextBox _sender = Box("Partner_Sender");
    private readonly TextBox _number = Box("Partner_CustomerNumber");
    private readonly TextBox _gln = Box("Partner_CustomerGln");
    private readonly ComboBox _attachment = Choice("Partner_Attachment");
    private readonly TextBox _pattern = Box("Partner_Pattern");
    private readonly ComboBox _itemColumn = Choice("Partner_ItemColumn");
    private readonly ComboBox _quantityColumn = Choice("Partner_QuantityColumn");
    private readonly TextBox _end = Box("Partner_EndOfTable");
    private readonly DataGridView _fields = new();
    private readonly Label _result = new() { AutoSize = true, Dock = DockStyle.Bottom, UseMnemonic = false, Padding = new(8, 4, 8, 4) };
    private readonly Button _save = new() { Text = DesktopTexts.Get("Partner_Save"), AutoSize = true };

    private OrderCheckView? _view;
    private bool _filling = true;
    private int _first;

    public PartnerForm(PartnerDraft draft, Application.Mails.InboundMail mail, Application.Profiles.Configuration configuration, string folder)
    {
        _draft = draft;
        _mail = mail;
        _folder = folder;
        _check = new(configuration, new DocumentReader(), new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue));

        SuspendLayout();
        Text = DesktopTexts.Get("Partner_Title");
        Icon = AppIcon.Value;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        ClientSize = new(1264, 720);
        MinimumSize = new(1000, 600);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        BuildGrid();
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        right.RowStyles.Add(new(SizeType.AutoSize));
        right.RowStyles.Add(new(SizeType.AutoSize));
        right.RowStyles.Add(new(SizeType.Percent, 100));
        right.Controls.Add(Rows("Partner_Group_Basics",
            ("Partner_Id", _id), ("Partner_Sender", _sender), ("Partner_CustomerNumber", _number), ("Partner_CustomerGln", _gln)), 0, 0);
        right.Controls.Add(Rows("Partner_Group_Items",
            ("Partner_Attachment", _attachment), ("Partner_Pattern", _pattern), ("Partner_ItemColumn", _itemColumn),
            ("Partner_QuantityColumn", _quantityColumn), ("Partner_EndOfTable", _end)), 0, 1);
        right.Controls.Add(Frame("Partner_Group_Fields", _fields), 0, 2);

        var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new(6, 6, 6, 0) };
        columns.ColumnStyles.Add(new(SizeType.Percent, 46));
        columns.ColumnStyles.Add(new(SizeType.Percent, 54));
        columns.Controls.Add(Frame("Group_Original", _tabs), 0, 0);
        columns.Controls.Add(right, 1, 0);

        var cancel = new Button { Text = DesktopTexts.Get("Partner_Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new(8, 4, 8, 8) };
        buttons.Controls.AddRange([cancel, _save]);
        Controls.Add(columns);
        Controls.Add(_result);
        Controls.Add(buttons);
        CancelButton = cancel;

        _sender.Text = draft.Sender;
        _attachment.Items.AddRange([.. draft.Attachments]);
        _attachment.SelectedIndex = draft.Attachment ?? -1;
        FillColumns();

        foreach (var box in new[] { _id, _sender, _number, _gln, _pattern, _end })
        {
            box.TextChanged += (_, _) => Apply();
        }

        _itemColumn.SelectedIndexChanged += (_, _) => Apply();
        _quantityColumn.SelectedIndexChanged += (_, _) => Apply();
        _attachment.SelectedIndexChanged += (_, _) =>
        {
            _draft.Attachment = _attachment.SelectedIndex < 0 ? null : _attachment.SelectedIndex;
            FillColumns();
            Refill();
        };
        _fields.CellEndEdit += (_, e) =>
        {
            var row = _fields.Rows[e.RowIndex];
            var field = (string)row.Tag!;
            var label = row.Cells[1].Value as string ?? "";

            // A new label belongs to the original that is shown, a corrected one stays where it was.
            _draft.SetLabel(field, label, _draft.Label(field).Length > 0 ? _draft.IsInPdf(field) : _tabs.SelectedIndex > 0);
            BeginInvoke(Refill);
        };

        // A double click opens the label like F2 does; a single click only chooses the field.
        _fields.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && !_fields.Columns[e.ColumnIndex].ReadOnly)
            {
                _fields.BeginEdit(true);
            }
        };
        _tabs.SelectedIndexChanged += (_, _) => ShowSource();
        _source.LineClicked += (_, click) => Take(click);
        _pdf.LineClicked += (_, click) => Take(click);
        _save.Click += async (_, _) => await SaveAsync();

        _filling = false;
        Refill();
        ResumeLayout(false);
        PerformLayout();
    }

    public string? SavedId { get; private set; }

    internal Task Rendering { get; private set; } = Task.CompletedTask;

    /// <summary>Fills the window with invented values, for the screenshots.</summary>
    internal void FillExample()
    {
        _id.Text = "NEU";
        _number.Text = "10003";
        _sender.Text = "bestellung@neu.example.com";
        var pdf = _draft.Attachment is { } index ? index + 1 : 0;
        _tabs.SelectedIndex = pdf;
        foreach (var (field, label) in new[] { ("OrderNumber", "Bestellnummer:"), ("Name", "Empfänger:"), ("Street", "Straße:") })
        {
            _draft.SetLabel(field, label, inPdf: true);
        }

        _end.Text = "Gesamt";
        Refill();
    }

    private void Apply()
    {
        if (_filling)
        {
            return;
        }

        _draft.Id = _id.Text;
        _draft.Sender = _sender.Text;
        _draft.CustomerNumber = _number.Text;
        _draft.CustomerGln = _gln.Text;
        _draft.Pattern = _pattern.Text;
        _draft.ItemColumn = _itemColumn.SelectedItem as string ?? "";
        _draft.QuantityColumn = _quantityColumn.SelectedItem as string ?? "";
        _draft.EndOfTable = _end.Text;
        Refill();
    }

    private void FillColumns()
    {
        var was = _filling;
        _filling = true;
        var columns = _draft.Columns();
        foreach (var (box, chosen) in new[] { (_itemColumn, _draft.ItemColumn), (_quantityColumn, _draft.QuantityColumn) })
        {
            box.Items.Clear();
            box.Items.AddRange([.. columns]);
            box.SelectedItem = chosen;
        }

        _pattern.Text = _draft.Pattern;
        _filling = was;
    }

    // Reads the example mail with the profile as it stands.
    private void Refill() => Refill(null);

    private void Refill(string? message)
    {
        if (_filling)
        {
            return;
        }

        _view = _check.Check(_mail, _draft.ToProfile());
        if (_tabs.TabPages.Count == 0)
        {
            _tabs.TabPages.AddRange([.. _view.Sources.Select(s => new TabPage(s.Title) { UseVisualStyleBackColor = true })]);
            _first = _view.FirstWithText();
        }

        foreach (DataGridViewRow row in _fields.Rows)
        {
            var field = (string)row.Tag!;
            var read = _view.Fields.FirstOrDefault(f => f.Field == field);
            var label = _draft.Label(field);
            row.Cells[1].Value = label;
            row.Cells[2].Value = label.Length == 0 ? "" : read?.Value;
            row.Cells[3].Value = label.Length == 0 ? "" : read?.Origin;
        }

        _save.Enabled = _draft.Problems(_view).Count == 0;
        _result.Text = _draft.Status(_view, message);
        ShowSource();
    }

    // Before the window exists no page is selected, so the original is shown once it does.
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _tabs.SelectedIndex = _first;
        ShowSource();
    }

    private void ShowSource()
    {
        var index = _tabs.SelectedIndex;
        if (_view is null || index < 0 || index >= _view.Sources.Count)
        {
            return;
        }

        var document = _view.Sources[index];
        Place[] places =
        [
            .. _view.Fields.Where(f => _draft.Label(f.Field).Length > 0).Select(f => f.Place).OfType<Place>().Where(p => p.Source == index),
            .. _view.Items.Select(i => i.Place).OfType<Place>().Where(p => p.Source == index),
        ];
        if (document.Pdf is { } pdf)
        {
            _source.Parent = null;
            _pdf.Parent = _tabs.TabPages[index];
            Rendering = ShowPdfAsync(pdf, places);
            return;
        }

        _pdf.Parent = null;
        _source.Parent = _tabs.TabPages[index];
        _source.Show(document, places, null);
    }

    private async Task ShowPdfAsync(PdfSource pdf, IReadOnlyList<Place> places)
    {
        try
        {
            await _pdf.ShowAsync(pdf, places, null);
        }
#pragma warning disable CA1031 // Windows reports a PDF it cannot draw with many different exception types.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _result.Text = DesktopTexts.Get("Pdf_NoPicture");
            _pdf.Parent = null;
            _source.Parent = _tabs.SelectedTab;
            _source.Show(_view!.Sources[_tabs.SelectedIndex], places, null);
        }
    }

    private void Take(LineClick click)
    {
        if (_view is null || _fields.CurrentRow is not { Tag: string field })
        {
            return;
        }

        var problem = _draft.TakeLabel(field, _view, _tabs.SelectedIndex, click.Line, click.Segment);
        Refill(problem is null ? null : DesktopTexts.Get(problem));
    }

    private async Task SaveAsync()
    {
        _save.Enabled = false;
        try
        {
            var profile = _draft.ToProfile();
            await ProfileWriter.AddAsync(_folder, profile, CancellationToken.None);
            SavedId = profile.Id;
            DialogResult = DialogResult.OK;
        }
        catch (Exception exception) when (exception is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            TaskDialog.ShowDialog(this, new TaskDialogPage
            {
                Caption = DesktopTexts.Get("Error_Title"),
                Heading = DesktopTexts.Get("Error_Save"),
                Text = exception.Message,
                Icon = TaskDialogIcon.Warning,
            });
            _save.Enabled = true;
        }
    }

    // Escape in an open cell ends the edit. The grid does so only after something was typed; otherwise the key would
    // reach the cancel button and close the window with everything entered.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _fields.IsCurrentCellInEditMode)
        {
            _fields.CancelEdit();
            _fields.EndEdit();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void BuildGrid()
    {
        _fields.Dock = DockStyle.Fill;
        _fields.AllowUserToAddRows = false;
        _fields.AllowUserToDeleteRows = false;
        _fields.AllowUserToResizeRows = false;
        _fields.RowHeadersVisible = false;
        _fields.MultiSelect = false;
        _fields.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _fields.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _fields.BackgroundColor = Color.White;
        _fields.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        _fields.AccessibleName = DesktopTexts.Get("Partner_Group_Fields");
        _fields.DefaultCellStyle.SelectionBackColor = Color.FromArgb(183, 211, 238);
        _fields.DefaultCellStyle.SelectionForeColor = Color.Black;
        foreach (var (key, weight) in new[] { ("Column_Field", 20), ("Partner_Column_Label", 28), ("Partner_Column_Read", 27), ("Partner_Column_Where", 25) })
        {
            var column = _fields.Columns[_fields.Columns.Add(key, DesktopTexts.Get(key))];
            column.FillWeight = weight;
            column.ReadOnly = key != "Partner_Column_Label";
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        foreach (var field in PartnerDraft.Fields)
        {
            _fields.Rows[_fields.Rows.Add(DesktopTexts.Get("Field_" + field))].Tag = field;
        }
    }

    private static TextBox Box(string key) => new() { Dock = DockStyle.Fill, AccessibleName = DesktopTexts.Get(key) };

    private static ComboBox Choice(string key) =>
        new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = DesktopTexts.Get(key) };

    private static GroupBox Frame(string key, Control content)
    {
        var box = new GroupBox { Text = DesktopTexts.Get(key), Dock = DockStyle.Fill, Padding = new(8, 4, 8, 8) };
        box.Controls.Add(content);
        return box;
    }

    // A frame with one labelled control per row.
    private static GroupBox Rows(string key, params (string Key, Control Control)[] rows)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new(SizeType.Percent, 32));
        table.ColumnStyles.Add(new(SizeType.Percent, 68));
        foreach (var (label, control) in rows)
        {
            table.Controls.Add(new Label { Text = DesktopTexts.Get(label), AutoSize = true, Anchor = AnchorStyles.Left });
            table.Controls.Add(control);
        }

        var box = Frame(key, table);
        box.AutoSize = true;
        return box;
    }
}
