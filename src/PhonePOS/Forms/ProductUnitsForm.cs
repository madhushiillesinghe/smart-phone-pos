namespace PhonePOS.Forms;

/// <summary>
/// IMEI units of one phone model: every phone with its status (In Stock / Sold / Returned),
/// GRN, invoice and dates. Add opening-stock phones, fix a wrongly typed IMEI, or remove a phone from stock.
/// </summary>
public class ProductUnitsForm : Form
{
    private readonly string _productId;
    private readonly string _productName;
    private readonly DataGridView _grid = Ui.Grid();
    private readonly ComboBox _status = Ui.Combo();
    private readonly TextBox _search = Ui.Txt();
    private readonly Label _summary = Ui.Lbl("", Theme.BodyBold, Theme.Muted);

    public ProductUnitsForm(string productId)
    {
        _productId = productId;
        var p = Repo.Product(productId);
        _productName = Conv.Str(p["ProductName"]);
        Ui.StyleDialog(this, "IMEI Units - " + _productName, 980, 620);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
        root.Controls.Add(Ui.Header("IMEI Units", $"{_productName}  ({productId})"), 0, 0);

        foreach (var s in new[] { "All", "In Stock", "Sold", "Returned" }) _status.Items.Add(s);
        _status.SelectedIndex = 0;
        _status.Width = 120;
        _search.Width = 220;
        _search.Anchor = _status.Anchor = AnchorStyles.Left;
        root.Controls.Add(Ui.Flow(Ui.Lbl("Status:", Theme.BodyBold), _status, Ui.Lbl("IMEI:", Theme.BodyBold), _search, _summary), 0, 1);
        root.Controls.Add(Ui.Card(_grid, false, 0), 0, 2);

        var buttons = Ui.Flow(
            Ui.Btn("Add Opening Stock", Theme.Success, (s, e) => AddOpening(), 150),
            Ui.Btn("Correct IMEI", Theme.Warning, (s, e) => CorrectImei(), 120),
            Ui.Btn("Remove from Stock", Theme.Danger, (s, e) => RemoveUnit(), 150),
            Ui.Outline("Close", Theme.Neutral, (s, e) => Close(), 90));
        root.Controls.Add(buttons, 0, 3);

        _status.SelectedIndexChanged += (s, e) => LoadUnits();
        _search.TextChanged += (s, e) => LoadUnits();
        Load += (s, e) => LoadUnits();
    }

    private void LoadUnits()
    {
        Ui.Try(() =>
        {
            var dt = Db.Query(@"
                SELECT u.UnitId, u.Imei AS [IMEI 1], IFNULL(u.Imei2, '') AS [IMEI 2], u.Status, u.CostPrice AS Cost,
                       IFNULL(u.GRNNumber, '') AS GRN, u.AddedAt AS Added, IFNULL(u.InvoiceNumber, '') AS Invoice, u.SoldAt AS [Sold At],
                       IFNULL(c.CustomerName, '') AS Customer
                FROM ProductUnits u
                LEFT JOIN Sales s ON s.InvoiceNumber = u.InvoiceNumber
                LEFT JOIN Customers c ON c.CustomerId = s.CustomerId
                WHERE u.ProductId = @p AND (@st = 'All' OR u.Status = @st)
                  AND (@q = '' OR u.Imei LIKE @l ESCAPE '\' OR u.Imei2 LIKE @l ESCAPE '\')
                ORDER BY CASE u.Status WHEN 'In Stock' THEN 0 ELSE 1 END, u.UnitId DESC",
                ("@p", _productId), ("@st", _status.Text), ("@q", _search.Text.Trim()), ("@l", "%" + Repo.EscapeLike(_search.Text.Trim()) + "%"));
            _grid.DataSource = dt;
            if (_grid.Columns.Contains("UnitId")) _grid.Columns["UnitId"].Visible = false;
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var st = Conv.Str(r.Cells["Status"].Value);
                r.Cells["Status"].Style.ForeColor = st == "In Stock" ? Theme.Success : st == "Sold" ? Theme.Accent : Theme.Warning;
            }
            var inStock = Db.Int("SELECT COUNT(*) FROM ProductUnits WHERE ProductId = @p AND Status = 'In Stock'", ("@p", _productId));
            var sold = Db.Int("SELECT COUNT(*) FROM ProductUnits WHERE ProductId = @p AND Status = 'Sold'", ("@p", _productId));
            _summary.Text = $"   In stock: {inStock}    Sold: {sold}    Showing: {dt.Rows.Count}";
        });
    }

    private DataGridViewRow Selected()
    {
        var r = _grid.CurrentRow;
        if (r == null) { Ui.Warn("Select a phone in the list first."); return null; }
        return r;
    }

    private void AddOpening()
    {
        var list = ImeiEntryDialog.Ask(this, _productName, 0);
        if (list == null) return;
        Ui.Try(() =>
        {
            var cost = Db.Dec("SELECT CostPrice FROM Products WHERE ProductId = @p", ("@p", _productId));
            Db.Transaction(tx =>
            {
                Repo.AddUnits(tx, _productId, list, cost, null);
                tx.Execute("UPDATE Products SET CurrentStock = CurrentStock + @n WHERE ProductId = @p", ("@n", list.Count), ("@p", _productId));
                Repo.LogStock(tx, _productId, "OPENING", list.Count, "Opening stock (IMEI)");
            });
            Ui.Info($"{list.Count} phone(s) added to stock.");
            LoadUnits();
        });
    }

    private void CorrectImei()
    {
        var r = Selected();
        if (r == null) return;
        if (Conv.Str(r.Cells["Status"].Value) != "In Stock") { Ui.Warn("Only phones that are in stock can be corrected."); return; }
        var unitId = Conv.Int(r.Cells["UnitId"].Value);
        var old = Conv.Str(r.Cells["IMEI 1"].Value);
        var old2 = Conv.Str(r.Cells["IMEI 2"].Value);
        var text = InputDialog.AskText(this, "Correct IMEI", "IMEI 1 / IMEI 2 (e.g. 356789012345678/356789012345686):",
            old2.Length > 0 ? old + "/" + old2 : old);
        if (text == null) return;
        Ui.Try(() =>
        {
            var list = Repo.ParseImeis(text);
            if (list.Count != 1) { Ui.Warn("Enter one IMEI (or one IMEI1/IMEI2 pair)."); return; }
            // ignore this unit's own numbers in the duplicate check
            var others = list.Select(x => (x.Imei.Equals(old, StringComparison.OrdinalIgnoreCase) || x.Imei.Equals(old2, StringComparison.OrdinalIgnoreCase) ? null : x.Imei,
                                           x.Imei2 != null && (x.Imei2.Equals(old, StringComparison.OrdinalIgnoreCase) || x.Imei2.Equals(old2, StringComparison.OrdinalIgnoreCase)) ? null : x.Imei2)).ToList();
            var err = Repo.CheckNewImeis(others);
            if (err != null) { Ui.Warn(err); return; }
            Db.Execute("UPDATE ProductUnits SET Imei = @i, Imei2 = @i2 WHERE UnitId = @u",
                ("@i", list[0].Imei), ("@i2", Conv.DbNullIfEmpty(list[0].Imei2)), ("@u", unitId));
            LoadUnits();
        });
    }

    private void RemoveUnit()
    {
        var r = Selected();
        if (r == null) return;
        if (Conv.Str(r.Cells["Status"].Value) != "In Stock") { Ui.Warn("Only phones that are in stock can be removed."); return; }
        var unitId = Conv.Int(r.Cells["UnitId"].Value);
        var imei = Conv.Str(r.Cells["IMEI 1"].Value);
        if (!Ui.Confirm($"Remove phone IMEI {imei} from stock (stock adjustment: lost / damaged / entered by mistake)?")) return;
        Ui.Try(() =>
        {
            Db.Transaction(tx =>
            {
                if (tx.Int("SELECT COUNT(*) FROM HeldBillItems WHERE UnitId = @u", ("@u", unitId)) > 0)
                    throw new BusinessException("This phone is in a held bill. Recall or delete that bill first.");
                tx.Execute("DELETE FROM ProductUnits WHERE UnitId = @u AND Status = 'In Stock'", ("@u", unitId));
                tx.Execute("UPDATE Products SET CurrentStock = CurrentStock - 1 WHERE ProductId = @p", ("@p", _productId));
                Repo.LogStock(tx, _productId, "ADJUSTMENT", -1, "IMEI removed: " + imei);
            });
            LoadUnits();
        });
    }
}
