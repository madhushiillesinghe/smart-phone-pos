namespace PhonePOS.Forms;

/// <summary>03 - Dashboard: summary cards, charts and quick actions.</summary>
public class DashboardForm : Form
{
    private readonly MainForm _main;
    private readonly StatCard _todaySales = new StatCard("Today Sales (Rs.)", Theme.Primary, "money");
    private readonly StatCard _todayProfit = new StatCard("Today Profit (Rs.)", Theme.Success, "trend");
    private readonly StatCard _totalProducts = new StatCard("Total Products", Theme.Purple, "box");
    private readonly StatCard _lowStock = new StatCard("Low Stock", Theme.Warning, "alert");
    private readonly StatCard _outOfStock = new StatCard("Out of Stock", Theme.Danger, "ban");
    private readonly StatCard _todayPurchases = new StatCard("Today Purchases (Rs.)", Theme.Teal, "inbox");
    private readonly StatCard _customers = new StatCard("Total Customers", Theme.Neutral, "users");
    private readonly StatCard _payables = new StatCard("Supplier Payables (Rs.)", Theme.Accent, "truck");
    private readonly StatCard _repairs = new StatCard("Open Repair Jobs", Theme.Purple, "wrench");
    private readonly StatCard _installments = new StatCard("Installments Overdue (Rs.)", Theme.Danger, "calendar");

    private readonly SimpleChart _daily = new SimpleChart();
    private readonly SimpleChart _monthly = new SimpleChart();
    private readonly SimpleChart _topParts = new SimpleChart();
    private readonly SimpleChart _category = new SimpleChart();
    private readonly SimpleChart _purchaseVsSales = new SimpleChart();
    private readonly SimpleChart _profit = new SimpleChart();
    private readonly Label _updated = Ui.Lbl("", Theme.Small, Theme.Muted);

    public DashboardForm(MainForm main)
    {
        _main = main;
        Ui.StyleForm(this, "Dashboard", 1200, 800);
        AutoScroll = true;

        var root = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, Padding = new Padding(18, 14, 18, 14), BackColor = Theme.Background, AutoSize = true };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // header + quick actions
        var head = Ui.Columns(50, 50);
        head.AutoSize = true;
        head.Controls.Add(Ui.Header("Good " + (DateTime.Now.Hour < 12 ? "morning" : DateTime.Now.Hour < 17 ? "afternoon" : "evening") + ", " + Session.User.FullName.Split(' ')[0],
            "Here is your shop today - " + DateTime.Today.ToString("dddd, dd MMMM yyyy")), 0, 0);
        var actions = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.Add(Ui.Outline("Refresh", Theme.Neutral, (s, e) => LoadData(), 90));
        actions.Controls.Add(Ui.Outline("View Reports", Theme.Purple, (s, e) => _main.ShowModule("rep_sales"), 120));
        actions.Controls.Add(Ui.Outline("Sales History", Theme.Primary, (s, e) => _main.ShowModule("history"), 120));
        actions.Controls.Add(Ui.Outline("Stock Search", Theme.Teal, (s, e) => _main.ShowModule("stock"), 120));
        actions.Controls.Add(Ui.Btn("New Sale (F1)", Theme.Accent, (s, e) => _main.ShowModule("pos"), 130));
        head.Controls.Add(actions, 1, 0);
        root.Controls.Add(head);

        // summary cards 4 x 2
        var cards = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 5, RowCount = 2, Height = 212, Margin = new Padding(0, 4, 0, 8) };
        for (int i = 0; i < 5; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var all = new[] { _todaySales, _todayProfit, _totalProducts, _lowStock, _outOfStock, _todayPurchases, _customers, _payables, _repairs, _installments };
        for (int i = 0; i < all.Length; i++) cards.Controls.Add(all[i], i % 5, i / 5);
        root.Controls.Add(cards);

        _lowStock.WhenClicked((s, e) => _main.ShowForm(new StockSearchForm("Low"), "stock"));
        _outOfStock.WhenClicked((s, e) => _main.ShowForm(new StockSearchForm("Out"), "stock"));
        _totalProducts.WhenClicked((s, e) => _main.ShowModule("products"));
        _customers.WhenClicked((s, e) => _main.ShowModule("customers"));
        _payables.WhenClicked((s, e) => _main.ShowModule("suppliers"));
        _todaySales.WhenClicked((s, e) => _main.ShowModule("rep_sales"));
        _todayProfit.WhenClicked((s, e) => _main.ShowModule("rep_profit"));
        _todayPurchases.WhenClicked((s, e) => _main.ShowModule("rep_purchase"));
        _repairs.WhenClicked((s, e) => _main.ShowModule("repairs"));
        _installments.WhenClicked((s, e) => _main.ShowModule("installments"));

        // charts 2 columns x 3 rows
        var charts = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 3, Height = 3 * 300 };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (int i = 0; i < 3; i++) charts.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        var chartList = new[] { _daily, _monthly, _topParts, _category, _purchaseVsSales, _profit };
        for (int i = 0; i < chartList.Length; i++)
        {
            chartList[i].Dock = DockStyle.Fill;
            charts.Controls.Add(chartList[i], i % 2, i / 2);
        }
        root.Controls.Add(charts);
        root.Controls.Add(_updated);

        Load += (s, e) => LoadData();
    }

    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    private void LoadData()
    {
        Ui.Try(() =>
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);

            // ---- summary cards
            var s = Db.Row(@"SELECT IFNULL(SUM(NetTotal), 0) AS Sales, IFNULL(SUM(GrossProfit), 0) AS Profit, COUNT(*) AS Bills
                             FROM vw_SalesWithCost WHERE SaleDate >= @a AND SaleDate < @b", ("@a", today), ("@b", tomorrow));
            _todaySales.SetValue(Ui.Money(Conv.Dec(s["Sales"])), $"{Conv.Int(s["Bills"])} bills today");
            _todayProfit.SetValue(Ui.Money(Conv.Dec(s["Profit"])));
            var p = Db.Row(@"SELECT COUNT(*) AS Total,
                                    SUM(CASE WHEN CurrentStock > 0 AND CurrentStock <= MinimumStock THEN 1 ELSE 0 END) AS Low,
                                    SUM(CASE WHEN CurrentStock <= 0 THEN 1 ELSE 0 END) AS OutOf
                             FROM Products WHERE IsActive = 1");
            _totalProducts.SetValue(Conv.Int(p["Total"]).ToString("N0"));
            _lowStock.SetValue(Conv.Int(p["Low"]).ToString("N0"));
            _outOfStock.SetValue(Conv.Int(p["OutOf"]).ToString("N0"));
            _todayPurchases.SetValue(Ui.Money(Db.Dec("SELECT IFNULL(SUM(TotalAmount), 0) FROM GRN WHERE GRNDate >= @a AND GRNDate < @b", ("@a", today), ("@b", tomorrow))));
            _customers.SetValue(Db.Int("SELECT COUNT(*) FROM Customers WHERE IsActive = 1 AND CustomerId <> 'C0000'").ToString("N0"));
            _payables.SetValue(Ui.Money(Db.Dec("SELECT IFNULL(SUM(CASE WHEN Payable > 0 THEN Payable ELSE 0 END), 0) FROM vw_SupplierBalance")));
            var rep = Db.Row("SELECT SUM(Status IN ('Pending', 'In Progress')) AS W, SUM(Status = 'Completed') AS R FROM Repairs");
            _repairs.SetValue((Conv.Int(rep["W"]) + Conv.Int(rep["R"])).ToString("N0"), $"{Conv.Int(rep["R"])} ready to deliver");
            var od = Db.Row(@"SELECT COUNT(DISTINCT s.ContractId) AS N, IFNULL(SUM(s.Amount - s.PaidAmount), 0) AS A FROM InstallmentSchedule s
                              JOIN InstallmentContracts k ON k.ContractId = s.ContractId
                              WHERE k.Status = 'Active' AND s.PaidAmount < s.Amount - 0.001 AND s.DueDate < date('now', 'localtime')");
            _installments.SetValue(Ui.Money(Conv.Dec(od["A"])), $"{Conv.Int(od["N"])} customer(s) late");

            // ---- daily sales (last 30 days)
            var from30 = today.AddDays(-29);
            var daily = Db.Query(@"SELECT date(SaleDate) AS D, SUM(NetTotal) AS T FROM vw_SalesWithCost
                                   WHERE SaleDate >= @a GROUP BY date(SaleDate)", ("@a", from30))
                .Rows.Cast<DataRow>().ToDictionary(r => DateTime.Parse(Conv.Str(r["D"]), CultureInfo.InvariantCulture).Date, r => (double)Conv.Dec(r["T"]));
            var days = Enumerable.Range(0, 30).Select(i => from30.AddDays(i)).ToList();
            _daily.SetData(ChartKind.Line, "Daily Sales - last 30 days", days.Select(d => d.ToString("dd MMM", En)),
                new ChartSeries("Sales", Theme.Primary, days.Select(d => daily.TryGetValue(d, out var v) ? v : 0)));

            // ---- monthly (last 12 months)
            var months = Enumerable.Range(0, 12).Select(i => new DateTime(today.Year, today.Month, 1).AddMonths(i - 11)).ToList();
            var monthlySales = ByMonth("SELECT CAST(strftime('%Y', SaleDate) AS INTEGER) Y, CAST(strftime('%m', SaleDate) AS INTEGER) M, SUM(NetTotal) T FROM vw_SalesWithCost WHERE SaleDate >= @a GROUP BY strftime('%Y-%m', SaleDate)", months[0]);
            _monthly.SetData(ChartKind.Bar, "Monthly Sales - last 12 months", months.Select(m => m.ToString("MMM yy", En)),
                new ChartSeries("Sales", Theme.Primary, months.Select(m => Get(monthlySales, m))));

            // ---- top selling products (last 30 days, by quantity)
            var top = Db.Query(@"SELECT p.ProductName AS N, SUM(l.Quantity) AS Q FROM vw_SaleLines l
                                 JOIN Products p ON p.ProductId = l.ProductId WHERE l.SaleDate >= @a
                                 GROUP BY p.ProductName ORDER BY Q DESC LIMIT 10", ("@a", from30));
            _topParts.SetData(ChartKind.HorizontalBar, "Top Selling Products - last 30 days (qty)",
                top.Rows.Cast<DataRow>().Select(r => Conv.Str(r["N"])),
                new ChartSeries("Qty", Theme.Primary, top.Rows.Cast<DataRow>().Select(r => (double)Conv.Int(r["Q"]))));

            // ---- category-wise sales (last 30 days)
            var cat = Db.Query(@"SELECT c.CategoryName AS N, SUM(l.NetRevenue) AS T FROM vw_SaleLines l
                                 JOIN Products p ON p.ProductId = l.ProductId JOIN Categories c ON c.CategoryId = p.CategoryId
                                 WHERE l.SaleDate >= @a GROUP BY c.CategoryName ORDER BY T DESC LIMIT 9", ("@a", from30));
            _category.SetData(ChartKind.Doughnut, "Category-wise Sales - last 30 days",
                cat.Rows.Cast<DataRow>().Select(r => Conv.Str(r["N"])),
                new ChartSeries("Sales", Theme.Primary, cat.Rows.Cast<DataRow>().Select(r => (double)Conv.Dec(r["T"]))));

            // ---- purchase vs sales (last 6 months)
            var m6 = months.Skip(6).ToList();
            var purchases = ByMonth("SELECT CAST(strftime('%Y', GRNDate) AS INTEGER) Y, CAST(strftime('%m', GRNDate) AS INTEGER) M, SUM(TotalAmount) T FROM GRN WHERE GRNDate >= @a GROUP BY strftime('%Y-%m', GRNDate)", m6[0]);
            _purchaseVsSales.SetData(ChartKind.Bar, "Purchases vs Sales - last 6 months", m6.Select(m => m.ToString("MMM yy", En)),
                new ChartSeries("Purchases", Theme.Warning, m6.Select(m => Get(purchases, m))),
                new ChartSeries("Sales", Theme.Primary, m6.Select(m => Get(monthlySales, m))));

            // ---- profit analysis (last 12 months)
            var gross = ByMonth("SELECT CAST(strftime('%Y', SaleDate) AS INTEGER) Y, CAST(strftime('%m', SaleDate) AS INTEGER) M, SUM(GrossProfit) T FROM vw_SalesWithCost WHERE SaleDate >= @a GROUP BY strftime('%Y-%m', SaleDate)", months[0]);
            var expenses = ByMonth("SELECT CAST(strftime('%Y', ExpenseDate) AS INTEGER) Y, CAST(strftime('%m', ExpenseDate) AS INTEGER) M, SUM(Amount) T FROM Expenses WHERE ExpenseDate >= @a GROUP BY strftime('%Y-%m', ExpenseDate)", months[0]);
            _profit.SetData(ChartKind.Line, "Profit Analysis - last 12 months", months.Select(m => m.ToString("MMM yy", En)),
                new ChartSeries("Gross Profit", Theme.Success, months.Select(m => Get(gross, m))),
                new ChartSeries("Net Profit", Theme.Purple, months.Select(m => Get(gross, m) - Get(expenses, m))));

            _updated.Text = "Last updated: " + DateTime.Now.ToString("hh:mm:ss tt") + "   •   Click a card to open the related screen";
        });
    }

    private static Dictionary<string, double> ByMonth(string sql, DateTime from) =>
        Db.Query(sql, ("@a", from)).Rows.Cast<DataRow>()
          .ToDictionary(r => $"{Conv.Int(r["Y"])}-{Conv.Int(r["M"])}", r => (double)Conv.Dec(r["T"]));

    private static double Get(Dictionary<string, double> d, DateTime m) =>
        d.TryGetValue($"{m.Year}-{m.Month}", out var v) ? v : 0;
}
