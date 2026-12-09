namespace PhonePOS.Forms;

/// <summary>04 - Product management: phones (IMEI tracked) and accessories.</summary>
public class ProductManagementForm : MasterFormBase
{
    private readonly TextBox _id = Ui.Txt(true);
    private readonly TextBox _sku = Ui.Txt(false, 50);
    private readonly TextBox _name = Ui.Txt(false, 150);
    private readonly ComboBox _brand = Ui.Combo(true);
    private readonly ComboBox _category = Ui.Combo(true);
    private readonly TextBox _model = Ui.Txt(false, 80);
    private readonly ComboBox _storage = Ui.Combo(true);
    private readonly ComboBox _ram = Ui.Combo(true);
    private readonly TextBox _color = Ui.Txt(false, 40);
    private readonly TextBox _warranty = Ui.IntBox();
    private readonly CheckBox _trackImei = new CheckBox
    {
        Text = "Track IMEI / serial for each unit", AutoSize = true, Font = Theme.Body, Margin = new Padding(3, 7, 3, 3)
    };
    private readonly TextBox _cost = Ui.MoneyBox();
    private readonly TextBox _selling = Ui.MoneyBox();
    private readonly TextBox _wholesale = Ui.MoneyBox();
    private readonly TextBox _minStock = Ui.IntBox();
    private readonly TextBox _location = Ui.Txt(false, 30);
    private readonly TextBox _stock = Ui.IntBox();
    private readonly TextBox _desc = Ui.Txt(false, 300);
    private readonly Label _margin = Ui.Lbl("", Theme.Small, Theme.Muted);
    private int _loadedStock;
    private bool _loadedTrack;

    public static readonly string[] StorageOptions = { "", "16GB", "32GB", "64GB", "128GB", "256GB", "512GB", "1TB" };
    public static readonly string[] RamOptions = { "", "2GB", "3GB", "4GB", "6GB", "8GB", "12GB", "16GB" };

    public ProductManagementForm() : base("Product Management", "Phones, tablets and accessories - prices, stock, warranty and IMEI tracking", 3,
        "Search name / model / SKU / brand / IMEI")
    {
        foreach (var x in StorageOptions) _storage.Items.Add(x);
        foreach (var x in RamOptions) _ram.Items.Add(x);
        Fields.Add("Product ID", _id, true);
        Fields.Add("SKU / Barcode", Ui.WithButton(_sku, Ui.Btn("Auto", Theme.Neutral, (s, e) => Ui.Try(() => _sku.Text = IdGenerator.Sku()), 52, 27)), true);
        Fields.Add("Category", Ui.WithButton(_category, Ui.SmallPlus((s, e) => AddLookup(LookupKind.Category, _category))), true);
        Fields.Add("Brand", Ui.WithButton(_brand, Ui.SmallPlus((s, e) => AddLookup(LookupKind.Brand, _brand))), true);
        Fields.Add("Model", _model);
        Fields.Add("Color", _color);
        Fields.Add("Storage", _storage);
        Fields.Add("RAM", _ram);
        Fields.Add("Warranty (months)", _warranty, true);
        Fields.Add("Product Name", Ui.WithButton(_name, Ui.Btn("Auto", Theme.Neutral, (s, e) => AutoName(), 52, 27)), true, 2);
        Fields.Add("IMEI", _trackImei);
        Fields.Add("Cost Price", _cost, true);
        Fields.Add("Selling Price", _selling, true);
        Fields.Add("Wholesale Price", _wholesale, true);
        Fields.Add("Minimum Stock", _minStock, true);
        Fields.Add("Current Stock", _stock, true);
        Fields.Add("Location", _location);
        Fields.Add("Profit Margin", _margin);
        Fields.Add("Description", _desc, false, 2);

        _cost.TextChanged += (s, e) => ShowMargin();
        _selling.TextChanged += (s, e) => ShowMargin();
        _trackImei.CheckedChanged += (s, e) => ApplyTrackMode();
        _category.SelectedIndexChanged += (s, e) =>
        {
            // phones / tablets / watches are normally IMEI / serial tracked
            if (IsEditing || !(_category.SelectedItem is DataRowView v)) return;
            var c = Conv.Str(v["CategoryName"]);
            _trackImei.Checked = c.Contains("Phone") || c.Contains("Tablet") || c.Contains("Watch");
            if (_warranty.Text == "0" && _trackImei.Checked) _warranty.Text = "12";
        };
        AddButton("Add Stock", Theme.Success, (s, e) => AddStock(), 110);
        AddButton("IMEI Units", Theme.Accent, (s, e) => ShowUnits(), 110);
        AddButton("View Details", Theme.Teal, (s, e) => ViewDetails(), 120);
        AddButton("Print Sticker", Theme.Purple, (s, e) => PrintSticker(), 120);
        Grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) ViewDetails(); };
    }

    protected override string KeyColumn => "Product ID";

    protected override void InitData()
    {
        Ui.Bind(_brand, Repo.Brands(), "BrandId", "BrandName");
        Ui.Bind(_category, Repo.Categories(), "CategoryId", "CategoryName");
    }

    private void AddLookup(LookupKind kind, ComboBox combo)
    {
        using var f = new LookupForm(kind);
        var result = f.ShowDialog(this);
        Ui.Try(() =>
        {
            var current = combo.SelectedValue;
            var dt = kind == LookupKind.Brand ? Repo.Brands() : Repo.Categories();
            var vm = combo.ValueMember; var dm = combo.DisplayMember;
            Ui.Bind(combo, dt, vm, dm, result == DialogResult.OK && f.SelectedId.HasValue ? f.SelectedId.Value : current);
        });
    }

    /// <summary>Builds a name like "Samsung Galaxy A15 6GB/128GB Black".</summary>
    private void AutoName()
    {
        var parts = new List<string>();
        if (_brand.SelectedItem is DataRowView b) parts.Add(Conv.Str(b["BrandName"]));
        if (_model.Text.Trim().Length > 0) parts.Add(_model.Text.Trim());
        var mem = string.Join("/", new[] { _ram.Text.Trim(), _storage.Text.Trim() }.Where(x => x.Length > 0));
        if (mem.Length > 0) parts.Add(mem);
        if (_color.Text.Trim().Length > 0) parts.Add(_color.Text.Trim());
        if (parts.Count == 0) { Ui.Warn("Select the brand and type the model first."); return; }
        _name.Text = string.Join(" ", parts);
    }

    private void ApplyTrackMode()
    {
        // stock can always be typed; for IMEI products the app asks for the IMEI of each phone added
        // (or which phones to remove) when the product is saved
        _stock.ReadOnly = false;
        _stock.BackColor = Color.White;
    }

    /// <summary>
    /// IMEI products: makes the phones in stock match the stock typed in the form.
    /// More phones -> asks for the new IMEIs; fewer -> asks which phones to remove.
    /// Returns false when the user cancels. The changes are applied later inside the save transaction.
    /// </summary>
    private bool PrepareImeiChange(string productId, int target, out List<(string Imei, string Imei2)> add, out List<int> remove)
    {
        add = null; remove = null;
        var units = productId == null ? 0
            : Db.Int("SELECT COUNT(*) FROM ProductUnits WHERE ProductId = @p AND Status = 'In Stock'", ("@p", productId));
        var name = _name.Text.Trim();
        if (target > units)
        {
            add = ImeiEntryDialog.Ask(this, name + $"  -  enter the IMEI of {target - units} phone(s)", target - units);
            if (add == null) { Ui.Warn($"Stock was not saved. Enter the IMEI of each phone ({target - units}), or set Current Stock to {units}."); return false; }
        }
        else if (target < units)
        {
            var picked = ImeiPickDialog.Ask(this, productId, name + $"  -  select {units - target} phone(s) to REMOVE from stock", units - target);
            if (picked == null) return false;
            remove = picked.Select(x => x.UnitId).ToList();
        }
        return true;
    }

    private static void ApplyImeiChange(DbTx tx, string productId, decimal cost, List<(string Imei, string Imei2)> add, List<int> remove)
    {
        if (add != null) Repo.AddUnits(tx, productId, add, cost, null);
        if (remove != null)
            foreach (var u in remove)
            {
                if (tx.Int("SELECT COUNT(*) FROM HeldBillItems WHERE UnitId = @u", ("@u", u)) > 0)
                    throw new BusinessException("A selected phone is in a held bill. Recall or delete that bill first.");
                if (tx.Execute("DELETE FROM ProductUnits WHERE UnitId = @u AND Status = 'In Stock'", ("@u", u)) == 0)
                    throw new BusinessException("A selected phone is no longer in stock.");
            }
    }

    protected override DataTable LoadData(string search) => Repo.SearchProducts(search, "All", null, null, "All", 2000);

    protected override void OnGridLoaded()
    {
        foreach (DataGridViewRow row in Grid.Rows)
        {
            var stock = Conv.Int(row.Cells["Stock"].Value);
            var min = Conv.Int(row.Cells["Min Stock"].Value);
            if (stock <= 0) row.DefaultCellStyle.BackColor = Theme.OutStockBack;
            else if (stock <= min) row.DefaultCellStyle.BackColor = Theme.LowStockBack;
        }
    }

    private void ShowMargin()
    {
        var c = Validators.Money(_cost.Text);
        var s = Validators.Money(_selling.Text);
        if (c > 0 && s > 0)
        {
            var m = s - c;
            _margin.Text = $"Rs. {Ui.Money(m)}  ({m * 100 / c:0.#}% on cost)";
            _margin.ForeColor = m >= 0 ? Theme.Success : Theme.Danger;
        }
        else _margin.Text = "";
    }

    protected override void ClearFields()
    {
        _id.Text = IdGenerator.Product();
        _sku.Text = IdGenerator.Sku();
        foreach (var t in new[] { _name, _model, _color, _location, _desc }) t.Clear();
        _storage.Text = _ram.Text = "";
        _cost.Text = _selling.Text = _wholesale.Text = "";
        _minStock.Text = "2";
        _warranty.Text = "0";
        _stock.Text = "0";
        _brand.SelectedIndex = _category.SelectedIndex = -1;
        _brand.Text = _category.Text = "";
        _trackImei.Checked = false;
        _loadedStock = 0;
        _loadedTrack = false;
        ApplyTrackMode();
        _margin.Text = "";
        _name.Focus();
    }

    protected override void LoadRecord(string id)
    {
        var r = Repo.Product(id);
        if (r == null) return;
        _id.Text = Conv.Str(r["ProductId"]);
        _sku.Text = Conv.Str(r["SKU"]);
        _name.Text = Conv.Str(r["ProductName"]);
        _brand.SelectedValue = Conv.Int(r["BrandId"]);
        _category.SelectedValue = Conv.Int(r["CategoryId"]);
        _model.Text = Conv.Str(r["Model"]);
        _storage.Text = Conv.Str(r["Storage"]);
        _ram.Text = Conv.Str(r["Ram"]);
        _color.Text = Conv.Str(r["Color"]);
        _warranty.Text = Conv.Int(r["WarrantyMonths"]).ToString();
        _cost.Text = Conv.Dec(r["CostPrice"]).ToString("0.00", CultureInfo.InvariantCulture);
        _selling.Text = Conv.Dec(r["SellingPrice"]).ToString("0.00", CultureInfo.InvariantCulture);
        _wholesale.Text = Conv.Dec(r["WholesalePrice"]).ToString("0.00", CultureInfo.InvariantCulture);
        _minStock.Text = Conv.Int(r["MinimumStock"]).ToString();
        _location.Text = Conv.Str(r["Location"]);
        _desc.Text = Conv.Str(r["Description"]);
        _loadedStock = Conv.Int(r["CurrentStock"]);
        _stock.Text = _loadedStock.ToString();
        _loadedTrack = Conv.Int(r["TrackImei"]) == 1;
        _trackImei.Checked = _loadedTrack;
        ApplyTrackMode();
    }

    private bool ValidateInput()
    {
        var v = new ValidationList();
        v.Required(_sku, "SKU Code");
        v.Required(_name, "Product Name");
        v.RequiredSelection(_brand, "Brand");
        v.RequiredSelection(_category, "Category");
        v.Required(_cost, "Cost Price");
        v.Required(_selling, "Selling Price");
        v.Required(_wholesale, "Wholesale Price");
        v.Required(_minStock, "Minimum Stock");
        v.Required(_warranty, "Warranty (months)");
        v.Required(_stock, "Current Stock");
        if (_sku.Text.Trim().Length > 0 &&
            Db.Int("SELECT COUNT(*) FROM Products WHERE SKU = @s AND ProductId <> @id", ("@s", _sku.Text.Trim()), ("@id", _id.Text)) > 0)
            v.Add(_sku, "SKU Code already exists. SKU must be unique.");
        if (!v.Ok) return false;

        var cost = Validators.Money(_cost.Text);
        var sell = Validators.Money(_selling.Text);
        var whole = Validators.Money(_wholesale.Text);
        if (sell < cost && !Ui.Confirm("Selling price is LOWER than cost price. Save anyway?")) return false;
        if (whole > sell && !Ui.Confirm("Wholesale price is HIGHER than selling price. Save anyway?")) return false;
        if (whole < cost && !Ui.Confirm("Wholesale price is LOWER than cost price. Save anyway?")) return false;
        return true;
    }

    private (string, object)[] Params(string id) => new (string, object)[]
    {
        ("@id", id), ("@sku", _sku.Text.Trim()), ("@n", _name.Text.Trim()),
        ("@b", _brand.SelectedValue), ("@c", _category.SelectedValue),
        ("@mo", Conv.DbNullIfEmpty(_model.Text)), ("@sto", Conv.DbNullIfEmpty(_storage.Text)), ("@ram", Conv.DbNullIfEmpty(_ram.Text)),
        ("@col", Conv.DbNullIfEmpty(_color.Text)), ("@w", Conv.Int(_warranty.Text)), ("@ti", _trackImei.Checked),
        ("@cp", Validators.Money(_cost.Text)), ("@sp", Validators.Money(_selling.Text)), ("@wp", Validators.Money(_wholesale.Text)),
        ("@min", Conv.Int(_minStock.Text)), ("@loc", Conv.DbNullIfEmpty(_location.Text)), ("@st", Conv.Int(_stock.Text)),
        ("@d", Conv.DbNullIfEmpty(_desc.Text))
    };

    protected override bool Insert()
    {
        if (!ValidateInput()) return false;
        List<(string Imei, string Imei2)> add = null;
        if (_trackImei.Checked && Conv.Int(_stock.Text) > 0 && !PrepareImeiChange(null, Conv.Int(_stock.Text), out add, out _)) return false;
        Db.Transaction(tx =>
        {
            var id = IdGenerator.Product(tx);
            tx.Execute(@"INSERT INTO Products (ProductId, SKU, ProductName, BrandId, CategoryId, Model, Storage, Ram, Color,
                           WarrantyMonths, TrackImei, CostPrice, SellingPrice, WholesalePrice, MinimumStock, Location, CurrentStock, Description)
                         VALUES (@id, @sku, @n, @b, @c, @mo, @sto, @ram, @col, @w, @ti, @cp, @sp, @wp, @min, @loc, @st, @d)", Params(id));
            if (add != null) ApplyImeiChange(tx, id, Validators.Money(_cost.Text), add, null);
            var st = Conv.Int(_stock.Text);
            if (st != 0) Repo.LogStock(tx, id, "OPENING", st, _trackImei.Checked ? "Opening stock (IMEI)" : "Opening stock");
        });
        return true;
    }

    protected override bool UpdateRecord()
    {
        if (!ValidateInput()) return false;
        var newStock = Conv.Int(_stock.Text);
        if (newStock != _loadedStock &&
            !Ui.Confirm($"Current stock will be changed from {_loadedStock} to {newStock} (stock adjustment). Continue?"))
            return false;
        List<(string Imei, string Imei2)> add = null;
        List<int> remove = null;
        if (_trackImei.Checked && !PrepareImeiChange(EditingId, newStock, out add, out remove)) return false;
        Db.Transaction(tx =>
        {
            var dbStock = tx.Int("SELECT CurrentStock FROM Products WHERE ProductId = @id", ("@id", EditingId));
            if (_trackImei.Checked) ApplyImeiChange(tx, EditingId, Validators.Money(_cost.Text), add, remove);
            var p = Params(EditingId).Select(x => x.Item1 == "@st" ? ("@st", (object)newStock) : x).ToArray();
            tx.Execute(@"UPDATE Products SET SKU = @sku, ProductName = @n, BrandId = @b, CategoryId = @c, Model = @mo, Storage = @sto,
                           Ram = @ram, Color = @col, WarrantyMonths = @w, TrackImei = @ti, CostPrice = @cp, SellingPrice = @sp,
                           WholesalePrice = @wp, MinimumStock = @min, Location = @loc, CurrentStock = @st, Description = @d,
                           UpdatedAt = datetime('now', 'localtime')
                         WHERE ProductId = @id", p);
            if (newStock != dbStock) Repo.LogStock(tx, EditingId, "ADJUSTMENT", newStock - dbStock,
                add != null ? "Stock added (IMEI)" : remove != null ? "Phones removed (IMEI)" : "Manual adjustment");
        });
        return true;
    }

    protected override bool DeleteRecord()
    {
        var used = Db.Int(@"SELECT (SELECT COUNT(*) FROM SaleItems WHERE ProductId = @id) + (SELECT COUNT(*) FROM GRNItems WHERE ProductId = @id)
                                 + (SELECT COUNT(*) FROM PurchaseReturnItems WHERE ProductId = @id)", ("@id", EditingId));
        if (used > 0)
        {
            Db.Execute("UPDATE Products SET IsActive = 0, UpdatedAt = datetime('now', 'localtime') WHERE ProductId = @id", ("@id", EditingId));
            Ui.Info("This product has sales/purchase history, so it was hidden (deactivated) instead of deleted.");
        }
        else
        {
            Db.Transaction(tx =>
            {
                tx.Execute("DELETE FROM HeldBillItems WHERE ProductId = @id", ("@id", EditingId));
                tx.Execute("DELETE FROM Products WHERE ProductId = @id", ("@id", EditingId));
            });
            Ui.Info("Product deleted.");
        }
        return true;
    }

    /// <summary>Quick stock-in for the selected product (phones: scan the IMEIs). For supplier purchases use GRN.</summary>
    private void AddStock()
    {
        var id = IsEditing ? EditingId : Ui.SelectedValue(Grid, KeyColumn);
        if (string.IsNullOrEmpty(id)) { Ui.Warn("Select a product in the list first (or save the new product)."); return; }
        var r = Repo.Product(id);
        var name = Conv.Str(r["ProductName"]);
        var track = Conv.Int(r["TrackImei"]) == 1;
        var qty = InputDialog.AskInt(this, "Add Stock", $"How many to add to {name}?\n(Current stock: {Conv.Int(r["CurrentStock"])})", 1);
        if (qty == null) return;
        if (qty.Value <= 0) { Ui.Warn("Enter a quantity of 1 or more."); return; }
        List<(string Imei, string Imei2)> imeis = null;
        if (track)
        {
            imeis = ImeiEntryDialog.Ask(this, name + $"  -  enter the IMEI of {qty.Value} phone(s)", qty.Value);
            if (imeis == null) return;
        }
        if (!Ui.Try(() => Db.Transaction(tx =>
            {
                if (imeis != null) Repo.AddUnits(tx, id, imeis, Conv.Dec(r["CostPrice"]), null);
                tx.Execute("UPDATE Products SET CurrentStock = CurrentStock + @q, UpdatedAt = datetime('now', 'localtime') WHERE ProductId = @p",
                    ("@q", qty.Value), ("@p", id));
                Repo.LogStock(tx, id, "ADJUSTMENT", qty.Value, track ? "Stock added (IMEI)" : "Stock added");
            }))) return;
        Ui.Info($"{qty.Value} added to {name}. New stock: {Repo.Stock(id)}.\n\nTip: for stock bought from a supplier use GRN, so the supplier payable is updated too.");
        RefreshGrid();
        if (IsEditing) Ui.Try(() => LoadRecord(EditingId));
    }

    private void ShowUnits()
    {
        var id = IsEditing ? EditingId : Ui.SelectedValue(Grid, KeyColumn);
        if (string.IsNullOrEmpty(id)) { Ui.Warn("Select a product first."); return; }
        if (!Repo.TracksImei(id)) { Ui.Warn("This product does not track IMEI numbers. Tick 'Track IMEI' and Update first."); return; }
        using (var f = new ProductUnitsForm(id)) f.ShowDialog(this);
        RefreshGrid();
        if (IsEditing) Ui.Try(() => LoadRecord(EditingId));
    }

    private void PrintSticker()
    {
        var id = IsEditing ? EditingId : Ui.SelectedValue(Grid, KeyColumn);
        if (string.IsNullOrEmpty(id)) { Ui.Warn("Select a product first."); return; }
        Ui.Try(() => { using var f = new StickerPrintForm(id); f.ShowDialog(this); });
    }

    private void ViewDetails()
    {
        var id = IsEditing ? EditingId : Ui.SelectedValue(Grid, KeyColumn);
        if (string.IsNullOrEmpty(id)) { Ui.Warn("Select a product first."); return; }
        using var f = new ProductDetailsForm(id);
        f.ShowDialog(this);
    }
}
