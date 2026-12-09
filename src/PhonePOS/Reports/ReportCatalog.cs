namespace PhonePOS.Reports;

public sealed class ReportArgs
{
    public DateTime From;          // inclusive (date)
    public DateTime To;            // inclusive (date)
    public string Option;          // extra option chosen by the user (sort by / threshold)
    public DateTime ToExclusive => To.Date.AddDays(1);
}

public sealed class ReportResult
{
    public DataTable Table;
    public string Summary;
}

public enum DatePreset { Today, ThisWeek, ThisMonth, ThisYear, Last30Days, Last90Days, Last12Months, Last5Years }

public sealed class ReportDef
{
    public string Module;
    public string Name;
    public DatePreset Preset = DatePreset.ThisMonth;
    public bool UsesDates = true;
    public string OptionLabel;
    public string[] Options;
    public Func<ReportArgs, ReportResult> Run;
    public override string ToString() => Name;
}

/// <summary>All reports in one place. Each report form shows the reports of one module.</summary>
public static class ReportCatalog
{
    public const string Sales = "Sales Reports";
    public const string Purchases = "Purchase Reports";
    public const string Profit = "Profit Reports";
    public const string BestSelling = "Best Selling Products";
    public const string SlowMoving = "Stock & Slow Moving";
    public const string RepairsInstallments = "Repairs & Installments";

    public static readonly string[] Modules = { Sales, Purchases, Profit, BestSelling, SlowMoving, RepairsInstallments };

    private static List<ReportDef> _all;
    public static List<ReportDef> All => _all ??= Build();
    public static List<ReportDef> For(string module) => All.Where(r => r.Module == module).ToList();

    // ---------- period expressions (fixed SQL fragments, never user input) ----------
    private static string Day(string col) => $"substr({col}, 1, 10)";
    private static string Week(string col) => $"date({col}, 'weekday 0', '-6 days')";   // Monday of the week
    private static string Month(string col) => $"substr({col}, 1, 7)";
    private static string Year(string col) => $"substr({col}, 1, 4)";

    private static (string, object)[] Range(ReportArgs a) => new (string, object)[] { ("@from", a.From.Date), ("@to", a.ToExclusive) };

    private static decimal Sum(DataTable t, string col) => t.Rows.Cast<DataRow>().Sum(r => Conv.Dec(r[col]));
    private static string M(decimal d) => "Rs. " + Ui.Money(d);

    private static void AddMargin(DataTable t, string profitCol, string revenueCol, string name = "Margin %")
    {
        t.Columns.Add(name, typeof(decimal));
        foreach (DataRow r in t.Rows)
        {
            var rev = Conv.Dec(r[revenueCol]);
            r[name] = rev == 0 ? 0 : Math.Round(Conv.Dec(r[profitCol]) * 100 / rev, 1);
        }
    }

    private static List<ReportDef> Build()
    {
        var list = new List<ReportDef>();

        // ======================= SALES =======================
        ReportResult SalesBy(ReportArgs a, string period, string label)
        {
            var dt = Db.Query($@"SELECT {period} AS [{label}], COUNT(*) AS [Invoices], SUM(SubTotal) AS [Gross Sales],
                                        SUM(ItemDiscount + BillDiscount) AS [Discounts], SUM(NetTotal) AS [Net Sales],
                                        SUM(CreditAmount) AS [Credit Sales], ROUND(AVG(NetTotal), 2) AS [Avg Bill]
                                 FROM vw_SalesWithCost WHERE SaleDate >= @from AND SaleDate < @to
                                 GROUP BY {period} ORDER BY [{label}]", Range(a));
            return new ReportResult
            {
                Table = dt,
                Summary = $"Invoices: {dt.Rows.Cast<DataRow>().Sum(r => Conv.Int(r["Invoices"]))}   •   Net Sales: {M(Sum(dt, "Net Sales"))}   •   " +
                          $"Discounts: {M(Sum(dt, "Discounts"))}   •   Credit Sales: {M(Sum(dt, "Credit Sales"))}"
            };
        }
        list.Add(new ReportDef { Module = Sales, Name = "Daily Sales", Preset = DatePreset.ThisMonth, Run = a => SalesBy(a, Day("SaleDate"), "Date") });
        list.Add(new ReportDef { Module = Sales, Name = "Weekly Sales", Preset = DatePreset.Last90Days, Run = a => SalesBy(a, Week("SaleDate"), "Week Starting") });
        list.Add(new ReportDef { Module = Sales, Name = "Monthly Sales", Preset = DatePreset.ThisYear, Run = a => SalesBy(a, Month("SaleDate"), "Month") });
        list.Add(new ReportDef { Module = Sales, Name = "Yearly Sales", Preset = DatePreset.Last5Years, Run = a => SalesBy(a, Year("SaleDate"), "Year") });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "Date Range Sales (Invoice List)", Preset = DatePreset.Today,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT s.InvoiceNumber AS [Invoice], s.SaleDate AS [Date], c.CustomerName AS Customer,
                                           IFNULL((SELECT GROUP_CONCAT(Imei, ', ') FROM SaleItems WHERE InvoiceNumber = s.InvoiceNumber AND Imei IS NOT NULL), '') AS IMEI,
                                           u.FullName AS Cashier, (SELECT SUM(Quantity) FROM SaleItems WHERE InvoiceNumber = s.InvoiceNumber) AS [Qty],
                                           s.SubTotal AS [Sub Total], s.ItemDiscount + s.BillDiscount AS [Discount], s.NetTotal AS [Net Total],
                                           s.PaymentMethod AS [Payment], s.CreditAmount AS [Credit]
                                    FROM Sales s JOIN Customers c ON c.CustomerId = s.CustomerId JOIN Users u ON u.UserId = s.UserId
                                    WHERE s.Status = 'Completed' AND s.SaleDate >= @from AND s.SaleDate < @to ORDER BY s.SaleDate", Range(a));
                return new ReportResult { Table = dt, Summary = $"Invoices: {dt.Rows.Count}   •   Net Total: {M(Sum(dt, "Net Total"))}   •   Discounts: {M(Sum(dt, "Discount"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "Payment Method-wise Sales", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT p.Method AS [Payment Method], COUNT(DISTINCT p.InvoiceNumber) AS [Invoices], SUM(p.Amount) AS [Amount]
                                    FROM SalePayments p JOIN Sales s ON s.InvoiceNumber = p.InvoiceNumber
                                    WHERE s.Status = 'Completed' AND s.SaleDate >= @from AND s.SaleDate < @to
                                    GROUP BY p.Method ORDER BY [Amount] DESC", Range(a));
                var total = Sum(dt, "Amount");
                dt.Columns.Add("Share %", typeof(decimal));
                foreach (DataRow r in dt.Rows) r["Share %"] = total == 0 ? 0 : Math.Round(Conv.Dec(r["Amount"]) * 100 / total, 1);
                return new ReportResult { Table = dt, Summary = $"Total collected (incl. credit): {M(total)}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "IMEI Sales Register (Phones Sold)", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT s.SaleDate AS [Date], s.InvoiceNumber AS [Invoice], si.Imei AS IMEI, IFNULL(u.Imei2, '') AS [IMEI 2],
                                           p.ProductName AS Phone, b.BrandName AS Brand, c.CustomerName AS Customer,
                                           CASE WHEN c.CustomerId = 'C0000' THEN '' ELSE c.PhoneNumber END AS [Customer Phone],
                                           si.LineTotal AS [Sold For], si.CostPrice AS Cost, ROUND(si.LineTotal - si.CostPrice, 2) AS Profit,
                                           CASE WHEN si.WarrantyMonths > 0 THEN date(s.SaleDate, '+' || si.WarrantyMonths || ' months') END AS [Warranty Until],
                                           s.PaymentMethod AS Payment
                                    FROM SaleItems si JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber
                                    JOIN Products p ON p.ProductId = si.ProductId JOIN Brands b ON b.BrandId = p.BrandId
                                    JOIN Customers c ON c.CustomerId = s.CustomerId
                                    LEFT JOIN ProductUnits u ON u.UnitId = si.UnitId
                                    WHERE s.Status = 'Completed' AND si.Imei IS NOT NULL AND s.SaleDate >= @from AND s.SaleDate < @to
                                    ORDER BY s.SaleDate DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Phones sold: {dt.Rows.Count}   •   Value: {M(Sum(dt, "Sold For"))}   •   Profit: {M(Sum(dt, "Profit"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "Brand-wise Sales", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT b.BrandName AS Brand, SUM(l.Quantity) AS [Qty Sold], SUM(l.NetRevenue) AS Revenue,
                                           SUM(l.NetRevenue - l.LineCost) AS [Gross Profit]
                                    FROM vw_SaleLines l JOIN Products p ON p.ProductId = l.ProductId JOIN Brands b ON b.BrandId = p.BrandId
                                    WHERE l.SaleDate >= @from AND l.SaleDate < @to
                                    GROUP BY b.BrandName ORDER BY Revenue DESC", Range(a));
                AddMargin(dt, "Gross Profit", "Revenue");
                return new ReportResult { Table = dt, Summary = $"Revenue: {M(Sum(dt, "Revenue"))}   •   Gross Profit: {M(Sum(dt, "Gross Profit"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "Cashier-wise Sales", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT u.FullName AS Cashier, COUNT(*) AS [Invoices], SUM(v.NetTotal) AS [Net Sales],
                                           SUM(v.ItemDiscount + v.BillDiscount) AS [Discounts Given]
                                    FROM vw_SalesWithCost v JOIN Users u ON u.UserId = v.UserId
                                    WHERE v.SaleDate >= @from AND v.SaleDate < @to GROUP BY u.FullName ORDER BY [Net Sales] DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Net Sales: {M(Sum(dt, "Net Sales"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Sales, Name = "Customer Credit Outstanding", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT CustomerId AS [Customer ID], CustomerName AS Customer, PhoneNumber AS Phone,
                                           CreditLimit AS [Credit Limit], OutstandingBalance AS [Outstanding]
                                    FROM Customers WHERE OutstandingBalance <> 0 ORDER BY OutstandingBalance DESC");
                return new ReportResult { Table = dt, Summary = $"Customers: {dt.Rows.Count}   •   Total outstanding: {M(Sum(dt, "Outstanding"))}" };
            }
        });

        list.Add(new ReportDef
        {
            Module = Sales, Name = "Customer Report (Top Customers)", Preset = DatePreset.ThisYear,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT c.CustomerId AS [Customer ID], c.CustomerName AS Customer, c.PhoneNumber AS Phone,
                                           COUNT(s.InvoiceNumber) AS Orders, IFNULL(SUM(s.NetTotal), 0) AS [Total Spent],
                                           ROUND(IFNULL(AVG(s.NetTotal), 0), 2) AS [Avg Bill], MAX(s.SaleDate) AS [Last Purchase],
                                           c.LoyaltyPoints AS Points, c.OutstandingBalance AS Outstanding
                                    FROM Customers c JOIN vw_SalesWithCost s ON s.CustomerId = c.CustomerId
                                    WHERE c.CustomerId <> 'C0000' AND s.SaleDate >= @from AND s.SaleDate < @to
                                    GROUP BY c.CustomerId, c.CustomerName, c.PhoneNumber, c.LoyaltyPoints, c.OutstandingBalance
                                    ORDER BY [Total Spent] DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Customers: {dt.Rows.Count}   •   Total spent: {M(Sum(dt, "Total Spent"))}" };
            }
        });

        // ======================= PURCHASES =======================
        ReportResult PurchasesBy(ReportArgs a, string period, string label)
        {
            var dt = Db.Query($@"SELECT {period} AS [{label}], COUNT(*) AS [GRNs],
                                        SUM(IFNULL(q.Units, 0)) AS [Units],
                                        SUM(g.TotalAmount) AS [Purchase Amount], SUM(g.PaidAmount) AS [Paid on GRN],
                                        SUM(g.TotalAmount - g.PaidAmount) AS [Unpaid on GRN]
                                 FROM GRN g
                                 LEFT JOIN (SELECT GRNNumber, SUM(Quantity) AS Units FROM GRNItems GROUP BY GRNNumber) q ON q.GRNNumber = g.GRNNumber
                                 WHERE g.GRNDate >= @from AND g.GRNDate < @to
                                 GROUP BY {period} ORDER BY [{label}]", Range(a));
            return new ReportResult { Table = dt, Summary = $"GRNs: {dt.Rows.Cast<DataRow>().Sum(r => Conv.Int(r["GRNs"]))}   •   Purchases: {M(Sum(dt, "Purchase Amount"))}" };
        }
        list.Add(new ReportDef { Module = Purchases, Name = "Daily Purchases", Preset = DatePreset.ThisMonth, Run = a => PurchasesBy(a, Day("g.GRNDate"), "Date") });
        list.Add(new ReportDef { Module = Purchases, Name = "Monthly Purchases", Preset = DatePreset.ThisYear, Run = a => PurchasesBy(a, Month("g.GRNDate"), "Month") });
        list.Add(new ReportDef
        {
            Module = Purchases, Name = "Supplier-wise Purchases", Preset = DatePreset.ThisYear,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT [Supplier ID], Supplier, GRNs, Purchases, Returns, Purchases - Returns AS [Net Purchases], [Current Payable]
                                    FROM (SELECT s.SupplierId AS [Supplier ID], s.SupplierName AS Supplier,
                                                 (SELECT COUNT(*) FROM GRN WHERE SupplierId = s.SupplierId AND GRNDate >= @from AND GRNDate < @to) AS GRNs,
                                                 IFNULL((SELECT SUM(TotalAmount) FROM GRN WHERE SupplierId = s.SupplierId AND GRNDate >= @from AND GRNDate < @to), 0) AS Purchases,
                                                 IFNULL((SELECT SUM(TotalAmount) FROM PurchaseReturns WHERE SupplierId = s.SupplierId AND ReturnDate >= @from AND ReturnDate < @to), 0) AS Returns,
                                                 b.Payable AS [Current Payable]
                                          FROM Suppliers s JOIN vw_SupplierBalance b ON b.SupplierId = s.SupplierId) x
                                    WHERE GRNs > 0 OR Returns > 0 OR [Current Payable] <> 0
                                    ORDER BY Purchases DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Purchases: {M(Sum(dt, "Purchases"))}   •   Returns: {M(Sum(dt, "Returns"))}   •   Total payable now: {M(Sum(dt, "Current Payable"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Purchases, Name = "Product-wise Purchases", Preset = DatePreset.ThisYear,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT p.SKU, p.Model, p.ProductName AS Product, c.CategoryName AS Category,
                                           SUM(gi.Quantity) AS [Qty Purchased], ROUND(SUM(gi.LineTotal) * 1.0 / NULLIF(SUM(gi.Quantity), 0), 2) AS [Avg Cost],
                                           SUM(gi.LineTotal) AS [Total Cost], COUNT(DISTINCT gi.GRNNumber) AS [GRNs]
                                    FROM GRNItems gi JOIN GRN g ON g.GRNNumber = gi.GRNNumber JOIN Products p ON p.ProductId = gi.ProductId
                                    JOIN Categories c ON c.CategoryId = p.CategoryId
                                    WHERE g.GRNDate >= @from AND g.GRNDate < @to
                                    GROUP BY p.SKU, p.Model, p.ProductName, c.CategoryName ORDER BY [Total Cost] DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Products: {dt.Rows.Count}   •   Total cost: {M(Sum(dt, "Total Cost"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Purchases, Name = "Purchase Returns", Preset = DatePreset.ThisYear,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT r.ReturnNumber AS [Return No], r.ReturnDate AS [Date], s.SupplierName AS Supplier, r.GRNNumber AS [GRN Ref],
                                           p.SKU, p.ProductName AS Product, i.Quantity AS Qty, i.CostPrice AS [Cost], i.LineTotal AS [Amount], r.Reason
                                    FROM PurchaseReturns r JOIN Suppliers s ON s.SupplierId = r.SupplierId
                                    JOIN PurchaseReturnItems i ON i.ReturnNumber = r.ReturnNumber JOIN Products p ON p.ProductId = i.ProductId
                                    WHERE r.ReturnDate >= @from AND r.ReturnDate < @to ORDER BY r.ReturnDate DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Return lines: {dt.Rows.Count}   •   Total returned: {M(Sum(dt, "Amount"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Purchases, Name = "GRN Details", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT g.GRNNumber AS [GRN No], g.GRNDate AS [Date], s.SupplierName AS Supplier, g.SupplierInvoiceNo AS [Supplier Inv],
                                           p.SKU, p.ProductName AS Product, gi.Quantity AS Qty, gi.CostPrice AS Cost, gi.SellingPrice AS [Selling],
                                           gi.LineTotal AS [Line Total]
                                    FROM GRN g JOIN Suppliers s ON s.SupplierId = g.SupplierId JOIN GRNItems gi ON gi.GRNNumber = g.GRNNumber
                                    JOIN Products p ON p.ProductId = gi.ProductId
                                    WHERE g.GRNDate >= @from AND g.GRNDate < @to ORDER BY g.GRNDate DESC, g.GRNNumber", Range(a));
                return new ReportResult { Table = dt, Summary = $"Lines: {dt.Rows.Count}   •   Total: {M(Sum(dt, "Line Total"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Purchases, Name = "Supplier Payables", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT SupplierId AS [Supplier ID], SupplierName AS Supplier, TotalPurchases AS [Total Purchases],
                                           TotalPaid AS [Total Paid], TotalReturns AS [Returns], Payable
                                    FROM vw_SupplierBalance WHERE TotalPurchases <> 0 OR Payable <> 0 ORDER BY Payable DESC");
                return new ReportResult { Table = dt, Summary = $"Total payable: {M(Sum(dt, "Payable"))}" };
            }
        });

        // ======================= PROFIT =======================
        ReportResult ProfitBy(ReportArgs a, string salesPeriod, string expensePeriod, string label)
        {
            var sales = Db.Query($@"SELECT {salesPeriod} AS P, SUM(NetTotal) AS Sales, SUM(Cogs) AS Cost, SUM(GrossProfit) AS GP
                                    FROM vw_SalesWithCost WHERE SaleDate >= @from AND SaleDate < @to GROUP BY {salesPeriod}", Range(a));
            var exp = Db.Query($@"SELECT {expensePeriod} AS P, SUM(Amount) AS E FROM Expenses
                                  WHERE ExpenseDate >= @from AND ExpenseDate < @to GROUP BY {expensePeriod}", Range(a));
            var dt = new DataTable();
            dt.Columns.Add(label, typeof(string));
            dt.Columns.Add("Net Sales", typeof(decimal));
            dt.Columns.Add("Cost of Goods", typeof(decimal));
            dt.Columns.Add("Gross Profit", typeof(decimal));
            dt.Columns.Add("Expenses", typeof(decimal));
            dt.Columns.Add("Net Profit", typeof(decimal));
            var keys = sales.Rows.Cast<DataRow>().Select(r => Conv.Str(r["P"]))
                .Union(exp.Rows.Cast<DataRow>().Select(r => Conv.Str(r["P"]))).OrderBy(k => k).ToList();
            foreach (var k in keys)
            {
                var s = sales.Rows.Cast<DataRow>().FirstOrDefault(r => Conv.Str(r["P"]) == k);
                var e = exp.Rows.Cast<DataRow>().FirstOrDefault(r => Conv.Str(r["P"]) == k);
                var gp = s == null ? 0 : Conv.Dec(s["GP"]);
                var ex = e == null ? 0 : Conv.Dec(e["E"]);
                dt.Rows.Add(k, s == null ? 0 : Conv.Dec(s["Sales"]), s == null ? 0 : Conv.Dec(s["Cost"]), gp, ex, gp - ex);
            }
            AddMargin(dt, "Gross Profit", "Net Sales", "GP Margin %");
            return new ReportResult
            {
                Table = dt,
                Summary = $"Net Sales: {M(Sum(dt, "Net Sales"))}   •   Gross Profit: {M(Sum(dt, "Gross Profit"))}   •   Expenses: {M(Sum(dt, "Expenses"))}   •   Net Profit: {M(Sum(dt, "Net Profit"))}"
            };
        }
        list.Add(new ReportDef { Module = Profit, Name = "Daily Profit", Preset = DatePreset.ThisMonth, Run = a => ProfitBy(a, Day("SaleDate"), Day("ExpenseDate"), "Date") });
        list.Add(new ReportDef { Module = Profit, Name = "Monthly Profit", Preset = DatePreset.ThisYear, Run = a => ProfitBy(a, Month("SaleDate"), Month("ExpenseDate"), "Month") });

        ReportResult ProfitGroup(ReportArgs a, string groupCols, string selectCols)
        {
            var dt = Db.Query($@"SELECT {selectCols}, SUM(l.Quantity) AS [Qty Sold], SUM(l.NetRevenue) AS [Revenue], SUM(l.LineCost) AS [Cost],
                                        SUM(l.NetRevenue - l.LineCost) AS [Gross Profit]
                                 FROM vw_SaleLines l JOIN Products p ON p.ProductId = l.ProductId JOIN Categories c ON c.CategoryId = p.CategoryId
                                 WHERE l.SaleDate >= @from AND l.SaleDate < @to
                                 GROUP BY {groupCols} ORDER BY [Gross Profit] DESC", Range(a));
            AddMargin(dt, "Gross Profit", "Revenue");
            return new ReportResult { Table = dt, Summary = $"Revenue: {M(Sum(dt, "Revenue"))}   •   Cost: {M(Sum(dt, "Cost"))}   •   Gross Profit: {M(Sum(dt, "Gross Profit"))}" };
        }
        list.Add(new ReportDef
        {
            Module = Profit, Name = "Product-wise Profit", Preset = DatePreset.ThisMonth,
            Run = a => ProfitGroup(a, "p.SKU, p.ProductName, c.CategoryName", "p.SKU, p.ProductName AS Product, c.CategoryName AS Category")
        });
        list.Add(new ReportDef
        {
            Module = Profit, Name = "Category-wise Profit", Preset = DatePreset.ThisMonth,
            Run = a => ProfitGroup(a, "c.CategoryName", "c.CategoryName AS Category")
        });

        DataTable Statement() { var t = new DataTable(); t.Columns.Add("Description", typeof(string)); t.Columns.Add("Amount (Rs.)", typeof(decimal)); return t; }
        list.Add(new ReportDef
        {
            Module = Profit, Name = "Gross Profit", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var r = Db.Row(@"SELECT COUNT(*) AS Bills, IFNULL(SUM(SubTotal), 0) AS Gross, IFNULL(SUM(ItemDiscount), 0) AS ItemD, IFNULL(SUM(BillDiscount), 0) AS BillD,
                                        IFNULL(SUM(NetTotal), 0) AS Net, IFNULL(SUM(Cogs), 0) AS Cogs, IFNULL(SUM(GrossProfit), 0) AS GP
                                 FROM vw_SalesWithCost WHERE SaleDate >= @from AND SaleDate < @to", Range(a));
                var t = Statement();
                t.Rows.Add("Gross sales (before discounts)", Conv.Dec(r["Gross"]));
                t.Rows.Add("Less: item discounts", -Conv.Dec(r["ItemD"]));
                t.Rows.Add("Less: bill discounts", -Conv.Dec(r["BillD"]));
                t.Rows.Add("NET SALES", Conv.Dec(r["Net"]));
                t.Rows.Add("Less: cost of goods sold", -Conv.Dec(r["Cogs"]));
                t.Rows.Add("GROSS PROFIT", Conv.Dec(r["GP"]));
                var net = Conv.Dec(r["Net"]);
                return new ReportResult { Table = t, Summary = $"Invoices: {Conv.Int(r["Bills"])}   •   Gross margin: {(net == 0 ? 0 : Conv.Dec(r["GP"]) * 100 / net):0.0}%" };
            }
        });
        list.Add(new ReportDef
        {
            Module = Profit, Name = "Net Profit", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var r = Db.Row(@"SELECT IFNULL(SUM(NetTotal), 0) AS Net, IFNULL(SUM(Cogs), 0) AS Cogs, IFNULL(SUM(GrossProfit), 0) AS GP
                                 FROM vw_SalesWithCost WHERE SaleDate >= @from AND SaleDate < @to", Range(a));
                var exp = Db.Query(@"SELECT Category, SUM(Amount) AS Amount FROM Expenses WHERE ExpenseDate >= @from AND ExpenseDate < @to
                                     GROUP BY Category ORDER BY Amount DESC", Range(a));
                var t = Statement();
                t.Rows.Add("NET SALES", Conv.Dec(r["Net"]));
                t.Rows.Add("Less: cost of goods sold", -Conv.Dec(r["Cogs"]));
                t.Rows.Add("GROSS PROFIT", Conv.Dec(r["GP"]));
                var repairIncome = Db.Dec("SELECT IFNULL(SUM(Amount), 0) FROM RepairPayments WHERE PaymentDate >= @from AND PaymentDate < @to", Range(a));
                if (repairIncome != 0) t.Rows.Add("Add: repair / service income", repairIncome);
                decimal totalExp = 0;
                foreach (DataRow e in exp.Rows)
                {
                    t.Rows.Add("Less expense: " + Conv.Str(e["Category"]), -Conv.Dec(e["Amount"]));
                    totalExp += Conv.Dec(e["Amount"]);
                }
                t.Rows.Add("TOTAL EXPENSES", -totalExp);
                var netProfit = Conv.Dec(r["GP"]) + repairIncome - totalExp;
                t.Rows.Add("NET PROFIT", netProfit);
                return new ReportResult { Table = t, Summary = $"Net Profit: {M(netProfit)}   (Gross Profit {M(Conv.Dec(r["GP"]))} + Repairs {M(repairIncome)} - Expenses {M(totalExp)})" };
            }
        });

        // ======================= BEST SELLING =======================
        ReportResult Top(ReportArgs a, int n)
        {
            var order = a.Option switch { "Revenue" => "[Revenue]", "Gross Profit" => "[Gross Profit]", _ => "[Quantity Sold]" };
            var dt = Db.Query($@"SELECT p.SKU, p.Model, p.ProductName AS Product, c.CategoryName AS Category,
                                        SUM(l.Quantity) AS [Quantity Sold], SUM(l.NetRevenue) AS [Revenue], SUM(l.NetRevenue - l.LineCost) AS [Gross Profit],
                                        p.CurrentStock AS [Stock Now]
                                 FROM vw_SaleLines l JOIN Products p ON p.ProductId = l.ProductId JOIN Categories c ON c.CategoryId = p.CategoryId
                                 WHERE l.SaleDate >= @from AND l.SaleDate < @to
                                 GROUP BY p.SKU, p.Model, p.ProductName, c.CategoryName, p.CurrentStock
                                 ORDER BY {order} DESC
                                 LIMIT {n}", Range(a));
            dt.Columns.Add("Rank", typeof(int)).SetOrdinal(0);
            for (int i = 0; i < dt.Rows.Count; i++) dt.Rows[i]["Rank"] = i + 1;
            return new ReportResult { Table = dt, Summary = $"Qty: {dt.Rows.Cast<DataRow>().Sum(r => Conv.Int(r["Quantity Sold"])):N0}   •   Revenue: {M(Sum(dt, "Revenue"))}   •   Gross Profit: {M(Sum(dt, "Gross Profit"))}" };
        }
        var sortOptions = new[] { "Quantity Sold", "Revenue", "Gross Profit" };
        list.Add(new ReportDef { Module = BestSelling, Name = "Top 10 Products", Preset = DatePreset.ThisMonth, OptionLabel = "Sort by", Options = sortOptions, Run = a => Top(a, 10) });
        list.Add(new ReportDef { Module = BestSelling, Name = "Top 20 Products", Preset = DatePreset.ThisMonth, OptionLabel = "Sort by", Options = sortOptions, Run = a => Top(a, 20) });
        list.Add(new ReportDef { Module = BestSelling, Name = "Top 50 Products", Preset = DatePreset.ThisYear, OptionLabel = "Sort by", Options = sortOptions, Run = a => Top(a, 50) });

        // ======================= SLOW MOVING =======================
        list.Add(new ReportDef
        {
            Module = SlowMoving, Name = "Slow Moving Products", Preset = DatePreset.Last90Days,
            OptionLabel = "Max qty sold in period", Options = new[] { "0", "1", "2", "5", "10" },
            Run = a =>
            {
                int max = int.TryParse(a.Option, out var m) ? m : 0;
                var dt = Db.Query(@"SELECT SKU, Model, Product, Category, Location, Stock, [Stock Value], [Sold in Period], [Last Sold],
                                           CAST(julianday('now', 'localtime') - julianday(IFNULL([Last Sold], CreatedAt)) AS INTEGER) AS [Days Without Sale]
                                    FROM (SELECT p.SKU, p.Model, p.ProductName AS Product, c.CategoryName AS Category, IFNULL(p.Location, '') AS Location,
                                                 p.CurrentStock AS Stock, ROUND(p.CurrentStock * p.CostPrice, 2) AS [Stock Value],
                                                 IFNULL((SELECT SUM(Quantity) FROM vw_SaleLines WHERE ProductId = p.ProductId AND SaleDate >= @from AND SaleDate < @to), 0) AS [Sold in Period],
                                                 (SELECT MAX(SaleDate) FROM vw_SaleLines WHERE ProductId = p.ProductId) AS [Last Sold],
                                                 p.CreatedAt
                                          FROM Products p JOIN Categories c ON c.CategoryId = p.CategoryId
                                          WHERE p.IsActive = 1 AND p.CurrentStock > 0) x
                                    WHERE [Sold in Period] <= @max
                                    ORDER BY [Stock Value] DESC", ("@from", a.From.Date), ("@to", a.ToExclusive), ("@max", max));
                return new ReportResult { Table = dt, Summary = $"Products: {dt.Rows.Count}   •   Money locked in slow stock (cost): {M(Sum(dt, "Stock Value"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = SlowMoving, Name = "Never Sold Products", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT p.SKU, p.Model, p.ProductName AS Product, c.CategoryName AS Category, IFNULL(p.Location, '') AS Location,
                                           p.CurrentStock AS [Stock], ROUND(p.CurrentStock * p.CostPrice, 2) AS [Stock Value], p.CreatedAt AS [Added On]
                                    FROM Products p JOIN Categories c ON c.CategoryId = p.CategoryId
                                    WHERE p.IsActive = 1 AND p.CurrentStock > 0 AND NOT EXISTS (SELECT 1 FROM vw_SaleLines l WHERE l.ProductId = p.ProductId)
                                    ORDER BY [Stock Value] DESC");
                return new ReportResult { Table = dt, Summary = $"Products: {dt.Rows.Count}   •   Stock value: {M(Sum(dt, "Stock Value"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = SlowMoving, Name = "IMEI Stock List (Phones in Stock)", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT u.Imei AS IMEI, IFNULL(u.Imei2, '') AS [IMEI 2], p.ProductName AS Phone, b.BrandName AS Brand,
                                           IFNULL(p.Model, '') AS Model, IFNULL(p.Color, '') AS Color, u.CostPrice AS Cost, p.SellingPrice AS [Selling Price],
                                           IFNULL(u.GRNNumber, 'Opening') AS GRN, IFNULL(sp.SupplierName, '') AS Supplier, u.AddedAt AS [In Stock Since],
                                           CAST(julianday('now', 'localtime') - julianday(u.AddedAt) AS INTEGER) AS [Days in Stock]
                                    FROM ProductUnits u JOIN Products p ON p.ProductId = u.ProductId JOIN Brands b ON b.BrandId = p.BrandId
                                    LEFT JOIN GRN g ON g.GRNNumber = u.GRNNumber LEFT JOIN Suppliers sp ON sp.SupplierId = g.SupplierId
                                    WHERE u.Status = 'In Stock'
                                    ORDER BY b.BrandName, p.ProductName, u.AddedAt");
                return new ReportResult { Table = dt, Summary = $"Phones in stock: {dt.Rows.Count}   •   Stock value (cost): {M(Sum(dt, "Cost"))}   •   At selling price: {M(Sum(dt, "Selling Price"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = SlowMoving, Name = "Low Stock / Reorder List", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT p.SKU, p.Model, p.ProductName AS Product, b.BrandName AS Brand, c.CategoryName AS Category,
                                           IFNULL(p.Location, '') AS Location, p.CurrentStock AS [Stock], p.MinimumStock AS [Minimum],
                                           CASE WHEN p.MinimumStock * 2 - p.CurrentStock > 0 THEN p.MinimumStock * 2 - p.CurrentStock ELSE 0 END AS [Suggested Order],
                                           p.CostPrice AS [Cost Price]
                                    FROM Products p JOIN Categories c ON c.CategoryId = p.CategoryId JOIN Brands b ON b.BrandId = p.BrandId
                                    WHERE p.IsActive = 1 AND p.CurrentStock <= p.MinimumStock ORDER BY p.CurrentStock, p.ProductName");
                return new ReportResult { Table = dt, Summary = $"Items to reorder: {dt.Rows.Count}" };
            }
        });

        // ======================= REPAIRS & INSTALLMENTS =======================
        list.Add(new ReportDef
        {
            Module = RepairsInstallments, Name = "Repair Jobs", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT r.RepairId AS [Job No], r.CreatedAt AS [Received], c.CustomerName AS Customer, c.PhoneNumber AS Phone,
                                           r.Device, IFNULL(r.Imei, '') AS IMEI, r.Problem AS [Fault], IFNULL(u.FullName, '') AS Technician,
                                           r.CostEstimate AS Estimate, r.ActualCost AS [Actual Cost], r.AdvancePayment + r.BalancePaid AS Paid,
                                           CASE WHEN r.Status = 'Cancelled' THEN 0 ELSE MAX((CASE WHEN r.ActualCost > 0 THEN r.ActualCost ELSE r.CostEstimate END) - r.AdvancePayment - r.BalancePaid, 0) END AS Balance,
                                           r.Status
                                    FROM Repairs r JOIN Customers c ON c.CustomerId = r.CustomerId LEFT JOIN Users u ON u.UserId = r.TechnicianId
                                    WHERE r.CreatedAt >= @from AND r.CreatedAt < @to ORDER BY r.CreatedAt DESC", Range(a));
                var byStatus = string.Join("  ", dt.Rows.Cast<DataRow>().GroupBy(x => Conv.Str(x["Status"])).Select(g => $"{g.Key} {g.Count()}"));
                return new ReportResult { Table = dt, Summary = $"Jobs: {dt.Rows.Count} ({byStatus})   •   Paid: {M(Sum(dt, "Paid"))}   •   Balance due: {M(Sum(dt, "Balance"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = RepairsInstallments, Name = "Repair Income (Daily)", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT substr(PaymentDate, 1, 10) AS [Date], COUNT(*) AS Payments,
                                           SUM(CASE WHEN PaymentType = 'Advance' THEN Amount ELSE 0 END) AS Advances,
                                           SUM(CASE WHEN PaymentType = 'Final' THEN Amount ELSE 0 END) AS [On Delivery], SUM(Amount) AS Total
                                    FROM RepairPayments WHERE PaymentDate >= @from AND PaymentDate < @to
                                    GROUP BY substr(PaymentDate, 1, 10) ORDER BY [Date]", Range(a));
                return new ReportResult { Table = dt, Summary = $"Repair income: {M(Sum(dt, "Total"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = RepairsInstallments, Name = "Installment Contracts", Preset = DatePreset.ThisYear,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT k.ContractId AS [Contract], k.CreatedAt AS [Date], k.InvoiceNumber AS [Invoice], c.CustomerName AS Customer,
                                           c.PhoneNumber AS Phone, k.BillTotal AS [Bill Total], k.DownPayment AS [Down Payment], k.InterestRate AS [Interest %],
                                           k.TotalPayable AS [To Pay], k.PaidAmount AS Paid, ROUND(k.TotalPayable - k.PaidAmount, 2) AS Remaining,
                                           k.Months, k.MonthlyAmount AS Monthly, k.Status
                                    FROM InstallmentContracts k JOIN Customers c ON c.CustomerId = k.CustomerId
                                    WHERE k.CreatedAt >= @from AND k.CreatedAt < @to ORDER BY k.CreatedAt DESC", Range(a));
                return new ReportResult { Table = dt, Summary = $"Contracts: {dt.Rows.Count}   •   To collect: {M(Sum(dt, "To Pay"))}   •   Collected: {M(Sum(dt, "Paid"))}   •   Remaining: {M(Sum(dt, "Remaining"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = RepairsInstallments, Name = "Overdue Installments", UsesDates = false,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT k.ContractId AS [Contract], c.CustomerName AS Customer, c.PhoneNumber AS Phone, s.InstallmentNo AS [No],
                                           s.DueDate AS [Due Date], ROUND(s.Amount - s.PaidAmount, 2) AS [Amount Due],
                                           CAST(julianday(date('now', 'localtime')) - julianday(date(s.DueDate)) AS INTEGER) AS [Days Late]
                                    FROM InstallmentSchedule s JOIN InstallmentContracts k ON k.ContractId = s.ContractId
                                    JOIN Customers c ON c.CustomerId = k.CustomerId
                                    WHERE k.Status = 'Active' AND s.PaidAmount < s.Amount - 0.001 AND s.DueDate < date('now', 'localtime')
                                    ORDER BY s.DueDate");
                return new ReportResult { Table = dt, Summary = $"Overdue installments: {dt.Rows.Count}   •   Amount overdue: {M(Sum(dt, "Amount Due"))}" };
            }
        });
        list.Add(new ReportDef
        {
            Module = RepairsInstallments, Name = "Installment Collections (Daily)", Preset = DatePreset.ThisMonth,
            Run = a =>
            {
                var dt = Db.Query(@"SELECT substr(PaymentDate, 1, 10) AS [Date], COUNT(*) AS Payments, SUM(Amount) AS Collected
                                    FROM InstallmentPayments WHERE PaymentDate >= @from AND PaymentDate < @to
                                    GROUP BY substr(PaymentDate, 1, 10) ORDER BY [Date]", Range(a));
                return new ReportResult { Table = dt, Summary = $"Collected: {M(Sum(dt, "Collected"))}" };
            }
        });

        return list;
    }

    public static (DateTime From, DateTime To) RangeFor(DatePreset p)
    {
        var t = DateTime.Today;
        return p switch
        {
            DatePreset.Today => (t, t),
            DatePreset.ThisWeek => (t.AddDays(-(((int)t.DayOfWeek + 6) % 7)), t),
            DatePreset.ThisMonth => (new DateTime(t.Year, t.Month, 1), t),
            DatePreset.ThisYear => (new DateTime(t.Year, 1, 1), t),
            DatePreset.Last30Days => (t.AddDays(-29), t),
            DatePreset.Last90Days => (t.AddDays(-89), t),
            DatePreset.Last12Months => (new DateTime(t.Year, t.Month, 1).AddMonths(-11), t),
            DatePreset.Last5Years => (new DateTime(t.Year - 4, 1, 1), t),
            _ => (t, t)
        };
    }
}
