namespace PhonePOS.Forms;

/// <summary>
/// 06 - Goods Received Note: receive stock from a supplier, updates stock and prices.
/// Phones (IMEI products) ask for the IMEI of every unit received.
/// </summary>
public class GRNForm : Form
{
    private readonly TextBox _grnNo = Ui.Txt(true);
    private readonly DateTimePicker _date = Ui.Date(true);
    private readonly ComboBox _supplier = Ui.Combo(true);
    private readonly TextBox _supplierInvoice = Ui.Txt(false, 50);
    private readonly ProductPicker _picker = new ProductPicker(false, true);

    // selected product details
    private readonly Label _pName = Ui.Lbl("-", Theme.H3);
    private readonly Label _pInfo = Ui.Lbl("Select a product from the list", Theme.Small, Theme.Muted);
    private readonly TextBox _currentStock = Ui.Txt(true);
    private readonly TextBox _qty = Ui.IntBox();
    private readonly TextBox _cost = Ui.MoneyBox();
    private readonly TextBox _selling = Ui.MoneyBox();
    private readonly TextBox _wholesale = Ui.MoneyBox();
    private readonly Label _lineTotal = Ui.Lbl("Line total: 0.00", Theme.BodyBold, Theme.Primary);
    private readonly Button _addItem;
    private string _selectedProductId;

    private readonly DataGridView _items = Ui.Grid();
    private readonly DataTable _itemTable = new DataTable();

    private readonly Label _totals = Ui.Lbl("", Theme.BodyBold);
    private readonly Label _grandTotal = Ui.Lbl("Rs. 0.00", Theme.F(18f, FontStyle.Bold), Theme.Accent);
    private readonly TextBox _paid = Ui.MoneyBox();
    private readonly Label _balance = Ui.Lbl("Payable: Rs. 0.00", Theme.BodyBold, Theme.Danger);
    private readonly TextBox _remarks = Ui.Txt(false, 250);

    public GRNForm()
    {
        Ui.StyleForm(this, "GRN - Goods Received", 1250, 780);
        var root = Ui.RootP(this, 0, 0, 45, 0, 55, 0);
        root.Controls.Add(Ui.Header("GRN - Goods Received Note", "Receive phones and accessories from a supplier. Phones ask for each IMEI. Stock and prices update when the GRN is saved."), 0, 0);

        // --- header info
        var info = new FieldLayout(4, 105);
        info.Add("GRN Number", _grnNo, true);
        info.Add("Date & Time", _date, true);
        info.Add("Supplier", Ui.WithButton(_supplier, Ui.SmallPlus((s, e) => AddSupplier())), true);
        info.Add("Supplier Inv. No", _supplierInvoice);
        root.Controls.Add(Ui.Card(info), 0, 1);

        // --- product search
        root.Controls.Add(Ui.Card(_picker, false, 8), 0, 2);

        // --- selected product (details auto-fill) + quantity / prices in one row
        _addItem = Ui.Btn("Add to GRN", Theme.Success, (s, e) => AddItem(), 120, 30);
        var clearItem = Ui.Btn("Clear", Theme.Neutral, (s, e) => ClearItemInputs(), 70, 30);
        _currentStock.Width = 70; _qty.Width = 70; _cost.Width = 95; _selling.Width = 95; _wholesale.Width = 95;
        foreach (var c in new Control[] { _currentStock, _qty, _cost, _selling, _wholesale }) c.Anchor = AnchorStyles.Left;
        var inputs = Ui.Flow(
            Ui.Lbl("Current Stock", Theme.BodyBold), _currentStock,
            Ui.Lbl("Qty *", Theme.BodyBold), _qty,
            Ui.Lbl("Cost *", Theme.BodyBold), _cost,
            Ui.Lbl("Selling *", Theme.BodyBold), _selling,
            Ui.Lbl("Wholesale *", Theme.BodyBold), _wholesale,
            _lineTotal, _addItem, clearItem);
        inputs.BackColor = Theme.Surface;
        var product = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Surface };
        product.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _pInfo.MaximumSize = new Size(1200, 0);
        product.Controls.Add(Ui.Flow(_pName, _pInfo));
        product.Controls.Add(inputs);
        root.Controls.Add(Ui.Card(product, true, 8), 0, 3);

        // --- items
        _itemTable.Columns.Add("Product ID", typeof(string));
        _itemTable.Columns.Add("SKU", typeof(string));
        _itemTable.Columns.Add("Product Name", typeof(string));
        _itemTable.Columns.Add("Current Stock", typeof(int));
        _itemTable.Columns.Add("Qty", typeof(int));
        _itemTable.Columns.Add("Cost Price", typeof(decimal));
        _itemTable.Columns.Add("Selling Price", typeof(decimal));
        _itemTable.Columns.Add("Wholesale Price", typeof(decimal));
        _itemTable.Columns.Add("Line Total", typeof(decimal));
        _itemTable.Columns.Add("IMEIs", typeof(string));
        _itemTable.Columns.Add("ImeiText", typeof(string));
        _items.DataSource = _itemTable;
        _items.DataBindingComplete += (s, e) => { if (_items.Columns.Contains("ImeiText")) _items.Columns["ImeiText"].Visible = false; };
        root.Controls.Add(Ui.Card(_items, false, 0), 0, 4);

        // --- footer (one row)
        _paid.Width = 110; _paid.Anchor = AnchorStyles.Left;
        _remarks.Width = 220; _remarks.Anchor = AnchorStyles.Left;
        _grandTotal.Font = Theme.F(15f, FontStyle.Bold);
        _grandTotal.Margin = new Padding(12, 2, 6, 0);
        var footer = Ui.Flow(
            Ui.Lbl("Paid Now", Theme.BodyBold), _paid, Ui.Lbl("Remarks", Theme.BodyBold), _remarks,
            Ui.Lbl("GRN Total:", Theme.BodyBold), _grandTotal, _totals, _balance,
            Ui.Btn("Remove Item", Theme.Danger, (s, e) => RemoveItem(), 115),
            Ui.Btn("New GRN", Theme.Neutral, (s, e) => NewGrn(true), 95),
            Ui.Btn("GRN History", Theme.Teal, (s, e) => History(), 110),
            Ui.Btn("Save GRN", Theme.Primary, (s, e) => SaveGrn(), 120));
        footer.BackColor = Theme.Surface;
        root.Controls.Add(Ui.Card(footer, true, 8), 0, 5);

        _picker.ProductChosen += SelectProduct;
        _items.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditItem(e.RowIndex); };
        foreach (var t in new[] { _qty, _cost }) t.TextChanged += (s, e) => ShowLineTotal();
        _paid.TextChanged += (s, e) => UpdateTotals();
        foreach (var t in new[] { _qty, _cost, _selling, _wholesale })
            t.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddItem(); } };

        Load += (s, e) => Ui.Try(() =>
        {
            Ui.Bind(_supplier, Repo.Suppliers(), "SupplierId", "Display");
            _picker.Initialize();
            NewGrn(false);
        });
    }

    private void AddSupplier()
    {
        using var f = new SupplierManagementForm { StartPosition = FormStartPosition.CenterParent };
        f.ShowDialog(this);
        var current = _supplier.SelectedValue;
        Ui.Try(() => Ui.Bind(_supplier, Repo.Suppliers(), "SupplierId", "Display", current));
    }

    private void NewGrn(bool confirm)
    {
        if (confirm && _itemTable.Rows.Count > 0 && !Ui.Confirm("Discard the current GRN items?")) return;
        Ui.Try(() => _grnNo.Text = IdGenerator.Grn());
        _date.Value = DateTime.Now;
        _supplierInvoice.Clear();
        _remarks.Clear();
        _paid.Text = "0";
        _itemTable.Rows.Clear();
        ClearItemInputs();
        UpdateTotals();
        _picker.FocusSearch();
    }

    private void SelectProduct(string productId)
    {
        Ui.Try(() =>
        {
            var r = Repo.Product(productId) ?? throw new BusinessException("Product not found.");
            _selectedProductId = productId;
            _pName.Text = Conv.Str(r["ProductName"]);
            var track = Conv.Int(r["TrackImei"]) == 1;
            _pInfo.Text = $"SKU: {r["SKU"]}  |  Brand: {r["BrandName"]}  |  Model: {r["Model"]}  |  " +
                          $"Category: {r["CategoryName"]}  |  " + (track ? "IMEI tracked - you will enter each IMEI  |  " : "") +
                          $"Current prices - Cost {Ui.Money(Conv.Dec(r["CostPrice"]))} / Sell {Ui.Money(Conv.Dec(r["SellingPrice"]))} / Wholesale {Ui.Money(Conv.Dec(r["WholesalePrice"]))}";
            _currentStock.Text = Conv.Int(r["CurrentStock"]).ToString();
            var existing = _itemTable.Rows.Cast<DataRow>().FirstOrDefault(x => Conv.Str(x["Product ID"]) == productId);
            if (existing != null)
            {
                _qty.Text = Conv.Int(existing["Qty"]).ToString();
                _cost.Text = Conv.Dec(existing["Cost Price"]).ToString("0.00", CultureInfo.InvariantCulture);
                _selling.Text = Conv.Dec(existing["Selling Price"]).ToString("0.00", CultureInfo.InvariantCulture);
                _wholesale.Text = Conv.Dec(existing["Wholesale Price"]).ToString("0.00", CultureInfo.InvariantCulture);
                _addItem.Text = "Update Item";
            }
            else
            {
                _qty.Text = "1";
                _cost.Text = Conv.Dec(r["CostPrice"]).ToString("0.00", CultureInfo.InvariantCulture);
                _selling.Text = Conv.Dec(r["SellingPrice"]).ToString("0.00", CultureInfo.InvariantCulture);
                _wholesale.Text = Conv.Dec(r["WholesalePrice"]).ToString("0.00", CultureInfo.InvariantCulture);
                _addItem.Text = "Add to GRN";
            }
            _qty.Focus();
            _qty.SelectAll();
        });
    }

    private void EditItem(int rowIndex)
    {
        var id = Conv.Str(_items.Rows[rowIndex].Cells["Product ID"].Value);
        if (id.Length > 0) SelectProduct(id);
    }

    private void ShowLineTotal() =>
        _lineTotal.Text = "Line total: " + Ui.Money(Conv.Int(_qty.Text) * Validators.Money(_cost.Text));

    private void ClearItemInputs()
    {
        _selectedProductId = null;
        _pName.Text = "-";
        _pInfo.Text = "Select a product from the list above (type to search, Enter to select). Details fill automatically.";
        _currentStock.Clear();
        _qty.Clear(); _cost.Clear(); _selling.Clear(); _wholesale.Clear();
        _addItem.Text = "Add to GRN";
        ShowLineTotal();
    }

    private void AddItem()
    {
        var v = new ValidationList();
        if (_selectedProductId == null) v.Add(_picker.SearchBox, "Select a product first.");
        var qty = Conv.Int(_qty.Text);
        if (qty <= 0) v.Add(_qty, "Quantity must be greater than zero.");
        v.Required(_cost, "Cost Price");
        v.Required(_selling, "Selling Price");
        v.Required(_wholesale, "Wholesale Price");
        if (!v.Ok) return;
        var cost = Validators.Money(_cost.Text);
        var sell = Validators.Money(_selling.Text);
        var whole = Validators.Money(_wholesale.Text);
        if (sell < cost && !Ui.Confirm("Selling price is lower than cost price. Continue?")) return;

        var row = _itemTable.Rows.Cast<DataRow>().FirstOrDefault(x => Conv.Str(x["Product ID"]) == _selectedProductId);
        if (row == null)
        {
            row = _itemTable.NewRow();
            _itemTable.Rows.Add(row);
        }
        var p = Repo.Product(_selectedProductId);
        List<(string Imei, string Imei2)> imeis = null;
        if (Conv.Int(p["TrackImei"]) == 1)
        {
            var current = row.RowState == DataRowState.Detached || row["ImeiText"] == DBNull.Value ? null : Conv.Str(row["ImeiText"]);
            imeis = ImeiEntryDialog.Ask(this, Conv.Str(p["ProductName"]), qty, current);
            if (imeis == null)
            {
                if (row["Product ID"] == DBNull.Value) _itemTable.Rows.Remove(row);
                return;
            }
            // the same IMEI must not be on another line of this GRN
            var others = new HashSet<string>(_itemTable.Rows.Cast<DataRow>().Where(x => x != row && x["ImeiText"] != DBNull.Value)
                .SelectMany(x => Repo.ParseImeis(Conv.Str(x["ImeiText"]))).SelectMany(x => new[] { x.Imei, x.Imei2 }).Where(x => x != null),
                StringComparer.OrdinalIgnoreCase);
            var dup = imeis.SelectMany(x => new[] { x.Imei, x.Imei2 }).FirstOrDefault(x => x != null && others.Contains(x));
            if (dup != null)
            {
                Ui.Warn($"IMEI {dup} is already on another line of this GRN.");
                if (row["Product ID"] == DBNull.Value) _itemTable.Rows.Remove(row);
                return;
            }
        }
        row["Product ID"] = _selectedProductId;
        row["SKU"] = Conv.Str(p["SKU"]);
        row["Product Name"] = Conv.Str(p["ProductName"]);
        row["Current Stock"] = Conv.Int(p["CurrentStock"]);
        row["Qty"] = qty;
        row["Cost Price"] = cost;
        row["Selling Price"] = sell;
        row["Wholesale Price"] = whole;
        row["Line Total"] = qty * cost;
        row["ImeiText"] = imeis == null ? (object)DBNull.Value : Repo.JoinImeis(imeis);
        row["IMEIs"] = imeis == null ? "" : string.Join(", ", imeis.Select(x => x.Imei));
        ClearItemInputs();
        UpdateTotals();
        _picker.FocusSearch();
    }

    private void RemoveItem()
    {
        if (_items.CurrentRow == null) { Ui.Warn("Select an item to remove."); return; }
        var id = Conv.Str(_items.CurrentRow.Cells["Product ID"].Value);
        var row = _itemTable.Rows.Cast<DataRow>().FirstOrDefault(x => Conv.Str(x["Product ID"]) == id);
        if (row != null) _itemTable.Rows.Remove(row);
        UpdateTotals();
    }

    private decimal Total => _itemTable.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Line Total"]));

    private void UpdateTotals()
    {
        var total = Total;
        var qty = _itemTable.Rows.Cast<DataRow>().Sum(r => Conv.Int(r["Qty"]));
        _grandTotal.Text = "Rs. " + Ui.Money(total);
        _totals.Text = $"{_itemTable.Rows.Count} item(s), {qty} unit(s)";
        var payable = total - Validators.Money(_paid.Text);
        _balance.Text = "Payable to supplier: Rs. " + Ui.Money(payable);
        _balance.ForeColor = payable > 0 ? Theme.Danger : Theme.Success;
    }

    private void SaveGrn()
    {
        var v = new ValidationList();
        v.RequiredSelection(_supplier, "Supplier");
        if (_itemTable.Rows.Count == 0) v.Add(_picker.SearchBox, "Add at least one product.");
        var total = Total;
        var paid = Validators.Money(_paid.Text);
        if (paid > total) v.Add(_paid, "Paid amount cannot be more than the GRN total.");
        if (!v.Ok) return;
        if (!Ui.Confirm($"Save GRN for Rs. {Ui.Money(total)}?\nStock and product prices will be updated.")) return;

        string grnNo = null;
        var ok = Ui.Try(() =>
        {
            grnNo = Db.Transaction(tx =>
            {
                var no = IdGenerator.Grn(tx);
                tx.Execute(@"INSERT INTO GRN (GRNNumber, GRNDate, SupplierId, SupplierInvoiceNo, TotalAmount, PaidAmount, Remarks, UserId)
                             VALUES (@g, @d, @s, @si, @t, @p, @r, @u)",
                    ("@g", no), ("@d", _date.Value), ("@s", _supplier.SelectedValue), ("@si", Conv.DbNullIfEmpty(_supplierInvoice.Text)),
                    ("@t", total), ("@p", paid), ("@r", Conv.DbNullIfEmpty(_remarks.Text)), ("@u", Session.User.UserId));
                foreach (DataRow r in _itemTable.Rows)
                {
                    var pid = Conv.Str(r["Product ID"]);
                    var qty = Conv.Int(r["Qty"]);
                    var before = tx.Int("SELECT CurrentStock FROM Products WHERE ProductId = @p", ("@p", pid));
                    var imeiText = r["ImeiText"] == DBNull.Value ? null : Conv.Str(r["ImeiText"]);
                    var track = tx.Int("SELECT TrackImei FROM Products WHERE ProductId = @p", ("@p", pid)) == 1;
                    if (track)
                    {
                        var list = Repo.ParseImeis(imeiText);
                        if (list.Count != qty) throw new BusinessException($"{r["Product Name"]}: {qty} IMEI(s) needed, {list.Count} entered.");
                        Repo.AddUnits(tx, pid, list, Conv.Dec(r["Cost Price"]), no);
                    }
                    tx.Execute(@"INSERT INTO GRNItems (GRNNumber, ProductId, StockBefore, Quantity, CostPrice, SellingPrice, WholesalePrice, LineTotal, Imeis)
                                 VALUES (@g, @p, @b, @q, @c, @s, @w, @lt, @im)",
                        ("@g", no), ("@p", pid), ("@b", before), ("@q", qty), ("@c", Conv.Dec(r["Cost Price"])),
                        ("@s", Conv.Dec(r["Selling Price"])), ("@w", Conv.Dec(r["Wholesale Price"])), ("@lt", Conv.Dec(r["Line Total"])),
                        ("@im", track ? (object)imeiText : DBNull.Value));
                    tx.Execute(@"UPDATE Products SET CurrentStock = CurrentStock + @q, CostPrice = @c, SellingPrice = @s,
                                 WholesalePrice = @w, UpdatedAt = datetime('now', 'localtime') WHERE ProductId = @p",
                        ("@p", pid), ("@q", qty), ("@c", Conv.Dec(r["Cost Price"])), ("@s", Conv.Dec(r["Selling Price"])), ("@w", Conv.Dec(r["Wholesale Price"])));
                    Repo.LogStock(tx, pid, "GRN", qty, no);
                }
                return no;
            });
        });
        if (!ok) return;
        Ui.Info($"GRN {grnNo} saved successfully.");
        NewGrn(false);
        _picker.Search();
    }

    private void History()
    {
        var dt = Ui.TryGet(() => Db.Query(@"
            SELECT g.GRNDate AS [Date], g.GRNNumber AS [GRN No], s.SupplierName AS Supplier, g.SupplierInvoiceNo AS [Supplier Inv],
                   p.SKU, p.ProductName AS Product, gi.StockBefore AS [Stock Before], gi.Quantity AS Qty, gi.CostPrice AS Cost,
                   gi.LineTotal AS [Line Total], g.TotalAmount AS [GRN Total], g.PaidAmount AS [Paid],
                   REPLACE(IFNULL(gi.Imeis, ''), char(10), ', ') AS IMEIs
            FROM GRN g JOIN Suppliers s ON s.SupplierId = g.SupplierId
            JOIN GRNItems gi ON gi.GRNNumber = g.GRNNumber JOIN Products p ON p.ProductId = gi.ProductId
            ORDER BY g.GRNDate DESC, g.GRNNumber DESC LIMIT 1000"));
        if (dt == null) return;
        using var f = new GridViewerForm("GRN History", dt);
        f.ShowDialog(this);
    }
}
