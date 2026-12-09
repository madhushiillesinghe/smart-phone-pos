namespace PhonePOS.Forms;

/// <summary>
/// IMEI / Warranty Check: scan or type an IMEI to see the phone's full history -
/// received (GRN / supplier), sold (invoice / customer), warranty status, repairs and returns.
/// </summary>
public class WarrantyCheckForm : Form
{
    public sealed class WarrantyInfo
    {
        public string Imei, Product, Invoice, CustomerId, Customer, Phone;
        public DateTime SaleDate;
        public int Months;
        public DateTime? Until => Months > 0 ? SaleDate.Date.AddMonths(Months) : (DateTime?)null;
        public bool UnderWarranty => Until.HasValue && DateTime.Today <= Until.Value;
        public int DaysLeft => Until.HasValue ? (int)(Until.Value - DateTime.Today).TotalDays : 0;

        public string Summary =>
            $"Sold on {SaleDate:dd/MM/yyyy} - invoice {Invoice} to {Customer}.  " +
            (Months <= 0 ? "No warranty on this item."
             : UnderWarranty ? $"UNDER WARRANTY until {Until:dd/MM/yyyy} ({DaysLeft} day(s) left)."
             : $"Warranty EXPIRED on {Until:dd/MM/yyyy}.");
    }

    /// <summary>Last completed sale of this IMEI (IMEI 1 or 2), or null when it was never sold here.</summary>
    public static WarrantyInfo Lookup(string imei)
    {
        imei = (imei ?? "").Trim();
        if (imei.Length == 0) return null;
        var r = Db.Row(@"
            SELECT si.Imei, p.ProductName, s.InvoiceNumber, s.SaleDate, si.WarrantyMonths, c.CustomerId, c.CustomerName, c.PhoneNumber
            FROM SaleItems si
            JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber
            JOIN Products p ON p.ProductId = si.ProductId
            JOIN Customers c ON c.CustomerId = s.CustomerId
            LEFT JOIN ProductUnits u ON u.UnitId = si.UnitId
            WHERE s.Status = 'Completed' AND (si.Imei = @i COLLATE NOCASE OR u.Imei2 = @i COLLATE NOCASE)
            ORDER BY s.SaleDate DESC LIMIT 1", ("@i", imei));
        if (r == null) return null;
        return new WarrantyInfo
        {
            Imei = Conv.Str(r["Imei"]), Product = Conv.Str(r["ProductName"]), Invoice = Conv.Str(r["InvoiceNumber"]),
            CustomerId = Conv.Str(r["CustomerId"]), Customer = Conv.Str(r["CustomerName"]), Phone = Conv.Str(r["PhoneNumber"]),
            SaleDate = Conv.Date(r["SaleDate"]) ?? DateTime.Today, Months = Conv.Int(r["WarrantyMonths"])
        };
    }

    private readonly TextBox _imei = Ui.Txt(false, 20);
    private readonly Label _title = Ui.Lbl("Scan or type an IMEI and press Enter", Theme.H2);
    private readonly Label _status = new Label { AutoSize = true, Font = Theme.F(13f, FontStyle.Bold), Padding = new Padding(12, 6, 12, 6), Margin = new Padding(0, 6, 0, 6), Visible = false };
    private readonly Label _details = new Label { AutoSize = true, Font = Theme.Body, ForeColor = Theme.Text, UseMnemonic = false, MaximumSize = new Size(1100, 0) };
    private readonly DataGridView _history = Ui.Grid();
    private readonly DataGridView _matches = Ui.Grid();
    private readonly Button _reprint;
    private string _invoice;

    public WarrantyCheckForm()
    {
        Ui.StyleForm(this, "IMEI / Warranty Check", 1150, 720);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        root.Controls.Add(Ui.Header("IMEI / Warranty Check", "Full history of a phone: where it came from, who bought it, warranty status and repairs."), 0, 0);

        _imei.Font = Theme.F(14f);
        _imei.Width = 320;
        _imei.CharacterCasing = CharacterCasing.Upper;
        _imei.Anchor = AnchorStyles.Left;
        _reprint = Ui.Outline("Reprint Invoice", Theme.Accent, (s, e) => { if (_invoice != null) Ui.Try(() => InvoicePrinter.Print(_invoice, true)); }, 140);
        _reprint.Enabled = false;
        root.Controls.Add(Ui.Card(Ui.Flow(Ui.Lbl("IMEI / Serial:", Theme.H3), _imei,
            Ui.Btn("Check", Theme.Accent, (s, e) => Check(), 100), _reprint)), 0, 1);

        var info = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Surface };
        info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        info.Controls.Add(_title);
        info.Controls.Add(_status);
        info.Controls.Add(_details);
        root.Controls.Add(Ui.Card(info), 0, 2);

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Body };
        var p1 = new TabPage("Phone History") { BackColor = Theme.Surface };
        p1.Controls.Add(_history);
        var p2 = new TabPage("Matching IMEIs") { BackColor = Theme.Surface };
        p2.Controls.Add(_matches);
        tabs.TabPages.Add(p1);
        tabs.TabPages.Add(p2);
        root.Controls.Add(tabs, 0, 3);

        _imei.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Check(); } };
        _matches.CellDoubleClick += (s, e) =>
        {
            if (e.RowIndex < 0) return;
            _imei.Text = Conv.Str(_matches.Rows[e.RowIndex].Cells["IMEI"].Value);
            Check();
            tabs.SelectedIndex = 0;
        };
        Shown += (s, e) => _imei.Focus();
    }

    /// <summary>Shows the phone for the given IMEI (also used by other screens).</summary>
    public void Check(string imei)
    {
        _imei.Text = imei;
        Check();
    }

    private void Check()
    {
        var imei = _imei.Text.Trim();
        if (imei.Length < 3) { Ui.Warn("Type at least 3 digits of the IMEI."); return; }
        Ui.Try(() =>
        {
            // partial matches (stock + sold + repairs)
            var like = "%" + Repo.EscapeLike(imei) + "%";
            _matches.DataSource = Db.Query(@"
                SELECT u.Imei AS IMEI, IFNULL(u.Imei2, '') AS [IMEI 2], p.ProductName AS Product, u.Status, IFNULL(u.InvoiceNumber, '') AS Reference
                FROM ProductUnits u JOIN Products p ON p.ProductId = u.ProductId
                WHERE u.Imei LIKE @l ESCAPE '\' OR u.Imei2 LIKE @l ESCAPE '\'
                UNION
                SELECT r.Imei, '', r.Device, 'Repair job', r.RepairId FROM Repairs r
                WHERE r.Imei LIKE @l ESCAPE '\' AND NOT EXISTS (SELECT 1 FROM ProductUnits u WHERE u.Imei = r.Imei)
                ORDER BY 1 LIMIT 300", ("@l", like));

            var unit = Db.Row(@"SELECT u.*, p.ProductName, p.WarrantyMonths, IFNULL(g.GRNDate, u.AddedAt) AS ReceivedDate, IFNULL(sp.SupplierName, '') AS Supplier
                                FROM ProductUnits u JOIN Products p ON p.ProductId = u.ProductId
                                LEFT JOIN GRN g ON g.GRNNumber = u.GRNNumber LEFT JOIN Suppliers sp ON sp.SupplierId = g.SupplierId
                                WHERE u.Imei = @i COLLATE NOCASE OR u.Imei2 = @i COLLATE NOCASE LIMIT 1", ("@i", imei));
            var sale = Lookup(imei);
            var repairs = Db.Int("SELECT COUNT(*) FROM Repairs WHERE Imei = @i COLLATE NOCASE", ("@i", imei));
            _invoice = sale?.Invoice;
            _reprint.Enabled = _invoice != null;

            if (unit == null && sale == null && repairs == 0)
            {
                var n = ((DataTable)_matches.DataSource).Rows.Count;
                _title.Text = "IMEI " + imei + " was not found";
                _status.Visible = false;
                _details.Text = n > 0 ? $"{n} IMEI(s) contain '{imei}' - see the 'Matching IMEIs' tab (double-click one)." : "This phone was not bought, sold or repaired here.";
                _history.DataSource = null;
                return;
            }
            var fullImei = unit != null ? Conv.Str(unit["Imei"]) : sale?.Imei ?? imei;
            _title.Text = (unit != null ? Conv.Str(unit["ProductName"]) : sale?.Product ?? "Repair phone") + "   •   IMEI " + fullImei +
                          (unit != null && Conv.Str(unit["Imei2"]).Length > 0 ? " / " + Conv.Str(unit["Imei2"]) : "");

            var lines = new List<string>();
            if (unit != null)
            {
                lines.Add($"Stock status: {unit["Status"]}");
                lines.Add($"Received: {Conv.Date(unit["ReceivedDate"]):dd/MM/yyyy}   " +
                          (Conv.Str(unit["GRNNumber"]).Length > 0 ? $"GRN {unit["GRNNumber"]} from {unit["Supplier"]}" : "(opening stock)") +
                          (Session.IsAdmin ? $"   •   Cost Rs. {Ui.Money(Conv.Dec(unit["CostPrice"]))}" : ""));
            }
            if (sale != null)
            {
                lines.Add($"Sold: {sale.SaleDate:dd/MM/yyyy hh:mm tt}   •   Invoice {sale.Invoice}   •   Customer {sale.Customer}" +
                          (sale.CustomerId != Constants.WalkInCustomerId ? $" ({sale.Phone})" : ""));
                lines.Add(sale.Months > 0 ? $"Warranty: {sale.Months} month(s), until {sale.Until:dd/MM/yyyy}" : "Warranty: none");
            }
            if (repairs > 0) lines.Add($"Repair jobs: {repairs}");
            _details.Text = string.Join("\n", lines);

            _status.Visible = true;
            if (sale == null)
            {
                var st = unit != null ? Conv.Str(unit["Status"]) : "Not sold here";
                _status.Text = st == "In Stock" ? "IN STOCK - not sold yet" : st == "Returned" ? "RETURNED TO SUPPLIER" : "NOT SOLD BY THIS SHOP";
                _status.BackColor = Color.FromArgb(241, 245, 249);
                _status.ForeColor = Theme.Neutral;
            }
            else if (sale.UnderWarranty)
            {
                _status.Text = $"✔  UNDER WARRANTY  -  {sale.DaysLeft} day(s) left";
                _status.BackColor = Color.FromArgb(220, 252, 231);
                _status.ForeColor = Theme.Success;
            }
            else
            {
                _status.Text = sale.Months > 0 ? $"✖  WARRANTY EXPIRED  on {sale.Until:dd/MM/yyyy}" : "NO WARRANTY";
                _status.BackColor = Color.FromArgb(254, 226, 226);
                _status.ForeColor = Theme.Danger;
            }

            _history.DataSource = Db.Query(@"
                SELECT * FROM (
                    SELECT IFNULL(g.GRNDate, u.AddedAt) AS [Date], 'Received into stock' AS [Event],
                           IFNULL(u.GRNNumber, 'Opening stock') AS Reference, IFNULL(sp.SupplierName, '') AS [Party], '' AS Details
                    FROM ProductUnits u LEFT JOIN GRN g ON g.GRNNumber = u.GRNNumber LEFT JOIN Suppliers sp ON sp.SupplierId = g.SupplierId
                    WHERE u.Imei = @i COLLATE NOCASE OR u.Imei2 = @i COLLATE NOCASE
                    UNION ALL
                    SELECT s.SaleDate, 'Sold' || CASE WHEN s.Status <> 'Completed' THEN ' (' || s.Status || ')' ELSE '' END,
                           s.InvoiceNumber, c.CustomerName, 'Rs. ' || printf('%.2f', si.LineTotal) || ' • ' || s.PaymentMethod
                    FROM SaleItems si JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber JOIN Customers c ON c.CustomerId = s.CustomerId
                    LEFT JOIN ProductUnits u ON u.UnitId = si.UnitId
                    WHERE si.Imei = @i COLLATE NOCASE OR u.Imei2 = @i COLLATE NOCASE
                    UNION ALL
                    SELECT u.SoldAt, 'Returned to supplier', u.InvoiceNumber, '', ''
                    FROM ProductUnits u WHERE u.Status = 'Returned' AND (u.Imei = @i COLLATE NOCASE OR u.Imei2 = @i COLLATE NOCASE)
                    UNION ALL
                    SELECT r.CreatedAt, 'Repair job - ' || r.Status, r.RepairId, c.CustomerName, r.Problem
                    FROM Repairs r JOIN Customers c ON c.CustomerId = r.CustomerId WHERE r.Imei = @i COLLATE NOCASE
                ) x ORDER BY [Date]", ("@i", fullImei));
        });
    }
}
