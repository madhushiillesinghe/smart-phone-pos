namespace PhonePOS.Forms;

/// <summary>Read-only product card with stock, purchase and sales history.</summary>
public class ProductDetailsForm : Form
{
    public ProductDetailsForm(string productId)
    {
        Ui.StyleForm(this, "Product Details", 1000, 680);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        Load += (s, e) => Ui.Try(() => Build(root, productId));
    }

    private void Build(TableLayoutPanel root, string id)
    {
        var r = Repo.Product(id) ?? throw new BusinessException("Product not found.");
        root.Controls.Add(Ui.Header(Conv.Str(r["ProductName"]), $"{r["ProductId"]}  •  SKU {r["SKU"]}" + (Conv.Str(r["Model"]).Length > 0 ? $"  •  Model {r["Model"]}" : "")), 0, 0);

        var f = new FieldLayout(3, 120);
        void AddInfo(string label, string value, Color? color = null)
        {
            var l = Ui.Lbl(value, Theme.BodyBold, color);
            f.Add(label, l);
        }
        var stock = Conv.Int(r["CurrentStock"]);
        var min = Conv.Int(r["MinimumStock"]);
        AddInfo("Brand", Conv.Str(r["BrandName"]));
        AddInfo("Category", Conv.Str(r["CategoryName"]));
        var track = Conv.Int(r["TrackImei"]) == 1;
        AddInfo("IMEI Tracking", track ? "Yes - each phone has an IMEI" : "No", track ? Theme.Accent : (Color?)null);
        var spec = string.Join(" / ", new[] { Conv.Str(r["Ram"]), Conv.Str(r["Storage"]), Conv.Str(r["Color"]) }.Where(x => x.Length > 0));
        AddInfo("RAM / Storage / Color", spec.Length == 0 ? "-" : spec);
        var w = Conv.Int(r["WarrantyMonths"]);
        AddInfo("Warranty", w > 0 ? w + " month(s)" : "No warranty");
        AddInfo("Location", Conv.Str(r["Location"]).Length == 0 ? "-" : Conv.Str(r["Location"]));
        AddInfo("Current Stock", stock.ToString(), stock <= 0 ? Theme.Danger : stock <= min ? Theme.Warning : Theme.Success);
        AddInfo("Minimum Stock", min.ToString());
        if (Session.IsAdmin) AddInfo("Cost Price", Ui.Money(Conv.Dec(r["CostPrice"])));
        AddInfo("Selling Price", Ui.Money(Conv.Dec(r["SellingPrice"])));
        AddInfo("Wholesale Price", Ui.Money(Conv.Dec(r["WholesalePrice"])));
        AddInfo("Status", Convert.ToBoolean(r["IsActive"]) ? "Active" : "Inactive");
        var desc = Conv.Str(r["Description"]);
        if (desc.Length > 0) f.Add("Description", Ui.Lbl(desc, Theme.Body), false, 2);
        root.Controls.Add(Ui.Card(f), 0, 1);

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Body };
        AddTab(tabs, "Stock Movements", Db.Query(@"SELECT MovementDate AS [Date], MovementType AS [Type], Quantity AS Qty,
                 BalanceAfter AS [Balance], Reference, UserId AS [User] FROM StockMovements WHERE ProductId = @id ORDER BY Id DESC LIMIT 500", ("@id", id)));
        AddTab(tabs, "Purchase History (GRN)", Db.Query(@"SELECT g.GRNDate AS [Date], g.GRNNumber AS [GRN No], s.SupplierName AS Supplier,
                 gi.Quantity AS Qty, gi.CostPrice AS [Cost], gi.SellingPrice AS [Selling], gi.WholesalePrice AS [Wholesale], gi.LineTotal AS [Total]
                 FROM GRNItems gi JOIN GRN g ON g.GRNNumber = gi.GRNNumber JOIN Suppliers s ON s.SupplierId = g.SupplierId
                 WHERE gi.ProductId = @id ORDER BY g.GRNDate DESC LIMIT 500", ("@id", id)));
        if (track)
            AddTab(tabs, "IMEI Units", Db.Query(@"SELECT u.Imei AS [IMEI 1], IFNULL(u.Imei2, '') AS [IMEI 2], u.Status,
                     IFNULL(u.GRNNumber, '') AS GRN, u.AddedAt AS Added, IFNULL(u.InvoiceNumber, '') AS Invoice, u.SoldAt AS [Sold At]
                     FROM ProductUnits u WHERE u.ProductId = @id
                     ORDER BY CASE u.Status WHEN 'In Stock' THEN 0 ELSE 1 END, u.UnitId DESC LIMIT 2000", ("@id", id)));
        AddTab(tabs, "Sales History", Db.Query(@"SELECT s.SaleDate AS [Date], s.InvoiceNumber AS [Invoice], c.CustomerName AS Customer,
                 IFNULL(si.Imei, '') AS IMEI, si.Quantity AS Qty, si.UnitPrice AS [Unit Price], si.DiscountAmount AS Discount, si.LineTotal AS [Total]
                 FROM SaleItems si JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber JOIN Customers c ON c.CustomerId = s.CustomerId
                 WHERE si.ProductId = @id AND s.Status = 'Completed' ORDER BY s.SaleDate DESC LIMIT 500", ("@id", id)));
        root.Controls.Add(tabs, 0, 2);
    }

    private static void AddTab(TabControl tabs, string title, DataTable dt)
    {
        var page = new TabPage(title + $" ({dt.Rows.Count})") { BackColor = Theme.Surface };
        var g = Ui.Grid();
        page.Controls.Add(g);
        tabs.TabPages.Add(page);
        g.DataSource = dt;
    }
}
