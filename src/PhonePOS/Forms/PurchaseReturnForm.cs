namespace PhonePOS.Forms;

/// <summary>Return faulty / wrong items to a supplier (phones by IMEI). Reduces stock and the supplier payable.</summary>
public class PurchaseReturnForm : Form
{
    private readonly TextBox _returnNo = Ui.Txt(true);
    private readonly DateTimePicker _date = Ui.Date(true);
    private readonly ComboBox _supplier = Ui.Combo(true);
    private readonly ComboBox _grn = Ui.Combo();
    private readonly TextBox _reason = Ui.Txt(false, 250);
    private readonly ProductPicker _picker = new ProductPicker(false, true);
    private readonly Label _pName = Ui.Lbl("-", Theme.H3);
    private readonly TextBox _stock = Ui.Txt(true);
    private readonly TextBox _qty = Ui.IntBox();
    private readonly TextBox _cost = Ui.MoneyBox();
    private readonly DataGridView _items = Ui.Grid();
    private readonly DataTable _table = new DataTable();
    private readonly Label _total = Ui.Lbl("Rs. 0.00", Theme.F(18f, FontStyle.Bold), Theme.Accent);
    private string _productId;

    public PurchaseReturnForm()
    {
        Ui.StyleForm(this, "Purchase Returns", 1200, 760);
        var root = Ui.RootP(this, 0, 0, 45, 0, 55, 0);
        root.Controls.Add(Ui.Header("Purchase Returns", "Send items back to the supplier (phones: pick the IMEIs). Stock is reduced and the amount is deducted from the supplier payable."), 0, 0);

        var info = new FieldLayout(3, 100);
        info.Add("Return No", _returnNo, true);
        info.Add("Date", _date, true);
        info.Add("Supplier", _supplier, true);
        info.Add("GRN Ref", _grn);
        info.Add("Reason", _reason, false, 2);
        root.Controls.Add(Ui.Card(info), 0, 1);
        root.Controls.Add(Ui.Card(_picker, false, 8), 0, 2);

        _stock.Width = 70; _qty.Width = 70; _cost.Width = 100;
        foreach (var c in new Control[] { _stock, _qty, _cost }) c.Anchor = AnchorStyles.Left;
        var inputs = Ui.Flow(_pName, Ui.Lbl("Current Stock", Theme.BodyBold), _stock, Ui.Lbl("Return Qty *", Theme.BodyBold), _qty,
            Ui.Lbl("Cost Price *", Theme.BodyBold), _cost, Ui.Btn("Add Item", Theme.Success, (s, e) => AddItem(), 110, 30));
        inputs.BackColor = Theme.Surface;
        root.Controls.Add(Ui.Card(inputs, true, 8), 0, 3);

        _table.Columns.Add("Product ID", typeof(string));
        _table.Columns.Add("SKU", typeof(string));
        _table.Columns.Add("Product Name", typeof(string));
        _table.Columns.Add("Qty", typeof(int));
        _table.Columns.Add("Cost Price", typeof(decimal));
        _table.Columns.Add("Line Total", typeof(decimal));
        _table.Columns.Add("IMEIs", typeof(string));
        _table.Columns.Add("UnitIds", typeof(string));
        _items.DataSource = _table;
        _items.DataBindingComplete += (s, e) => { if (_items.Columns.Contains("UnitIds")) _items.Columns["UnitIds"].Visible = false; };
        root.Controls.Add(Ui.Card(_items, false, 0), 0, 4);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var t = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Surface };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.Controls.Add(Ui.Lbl("Return Total", Theme.Body, Theme.Muted));
        t.Controls.Add(_total);
        footer.Controls.Add(t, 0, 0);
        footer.Controls.Add(Ui.Flow(
            Ui.Btn("Remove Item", Theme.Danger, (s, e) => RemoveItem(), 120),
            Ui.Btn("New Return", Theme.Neutral, (s, e) => NewReturn(true), 120),
            Ui.Btn("Save Return", Theme.Primary, (s, e) => SaveReturn(), 140, 44)), 1, 0);
        root.Controls.Add(Ui.Card(footer), 0, 5);

        _picker.ProductChosen += SelectProduct;
        _supplier.SelectedIndexChanged += (s, e) => LoadGrns();
        _qty.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddItem(); } };
        Load += (s, e) => Ui.Try(() =>
        {
            Ui.Bind(_supplier, Repo.Suppliers(), "SupplierId", "Display");
            _picker.Initialize();
            NewReturn(false);
        });
    }

    private void LoadGrns()
    {
        if (_supplier.SelectedValue is not string sid) { _grn.DataSource = null; return; }
        Ui.Try(() =>
        {
            var dt = Db.Query(@"SELECT GRNNumber, GRNNumber || '  (' || strftime('%d/%m/%Y', GRNDate) || ')' AS Display
                                FROM GRN WHERE SupplierId = @s ORDER BY GRNDate DESC", ("@s", sid));
            var none = dt.NewRow(); none["GRNNumber"] = ""; none["Display"] = "(none)"; dt.Rows.InsertAt(none, 0);
            Ui.Bind(_grn, dt, "GRNNumber", "Display", "");
        });
    }

    private void NewReturn(bool confirm)
    {
        if (confirm && _table.Rows.Count > 0 && !Ui.Confirm("Discard the current return?")) return;
        Ui.Try(() => _returnNo.Text = IdGenerator.PurchaseReturn());
        _date.Value = DateTime.Now;
        _reason.Clear();
        _table.Rows.Clear();
        _productId = null; _pName.Text = "-"; _stock.Clear(); _qty.Clear(); _cost.Clear();
        UpdateTotal();
    }

    private void SelectProduct(string id)
    {
        Ui.Try(() =>
        {
            var r = Repo.Product(id);
            _productId = id;
            _pName.Text = Conv.Str(r["ProductName"]);
            _stock.Text = Conv.Int(r["CurrentStock"]).ToString();
            // default cost = last GRN cost from this supplier, else product cost
            var last = Db.Scalar(@"SELECT gi.CostPrice FROM GRNItems gi JOIN GRN g ON g.GRNNumber = gi.GRNNumber
                                   WHERE gi.ProductId = @p AND g.SupplierId = @s ORDER BY g.GRNDate DESC LIMIT 1",
                ("@p", id), ("@s", _supplier.SelectedValue));
            var cost = last != null ? Conv.Dec(last) : Conv.Dec(r["CostPrice"]);
            _cost.Text = cost.ToString("0.00", CultureInfo.InvariantCulture);
            _qty.Text = "1";
            _qty.Focus(); _qty.SelectAll();
        });
    }

    private void AddItem()
    {
        if (_productId == null) { Ui.Warn("Select a product first."); return; }
        var qty = Conv.Int(_qty.Text);
        var stock = Repo.Stock(_productId);
        var already = _table.Rows.Cast<DataRow>().Where(x => Conv.Str(x["Product ID"]) == _productId).Sum(x => Conv.Int(x["Qty"]));
        if (qty <= 0) { Ui.Warn("Enter a quantity."); return; }
        if (qty > stock) { Ui.Warn($"Cannot return {qty}. Only {stock} in stock."); return; }
        var cost = Validators.Money(_cost.Text);
        var r = Repo.Product(_productId);
        var row = _table.Rows.Cast<DataRow>().FirstOrDefault(x => Conv.Str(x["Product ID"]) == _productId);
        if (row == null) { row = _table.NewRow(); _table.Rows.Add(row); }
        else if (already > 0 && !Ui.Confirm("This product is already in the list. Replace the quantity?")) return;
        List<(int UnitId, string Imei)> units = null;
        if (Conv.Int(r["TrackImei"]) == 1)
        {
            var grn = Conv.Str(_grn.SelectedValue);
            units = ImeiPickDialog.Ask(this, _productId, Conv.Str(r["ProductName"]), qty, null, grn.Length > 0 ? grn : null);
            if (units == null)
            {
                if (row["Product ID"] == DBNull.Value) _table.Rows.Remove(row);
                return;
            }
        }
        row["Product ID"] = _productId;
        row["SKU"] = Conv.Str(r["SKU"]);
        row["Product Name"] = Conv.Str(r["ProductName"]);
        row["Qty"] = qty;
        row["Cost Price"] = cost;
        row["Line Total"] = qty * cost;
        row["IMEIs"] = units == null ? "" : string.Join(", ", units.Select(u => u.Imei));
        row["UnitIds"] = units == null ? "" : string.Join(",", units.Select(u => u.UnitId));
        _productId = null; _pName.Text = "-"; _stock.Clear(); _qty.Clear(); _cost.Clear();
        UpdateTotal();
        _picker.FocusSearch();
    }

    private void RemoveItem()
    {
        if (_items.CurrentRow == null) return;
        var id = Conv.Str(_items.CurrentRow.Cells["Product ID"].Value);
        var row = _table.Rows.Cast<DataRow>().FirstOrDefault(x => Conv.Str(x["Product ID"]) == id);
        if (row != null) _table.Rows.Remove(row);
        UpdateTotal();
    }

    private decimal Total => _table.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Line Total"]));
    private void UpdateTotal() => _total.Text = "Rs. " + Ui.Money(Total);

    private void SaveReturn()
    {
        var v = new ValidationList();
        v.RequiredSelection(_supplier, "Supplier");
        if (_table.Rows.Count == 0) v.Add(_picker.SearchBox, "Add at least one product.");
        if (!v.Ok) return;
        if (!Ui.Confirm($"Save purchase return for Rs. {Ui.Money(Total)}? Stock will be reduced.")) return;
        string no = null;
        var ok = Ui.Try(() =>
        {
            no = Db.Transaction(tx =>
            {
                var rn = IdGenerator.PurchaseReturn(tx);
                tx.Execute(@"INSERT INTO PurchaseReturns (ReturnNumber, ReturnDate, SupplierId, GRNNumber, TotalAmount, Reason, UserId)
                             VALUES (@n, @d, @s, @g, @t, @r, @u)",
                    ("@n", rn), ("@d", _date.Value), ("@s", _supplier.SelectedValue), ("@g", Conv.DbNullIfEmpty(Conv.Str(_grn.SelectedValue))),
                    ("@t", Total), ("@r", Conv.DbNullIfEmpty(_reason.Text)), ("@u", Session.User.UserId));
                foreach (DataRow r in _table.Rows)
                {
                    var pid = Conv.Str(r["Product ID"]);
                    var qty = Conv.Int(r["Qty"]);
                    var changed = tx.Execute("UPDATE Products SET CurrentStock = CurrentStock - @q, UpdatedAt = datetime('now', 'localtime') WHERE ProductId = @p AND CurrentStock >= @q",
                        ("@p", pid), ("@q", qty));
                    if (changed == 0) throw new BusinessException($"Not enough stock to return {r["Product Name"]}.");
                    var unitIds = Conv.Str(r["UnitIds"]).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
                    var track = tx.Int("SELECT TrackImei FROM Products WHERE ProductId = @p", ("@p", pid)) == 1;
                    if (track && unitIds.Count != qty) throw new BusinessException($"{r["Product Name"]}: select the IMEI of each phone returned.");
                    foreach (var u in unitIds)
                    {
                        if (tx.Int("SELECT COUNT(*) FROM HeldBillItems WHERE UnitId = @u", ("@u", u)) > 0)
                            throw new BusinessException($"{r["Product Name"]}: a selected phone is in a held bill. Recall or delete that bill first.");
                        if (tx.Execute("UPDATE ProductUnits SET Status = 'Returned', SoldAt = @d, InvoiceNumber = @n WHERE UnitId = @u AND ProductId = @p AND Status = 'In Stock'",
                                ("@u", u), ("@p", pid), ("@d", _date.Value), ("@n", rn)) == 0)
                            throw new BusinessException($"{r["Product Name"]}: a selected phone is no longer in stock.");
                    }
                    tx.Execute(@"INSERT INTO PurchaseReturnItems (ReturnNumber, ProductId, Quantity, CostPrice, LineTotal, Imeis)
                                 VALUES (@n, @p, @q, @c, @lt, @im)",
                        ("@n", rn), ("@p", pid), ("@q", qty), ("@c", Conv.Dec(r["Cost Price"])), ("@lt", Conv.Dec(r["Line Total"])),
                        ("@im", Conv.DbNullIfEmpty(Conv.Str(r["IMEIs"]))));
                    Repo.LogStock(tx, pid, "PURCHASE_RETURN", -qty, rn);
                }
                return rn;
            });
        });
        if (!ok) return;
        Ui.Info($"Purchase return {no} saved.");
        NewReturn(false);
        _picker.Search();
    }
}
