namespace PhonePOS.UI;

/// <summary>
/// Enter (type, scan or paste) the IMEIs of new phones - one phone per line.
/// Dual-SIM phones: "IMEI1/IMEI2" or "IMEI1,IMEI2" on one line.
/// </summary>
public class ImeiEntryDialog : Form
{
    private readonly TextBox _box = new TextBox
    {
        Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true,
        Font = new Font("Consolas", 11f), BorderStyle = BorderStyle.FixedSingle, CharacterCasing = CharacterCasing.Upper
    };
    private readonly Label _count = Ui.Lbl("", Theme.BodyBold, Theme.Muted);
    private readonly int _expected;
    public List<(string Imei, string Imei2)> Result { get; private set; }

    /// <param name="expected">Number of phones required, or 0 = any number (at least 1).</param>
    public ImeiEntryDialog(string productName, int expected, string initial = null)
    {
        _expected = expected;
        Ui.StyleDialog(this, "Enter IMEI Numbers", 560, 560);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize);
        root.Controls.Add(Ui.Header("IMEI / Serial Numbers", productName), 0, 0);
        root.Controls.Add(new Label
        {
            Text = "Scan or type one phone per line. Dual-SIM: IMEI1/IMEI2 on the same line." +
                   (expected > 0 ? $"  {expected} phone(s) needed." : ""),
            AutoSize = true, MaximumSize = new Size(500, 0), Font = Theme.Small, ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 6)
        }, 0, 1);
        _box.Text = initial ?? "";
        root.Controls.Add(Ui.Card(_box, false, 6), 0, 2);
        root.Controls.Add(_count, 0, 3);
        var ok = Ui.Btn("OK", Theme.Success, (s, e) => Accept(), 100);
        var cancel = Ui.Outline("Cancel", Theme.Neutral, (s, e) => DialogResult = DialogResult.Cancel, 90);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        root.Controls.Add(buttons, 0, 4);
        CancelButton = cancel;
        _box.TextChanged += (s, e) => ShowCount();
        Shown += (s, e) => { _box.Focus(); _box.SelectionStart = _box.TextLength; };
        ShowCount();
    }

    private void ShowCount()
    {
        var n = Repo.ParseImeis(_box.Text).Count;
        _count.Text = _expected > 0 ? $"Entered: {n} / {_expected}" : $"Entered: {n}";
        _count.ForeColor = _expected > 0 && n == _expected ? Theme.Success : Theme.Muted;
    }

    private void Accept()
    {
        Ui.Try(() =>
        {
            var list = Repo.ParseImeis(_box.Text);
            if (list.Count == 0) { Ui.Warn("Enter at least one IMEI."); return; }
            if (_expected > 0 && list.Count != _expected)
            {
                Ui.Warn($"{_expected} IMEI(s) are needed but {list.Count} were entered.");
                return;
            }
            var err = Repo.CheckNewImeis(list);
            if (err != null) { Ui.Warn(err); return; }
            var odd = list.Where(x => x.Imei.All(char.IsDigit) && !Repo.LooksLikeImei(x.Imei)).Select(x => x.Imei).ToList();
            if (odd.Count > 0 && !Ui.Confirm("These do not look like valid 15-digit IMEIs:\n" + string.Join("\n", odd.Take(8)) +
                                             "\n\nSave them anyway?")) return;
            Result = list;
            DialogResult = DialogResult.OK;
        });
    }

    public static List<(string Imei, string Imei2)> Ask(IWin32Window owner, string productName, int expected, string initial = null)
    {
        using var d = new ImeiEntryDialog(productName, expected, initial);
        return d.ShowDialog(owner) == DialogResult.OK ? d.Result : null;
    }
}

/// <summary>Pick in-stock phones (by IMEI) of one product - used when selling and for purchase returns.</summary>
public class ImeiPickDialog : Form
{
    private readonly DataGridView _grid = Ui.Grid();
    private readonly TextBox _search = Ui.Txt();
    private readonly Label _info = Ui.Lbl("", Theme.BodyBold, Theme.Muted);
    private readonly int _count;
    private readonly DataTable _all;
    public List<(int UnitId, string Imei)> Result { get; private set; }

    /// <param name="count">How many phones to pick (1 for a sale line).</param>
    /// <param name="exclude">Unit IDs already used (e.g. already in the cart).</param>
    /// <param name="onlyGrn">Only phones received on this GRN (purchase returns).</param>
    public ImeiPickDialog(string productId, string productName, int count, IEnumerable<int> exclude = null, string onlyGrn = null)
    {
        _count = Math.Max(1, count);
        Ui.StyleDialog(this, "Select IMEI", 640, 520);
        _all = Repo.UnitsInStock(productId);
        var ex = new HashSet<int>(exclude ?? Enumerable.Empty<int>());
        foreach (var r in _all.Rows.Cast<DataRow>().ToList())
            if (ex.Contains(Conv.Int(r["UnitId"])) || (onlyGrn != null && Conv.Str(r["GRN"]) != onlyGrn)) _all.Rows.Remove(r);

        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
        root.Controls.Add(Ui.Header("Select phone" + (_count > 1 ? "s" : ""), productName), 0, 0);
        _search.Width = 260;
        _search.Anchor = AnchorStyles.Left;
        root.Controls.Add(Ui.Flow(Ui.Lbl("Scan / search IMEI:", Theme.BodyBold), _search, _info), 0, 1);
        _grid.MultiSelect = _count > 1;
        _grid.DataSource = _all.DefaultView;
        root.Controls.Add(Ui.Card(_grid, false, 0), 0, 2);
        var ok = Ui.Btn("Select", Theme.Success, (s, e) => Accept(), 100);
        var cancel = Ui.Outline("Cancel", Theme.Neutral, (s, e) => DialogResult = DialogResult.Cancel, 90);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        root.Controls.Add(buttons, 0, 3);
        CancelButton = cancel;

        _search.TextChanged += (s, e) =>
        {
            var t = new string(_search.Text.Where(char.IsLetterOrDigit).ToArray());   // IMEIs are letters/digits only
            _all.DefaultView.RowFilter = t.Length == 0 ? "" : $"[IMEI 1] LIKE '%{t}%' OR [IMEI 2] LIKE '%{t}%'";
        };
        _search.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (_grid.Rows.Count == 1 && _count == 1) { _grid.Rows[0].Selected = true; Accept(); }
            else if (_grid.Rows.Count > 0) _grid.Focus();
        };
        _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && _count == 1) Accept(); };
        _grid.DataBindingComplete += (s, e) =>
        {
            if (_grid.Columns.Contains("UnitId")) _grid.Columns["UnitId"].Visible = false;
            _info.Text = $"{_all.DefaultView.Count} in stock" + (_count > 1 ? $" - select {_count} (Ctrl+click)" : "");
        };
        Shown += (s, e) => _search.Focus();
    }

    public int Available => _all.Rows.Count;

    private void Accept()
    {
        var rows = _grid.SelectedRows.Cast<DataGridViewRow>().ToList();
        if (rows.Count == 0 && _grid.CurrentRow != null) rows.Add(_grid.CurrentRow);
        if (rows.Count != _count) { Ui.Warn($"Select {_count} phone(s). Selected: {rows.Count}."); return; }
        Result = rows.OrderBy(r => r.Index)
            .Select(r => (Conv.Int(r.Cells["UnitId"].Value), Conv.Str(r.Cells["IMEI 1"].Value))).ToList();
        DialogResult = DialogResult.OK;
    }

    public static List<(int UnitId, string Imei)> Ask(IWin32Window owner, string productId, string productName, int count,
        IEnumerable<int> exclude = null, string onlyGrn = null)
    {
        using var d = new ImeiPickDialog(productId, productName, count, exclude, onlyGrn);
        if (d.Available < count)
        {
            Ui.Warn($"Only {d.Available} phone(s) of {productName} are in stock" + (onlyGrn != null ? " from " + onlyGrn : "") + ".");
            return null;
        }
        return d.ShowDialog(owner) == DialogResult.OK ? d.Result : null;
    }
}
