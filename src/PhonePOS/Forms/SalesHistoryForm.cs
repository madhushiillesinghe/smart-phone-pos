namespace PhonePOS.Forms;

/// <summary>
/// Admin: every completed invoice and every sold item.
/// Tab 1 = invoices (click one to see its items and payments, reprint it).
/// Tab 2 = all sold items (one row per item line).
/// </summary>
public class SalesHistoryForm : Form
{
    private readonly ComboBox _range = Ui.Combo();
    private readonly DateTimePicker _from = Ui.Date();
    private readonly DateTimePicker _to = Ui.Date();
    private readonly TextBox _search = Ui.Txt();
    private readonly ComboBox _cashier = Ui.Combo();
    private readonly ComboBox _payment = Ui.Combo();
    private readonly Label _summary = new Label { AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Primary, Margin = new Padding(2, 2, 2, 8), UseMnemonic = false };
    private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Body, Padding = new Point(16, 6) };

    private readonly DataGridView _invoices = Ui.Grid();
    private readonly DataGridView _items = Ui.Grid();
    private readonly DataGridView _payments = Ui.Grid();
    private readonly Label _invoiceTitle = Ui.Lbl("Select an invoice to see its items", Theme.H3);
    private readonly Label _invoiceInfo = new Label { AutoSize = true, Font = Theme.Body, ForeColor = Theme.Muted, Margin = new Padding(3, 2, 3, 6), UseMnemonic = false, MaximumSize = new Size(1100, 0) };
    private readonly DataGridView _allItems = Ui.Grid();

    private DataView _invoiceView, _itemsView;
    private bool _loading;
    private readonly Timer _searchTimer = new Timer { Interval = 400 };

    private static readonly string[] Ranges = { "Today", "Yesterday", "This Week", "This Month", "Last Month", "Last 30 Days", "This Year", "Custom" };

    public SalesHistoryForm()
    {
        Ui.StyleForm(this, "Sales History", 1250, 800);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        root.Controls.Add(Ui.Header("Sales History", "Every invoice and every item sold - click an invoice to see its items, payments and to reprint it."), 0, 0);

        _range.Items.AddRange(Ranges);
        _range.Width = 125; _search.Width = 240; _cashier.Width = 170; _payment.Width = 130;
        foreach (var c in new Control[] { _range, _from, _to, _search, _cashier, _payment }) c.Anchor = AnchorStyles.Left;
        _payment.Items.AddRange(new object[] { "All Payments", "Cash", "Card", "Bank Transfer", "Credit", "Split" });
        _payment.SelectedIndex = 0;

        var row1 = Ui.Flow(Ui.Lbl("Date", Theme.BodyBold), _range, Ui.Lbl("From"), _from, Ui.Lbl("To"), _to,
            Ui.Lbl("Cashier", Theme.BodyBold), _cashier, Ui.Lbl("Payment", Theme.BodyBold), _payment);
        var row2 = Ui.Flow(Ui.Lbl("Search", Theme.BodyBold), _search,
            Ui.Lbl("invoice no, customer, phone, IMEI, product name / SKU", Theme.Small, Theme.Muted),
            Ui.Btn("Refresh", Theme.Primary, (s, e) => LoadData(), 90, 32),
            Ui.Btn("PDF", Theme.Danger, (s, e) => Export("pdf"), 70, 32),
            Ui.Btn("Excel", Theme.Success, (s, e) => Export("excel"), 75, 32),
            Ui.Btn("Print", Theme.Neutral, (s, e) => Export("print"), 70, 32));
        var filters = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Surface };
        filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row1.BackColor = row2.BackColor = Theme.Surface;
        filters.Controls.Add(row1);
        filters.Controls.Add(row2);
        root.Controls.Add(Ui.Card(filters), 0, 1);
        root.Controls.Add(_summary, 0, 2);

        // ---- tab 1: invoices + detail
        var invPage = new TabPage("Invoices") { BackColor = Theme.Background, Padding = new Padding(0, 10, 0, 0) };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Background, SplitterWidth = 8 };
        split.Panel1.Controls.Add(Ui.Card(_invoices, false, 0));
        var detail = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Theme.Surface };
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var titleBar = Ui.Flow(_invoiceTitle,
            Ui.Btn("Reprint Invoice", Theme.Primary, (s, e) => Reprint(true), 140, 32),
            Ui.Outline("Print to Printer", Theme.Neutral, (s, e) => Reprint(false), 140, 32));
        titleBar.BackColor = Theme.Surface;
        detail.Controls.Add(titleBar, 0, 0);
        detail.SetColumnSpan(titleBar, 2);
        detail.Controls.Add(_invoiceInfo, 0, 1);
        detail.SetColumnSpan(_invoiceInfo, 2);
        _items.Margin = new Padding(0, 0, 8, 0);
        detail.Controls.Add(_items, 0, 2);
        detail.Controls.Add(_payments, 1, 2);
        split.Panel2.Controls.Add(Ui.Card(detail, false, 12));
        invPage.Controls.Add(split);
        _tabs.TabPages.Add(invPage);

        // ---- tab 2: all sold items
        var itemsPage = new TabPage("All Sold Items") { BackColor = Theme.Background, Padding = new Padding(0, 10, 0, 0) };
        itemsPage.Controls.Add(Ui.Card(_allItems, false, 0));
        _tabs.TabPages.Add(itemsPage);
        root.Controls.Add(_tabs, 0, 3);

        // events
        _range.SelectedIndexChanged += (s, e) => RangeChanged();
        _from.ValueChanged += (s, e) => { if (!_loading) { _range.SelectedItem = "Custom"; LoadData(); } };
        _to.ValueChanged += (s, e) => { if (!_loading) { _range.SelectedItem = "Custom"; LoadData(); } };
        _cashier.SelectedIndexChanged += (s, e) => { if (!_loading) LoadData(); };
        _payment.SelectedIndexChanged += (s, e) => { if (!_loading) LoadData(); };
        _search.TextChanged += (s, e) => { _searchTimer.Stop(); _searchTimer.Start(); };
        _searchTimer.Tick += (s, e) => { _searchTimer.Stop(); LoadData(); };
        _invoices.SelectionChanged += (s, e) => ShowInvoice();
        _invoices.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Reprint(true); };
        _tabs.SelectedIndexChanged += (s, e) => UpdateSummary();

        Load += (s, e) =>
        {
            split.SplitterDistance = Math.Max(120, (int)(split.Height * 0.52));
            _loading = true;
            try
            {
                var users = Db.Query("SELECT UserId, FullName FROM Users ORDER BY FullName");
                var all = users.NewRow(); all["UserId"] = ""; all["FullName"] = "All Cashiers"; users.Rows.InsertAt(all, 0);
                Ui.Bind(_cashier, users, "UserId", "FullName", "");
                _range.SelectedItem = "Today";
                SetRange("Today");
            }
            catch (Exception ex) { Ui.Error(Ui.FriendlyError(ex)); }
            finally { _loading = false; }
            LoadData();
        };
    }

    private void RangeChanged()
    {
        if (_loading) return;
        if ((_range.SelectedItem as string) == "Custom") return;
        _loading = true;
        try { SetRange(_range.SelectedItem as string); }
        finally { _loading = false; }
        LoadData();
    }

    private void SetRange(string name)
    {
        var t = DateTime.Today;
        DateTime from = t, to = t;
        switch (name)
        {
            case "Yesterday": from = to = t.AddDays(-1); break;
            case "This Week": from = t.AddDays(-(((int)t.DayOfWeek + 6) % 7)); break;
            case "This Month": from = new DateTime(t.Year, t.Month, 1); break;
            case "Last Month": from = new DateTime(t.Year, t.Month, 1).AddMonths(-1); to = new DateTime(t.Year, t.Month, 1).AddDays(-1); break;
            case "Last 30 Days": from = t.AddDays(-29); break;
            case "This Year": from = new DateTime(t.Year, 1, 1); break;
        }
        _from.Value = from;
        _to.Value = to;
    }

    private (string, object)[] Filters()
    {
        var q = _search.Text.Trim();
        var pay = _payment.SelectedIndex <= 0 ? "" : _payment.SelectedItem.ToString();
        return new (string, object)[]
        {
            ("@from", _from.Value.Date), ("@to", _to.Value.Date.AddDays(1)),
            ("@user", _cashier.SelectedValue as string ?? ""), ("@pay", pay),
            ("@q", q), ("@l", "%" + Repo.EscapeLike(q) + "%")
        };
    }

    private const string FilterSql = @"
        s.Status = 'Completed' AND s.SaleDate >= @from AND s.SaleDate < @to
        AND (@user = '' OR s.UserId = @user)
        AND (@pay = '' OR s.PaymentMethod = @pay)";

    private void LoadData()
    {
        if (_loading) return;
        if (_from.Value.Date > _to.Value.Date) { Ui.Warn("'From' date must be before 'To' date."); return; }
        Ui.Try(() =>
        {
            var p = Filters();
            var inv = Db.Query(@"
                SELECT s.InvoiceNumber AS [Invoice], s.SaleDate AS [Date], c.CustomerName AS Customer, CASE WHEN c.CustomerId = 'C0000' THEN '' ELSE c.PhoneNumber END AS Phone,
                       IFNULL(q.Imeis, '') AS IMEI, u.FullName AS Cashier, IFNULL(q.Items, 0) AS Items, IFNULL(q.Qty, 0) AS Qty,
                       s.SubTotal AS [Sub Total], s.ItemDiscount + s.BillDiscount AS Discount, s.NetTotal AS [Net Total],
                       s.PaymentMethod AS Payment, s.CreditAmount AS Credit
                FROM Sales s
                JOIN Customers c ON c.CustomerId = s.CustomerId
                JOIN Users u ON u.UserId = s.UserId
                LEFT JOIN (SELECT InvoiceNumber, COUNT(*) AS Items, SUM(Quantity) AS Qty, GROUP_CONCAT(Imei, ', ') AS Imeis
                           FROM SaleItems GROUP BY InvoiceNumber) q
                       ON q.InvoiceNumber = s.InvoiceNumber
                WHERE " + FilterSql + @"
                  AND (@q = '' OR s.InvoiceNumber LIKE @l ESCAPE '\' OR c.CustomerName LIKE @l ESCAPE '\' OR c.PhoneNumber LIKE @l ESCAPE '\'
                       OR s.Note LIKE @l ESCAPE '\'
                       OR EXISTS (SELECT 1 FROM SaleItems si JOIN Products p ON p.ProductId = si.ProductId
                                  WHERE si.InvoiceNumber = s.InvoiceNumber
                                    AND (p.ProductName LIKE @l ESCAPE '\' OR p.SKU LIKE @l ESCAPE '\' OR p.Model LIKE @l ESCAPE '\'
                                         OR si.Imei LIKE @l ESCAPE '\')))
                ORDER BY s.SaleDate DESC
                LIMIT 5000", p);
            _invoiceView = new DataView(inv);
            _invoices.DataSource = _invoiceView;

            var lines = Db.Query(@"
                SELECT s.SaleDate AS [Date], s.InvoiceNumber AS [Invoice], c.CustomerName AS Customer, u.FullName AS Cashier,
                       p.SKU, p.ProductName AS Product, IFNULL(si.Imei, '') AS IMEI, cat.CategoryName AS Category,
                       CASE WHEN si.WarrantyMonths > 0 THEN date(s.SaleDate, '+' || si.WarrantyMonths || ' months') END AS [Warranty Until],
                       si.Quantity AS Qty, si.UnitPrice AS [Unit Price], si.DiscountAmount AS Discount, si.LineTotal AS [Line Total],
                       ROUND(si.LineTotal - si.CostPrice * si.Quantity, 2) AS [Line Profit]
                FROM SaleItems si
                JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber
                JOIN Products p ON p.ProductId = si.ProductId
                JOIN Categories cat ON cat.CategoryId = p.CategoryId
                JOIN Customers c ON c.CustomerId = s.CustomerId
                JOIN Users u ON u.UserId = s.UserId
                WHERE " + FilterSql + @"
                  AND (@q = '' OR p.ProductName LIKE @l ESCAPE '\' OR p.SKU LIKE @l ESCAPE '\' OR p.Model LIKE @l ESCAPE '\'
                       OR si.Imei LIKE @l ESCAPE '\' OR s.InvoiceNumber LIKE @l ESCAPE '\' OR c.CustomerName LIKE @l ESCAPE '\'
                       OR c.PhoneNumber LIKE @l ESCAPE '\')
                ORDER BY s.SaleDate DESC, si.Id
                LIMIT 20000", p);
            _itemsView = new DataView(lines);
            _allItems.DataSource = _itemsView;
            if (_invoices.Rows.Count == 0) ClearDetail();
            UpdateSummary();
        });
    }

    private void UpdateSummary()
    {
        if (_invoiceView == null || _itemsView == null) return;
        var inv = _invoiceView.Table;
        var lines = _itemsView.Table;
        decimal net = inv.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Net Total"]));
        decimal disc = inv.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Discount"]));
        decimal credit = inv.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Credit"]));
        int qty = lines.Rows.Cast<DataRow>().Sum(r => Conv.Int(r["Qty"]));
        decimal profit = lines.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r["Line Profit"]));
        _summary.Text = $"Invoices: {inv.Rows.Count}   •   Net Sales: Rs. {Ui.Money(net)}   •   Discounts: Rs. {Ui.Money(disc)}   •   " +
                        $"Credit: Rs. {Ui.Money(credit)}   •   Items sold: {qty:N0}   •   Line profit: Rs. {Ui.Money(profit)}";
    }

    private string SelectedInvoice => _invoices.CurrentRow == null ? null : Conv.Str(_invoices.CurrentRow.Cells["Invoice"].Value);

    private void ClearDetail()
    {
        _invoiceTitle.Text = "Select an invoice to see its items";
        _invoiceInfo.Text = "";
        _items.DataSource = null;
        _payments.DataSource = null;
    }

    private void ShowInvoice()
    {
        var inv = SelectedInvoice;
        if (string.IsNullOrEmpty(inv)) { ClearDetail(); return; }
        Ui.Try(() =>
        {
            var s = Db.Row(@"SELECT s.*, c.CustomerName, c.PhoneNumber, u.FullName AS Cashier
                             FROM Sales s JOIN Customers c ON c.CustomerId = s.CustomerId JOIN Users u ON u.UserId = s.UserId
                             WHERE s.InvoiceNumber = @i", ("@i", inv));
            if (s == null) return;
            _invoiceTitle.Text = $"Invoice {inv}  -  Rs. {Ui.Money(Conv.Dec(s["NetTotal"]))}";
            var info = $"{Conv.Date(s["SaleDate"]):dd/MM/yyyy hh:mm tt}   •   Cashier: {s["Cashier"]}   •   Customer: {s["CustomerName"]}";
            if (Conv.Str(s["CustomerId"]) != Constants.WalkInCustomerId) info += $" ({s["PhoneNumber"]})";
            if (Conv.Str(s["Note"]).Length > 0) info += $"   •   Note: {s["Note"]}";
            info += $"\n{s["PriceType"]} price   •   Sub total Rs. {Ui.Money(Conv.Dec(s["SubTotal"]))}   •   Item disc. Rs. {Ui.Money(Conv.Dec(s["ItemDiscount"]))}" +
                    $"   •   Bill disc. Rs. {Ui.Money(Conv.Dec(s["BillDiscount"]))}   •   Tendered Rs. {Ui.Money(Conv.Dec(s["TenderedAmount"]))}" +
                    $"   •   Change Rs. {Ui.Money(Conv.Dec(s["ChangeAmount"]))}";
            if (Conv.Dec(s["CreditAmount"]) > 0) info += $"   •   Credit Rs. {Ui.Money(Conv.Dec(s["CreditAmount"]))} (approved by {Conv.Str(s["CreditApprovedBy"])})";
            _invoiceInfo.Text = info;

            _items.DataSource = Db.Query(@"
                SELECT p.SKU, p.ProductName AS Product, IFNULL(si.Imei, '') AS IMEI,
                       CASE WHEN si.WarrantyMonths > 0 THEN si.WarrantyMonths || ' months' ELSE '' END AS Warranty,
                       si.Quantity AS Qty, si.UnitPrice AS [Unit Price],
                       si.DiscountAmount AS Discount, si.LineTotal AS [Line Total], si.CostPrice AS [Cost],
                       ROUND(si.LineTotal - si.CostPrice * si.Quantity, 2) AS [Profit]
                FROM SaleItems si JOIN Products p ON p.ProductId = si.ProductId
                WHERE si.InvoiceNumber = @i ORDER BY si.Id", ("@i", inv));
            _payments.DataSource = Db.Query("SELECT Method, Amount, Reference FROM SalePayments WHERE InvoiceNumber = @i ORDER BY Id", ("@i", inv));
        });
    }

    private void Reprint(bool preview)
    {
        var inv = SelectedInvoice;
        if (string.IsNullOrEmpty(inv)) { Ui.Warn("Select an invoice first."); return; }
        Ui.Try(() => InvoicePrinter.Print(inv, preview));
    }

    private void Export(string kind)
    {
        bool invoicesTab = _tabs.SelectedIndex == 0;
        var view = invoicesTab ? _invoiceView : _itemsView;
        if (view == null) { Ui.Warn("Nothing to export yet."); return; }
        var table = view.ToTable();
        var title = invoicesTab ? "Sales History - Invoices" : "Sales History - Sold Items";
        var subtitle = $"Period: {_from.Value:dd/MM/yyyy} to {_to.Value:dd/MM/yyyy}";
        if (_cashier.SelectedIndex > 0) subtitle += $"   |   Cashier: {_cashier.Text}";
        if (_payment.SelectedIndex > 0) subtitle += $"   |   Payment: {_payment.Text}";
        if (_search.Text.Trim().Length > 0) subtitle += $"   |   Search: {_search.Text.Trim()}";
        subtitle += "\n" + _summary.Text.Replace("•", "|");
        switch (kind)
        {
            case "pdf": ExportHelper.Pdf(this, table, title, subtitle); break;
            case "excel": ExportHelper.Excel(this, table, title, subtitle); break;
            default: ExportHelper.Print(table, title, subtitle); break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _searchTimer.Dispose();
        base.Dispose(disposing);
    }
}
