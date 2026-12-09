namespace PhonePOS.Forms;

/// <summary>Installment plan chosen at the POS: down payment, months, interest, first due date.</summary>
public class InstallmentPlanDialog : Form
{
    private readonly decimal _net;
    private readonly TextBox _down = Ui.MoneyBox();
    private readonly NumericUpDown _months = new NumericUpDown { Minimum = 1, Maximum = 36, Value = 6, Width = 80, Anchor = AnchorStyles.Left, Font = Theme.Body };
    private readonly TextBox _rate = Ui.MoneyBox();
    private readonly DateTimePicker _first = Ui.Date();
    private readonly Label _preview = new Label { AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Primary, Margin = new Padding(3, 8, 3, 8), UseMnemonic = false };

    public decimal DownPayment { get; private set; }
    public int Months { get; private set; }
    public decimal InterestRate { get; private set; }
    public DateTime FirstDue { get; private set; }

    public InstallmentPlanDialog(decimal net, string customerName)
    {
        _net = net;
        Ui.StyleDialog(this, "Installment Plan", 500, 420);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(Ui.Lbl("Bill total: Rs. " + Ui.Money(net), Theme.H2, Theme.Accent));
        root.Controls.Add(Ui.Lbl("Customer: " + customerName, Theme.Body, Theme.Muted));
        var f = new FieldLayout(1, 150);
        f.Add("Down payment (Rs.)", _down, true);
        f.Add("Number of months", _months, true);
        f.Add("Interest for plan (%)", _rate);
        f.Add("First due date", _first, true);
        root.Controls.Add(f);
        root.Controls.Add(_preview);
        _down.Text = Math.Round(net * 0.25m, 0).ToString("0", CultureInfo.InvariantCulture);
        _rate.Text = "0";
        _first.Value = DateTime.Today.AddMonths(1);
        _first.Anchor = AnchorStyles.Left;
        var ok = Ui.Btn("Create Plan", Theme.Success, (s, e) => Accept(), 130);
        var cancel = Ui.Outline("Cancel", Theme.Neutral, (s, e) => DialogResult = DialogResult.Cancel, 90);
        var bar = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        bar.Controls.Add(cancel); bar.Controls.Add(ok);
        root.Controls.Add(bar);
        Controls.Add(root);
        AcceptButton = ok; CancelButton = cancel;
        _down.TextChanged += (s, e) => Preview();
        _rate.TextChanged += (s, e) => Preview();
        _months.ValueChanged += (s, e) => Preview();
        Preview();
    }

    public static (decimal Loan, decimal Payable, decimal Monthly) Calc(decimal net, decimal down, decimal rate, int months)
    {
        var loan = Math.Max(0, net - down);
        var payable = Math.Round(loan * (1 + rate / 100m), 2);
        var monthly = months > 0 ? Math.Round(payable / months, 2) : payable;
        return (loan, payable, monthly);
    }

    private void Preview()
    {
        var (loan, payable, monthly) = Calc(_net, Validators.Money(_down.Text), Validators.Money(_rate.Text), (int)_months.Value);
        _preview.Text = $"Balance Rs. {Ui.Money(loan)}  →  to pay Rs. {Ui.Money(payable)}\n{(int)_months.Value} monthly payments of Rs. {Ui.Money(monthly)}";
    }

    private void Accept()
    {
        var down = Validators.Money(_down.Text);
        if (down >= _net) { Ui.Warn("Down payment must be less than the bill total. Use Cash instead."); return; }
        if (Validators.Money(_rate.Text) > 100) { Ui.Warn("Interest looks too high (over 100%)."); return; }
        if (_first.Value.Date < DateTime.Today) { Ui.Warn("First due date cannot be in the past."); return; }
        DownPayment = down;
        Months = (int)_months.Value;
        InterestRate = Validators.Money(_rate.Text);
        FirstDue = _first.Value.Date;
        DialogResult = DialogResult.OK;
    }

    /// <summary>Creates the contract and its monthly schedule inside the sale transaction.</summary>
    public static string CreateContract(DbTx tx, string invoice, string customerId, decimal net, decimal down, decimal rate, int months, DateTime firstDue)
    {
        var (loan, payable, monthly) = Calc(net, down, rate, months);
        var id = IdGenerator.Contract(tx);
        tx.Execute(@"INSERT INTO InstallmentContracts (ContractId, InvoiceNumber, CustomerId, BillTotal, DownPayment, LoanAmount, InterestRate,
                       TotalPayable, Months, MonthlyAmount, UserId)
                     VALUES (@k, @i, @c, @b, @d, @l, @r, @p, @m, @mo, @u)",
            ("@k", id), ("@i", invoice), ("@c", customerId), ("@b", net), ("@d", down), ("@l", loan), ("@r", rate),
            ("@p", payable), ("@m", months), ("@mo", monthly), ("@u", Session.User.UserId));
        for (int n = 1; n <= months; n++)
        {
            var amount = n < months ? monthly : payable - monthly * (months - 1);
            tx.Execute("INSERT INTO InstallmentSchedule (ContractId, InstallmentNo, DueDate, Amount) VALUES (@k, @n, @d, @a)",
                ("@k", id), ("@n", n), ("@d", firstDue.AddMonths(n - 1)), ("@a", amount));
        }
        return id;
    }
}

/// <summary>Installment contracts: schedule, overdue tracking and payment collection (from phone-pos "Installments").</summary>
public class InstallmentsForm : Form
{
    private readonly ComboBox _filter = Ui.Combo();
    private readonly TextBox _search = Ui.Txt();
    private readonly Label _summary = new Label { AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Primary, Margin = new Padding(2, 2, 2, 8), UseMnemonic = false };
    private readonly DataGridView _contracts = Ui.Grid();
    private readonly DataGridView _schedule = Ui.Grid();
    private readonly DataGridView _payments = Ui.Grid();
    private readonly Label _title = Ui.Lbl("Select a contract", Theme.H3);
    private readonly Label _info = new Label { AutoSize = true, Font = Theme.Body, ForeColor = Theme.Muted, Margin = new Padding(3, 2, 3, 6), UseMnemonic = false };
    private readonly Button _pay, _default, _receipt;
    private readonly Timer _timer = new Timer { Interval = 400 };

    public InstallmentsForm()
    {
        Ui.StyleForm(this, "Installments", 1250, 800);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        root.Controls.Add(Ui.Header("Installments", "Installment sales - collect monthly payments, see what is overdue"), 0, 0);
        _filter.Items.AddRange(new object[] { "Active", "Overdue", "Completed", "Defaulted", "All" });
        _filter.SelectedIndex = 0;
        _filter.Width = 120; _search.Width = 260;
        _filter.Anchor = _search.Anchor = AnchorStyles.Left;
        var bar = Ui.Flow(Ui.Lbl("Status", Theme.BodyBold), _filter, Ui.Lbl("Search", Theme.BodyBold), _search,
            Ui.Lbl("contract, invoice, customer, phone", Theme.Small, Theme.Muted), Ui.Btn("Refresh", Theme.Primary, (s, e) => LoadData(), 90, 32));
        bar.BackColor = Theme.Surface;
        root.Controls.Add(Ui.Card(bar), 0, 1);
        root.Controls.Add(_summary, 0, 2);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Background, SplitterWidth = 8 };
        split.Panel1.Controls.Add(Ui.Card(_contracts, false, 0));
        var detail = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Theme.Surface };
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _pay = Ui.Btn("Add Payment", Theme.Success, (s, e) => AddPayment(), 130, 32);
        _receipt = Ui.Outline("Print Last Receipt", Theme.Neutral, (s, e) => PrintLastReceipt(), 150, 32);
        _default = Ui.Outline("Mark Defaulted", Theme.Danger, (s, e) => MarkDefaulted(), 140, 32);
        var titleBar = Ui.Flow(_title, _pay, _receipt, _default);
        titleBar.BackColor = Theme.Surface;
        detail.Controls.Add(titleBar, 0, 0); detail.SetColumnSpan(titleBar, 2);
        detail.Controls.Add(_info, 0, 1); detail.SetColumnSpan(_info, 2);
        _schedule.Margin = new Padding(0, 0, 8, 0);
        detail.Controls.Add(_schedule, 0, 2);
        detail.Controls.Add(_payments, 1, 2);
        split.Panel2.Controls.Add(Ui.Card(detail, false, 12));
        root.Controls.Add(split, 0, 3);

        _filter.SelectedIndexChanged += (s, e) => LoadData();
        _search.TextChanged += (s, e) => { _timer.Stop(); _timer.Start(); };
        _timer.Tick += (s, e) => { _timer.Stop(); LoadData(); };
        _contracts.SelectionChanged += (s, e) => ShowContract();
        Load += (s, e) => { split.SplitterDistance = Math.Max(120, (int)(split.Height * 0.5)); LoadData(); };
    }

    private const string OverdueCond = "s.PaidAmount < s.Amount - 0.001 AND s.DueDate < date('now', 'localtime')";

    private void LoadData()
    {
        Ui.Try(() =>
        {
            var q = _search.Text.Trim();
            _contracts.DataSource = Db.Query(@"
                SELECT k.ContractId AS [Contract], k.CreatedAt AS [Date], k.InvoiceNumber AS [Invoice], c.CustomerName AS Customer,
                       c.PhoneNumber AS Phone, k.BillTotal AS [Bill Total], k.DownPayment AS [Down Payment], k.TotalPayable AS [To Pay],
                       k.PaidAmount AS [Paid], ROUND(k.TotalPayable - k.PaidAmount, 2) AS [Remaining], k.MonthlyAmount AS [Monthly],
                       (SELECT MIN(s.DueDate) FROM InstallmentSchedule s WHERE s.ContractId = k.ContractId AND s.PaidAmount < s.Amount - 0.001) AS [Next Due],
                       IFNULL((SELECT SUM(s.Amount - s.PaidAmount) FROM InstallmentSchedule s WHERE s.ContractId = k.ContractId AND " + OverdueCond + @"), 0) AS [Overdue],
                       k.Status
                FROM InstallmentContracts k JOIN Customers c ON c.CustomerId = k.CustomerId
                WHERE (@f = 'All'
                       OR (@f = 'Overdue' AND k.Status = 'Active' AND EXISTS (SELECT 1 FROM InstallmentSchedule s WHERE s.ContractId = k.ContractId AND " + OverdueCond + @"))
                       OR k.Status = @f)
                  AND (@q = '' OR k.ContractId LIKE @l ESCAPE '\' OR k.InvoiceNumber LIKE @l ESCAPE '\' OR c.CustomerName LIKE @l ESCAPE '\' OR c.PhoneNumber LIKE @l ESCAPE '\')
                ORDER BY k.CreatedAt DESC", ("@f", _filter.Text), ("@q", q), ("@l", "%" + Repo.EscapeLike(q) + "%"));
            foreach (DataGridViewRow row in _contracts.Rows)
                if (Conv.Dec(row.Cells["Overdue"].Value) > 0) row.DefaultCellStyle.BackColor = Theme.OutStockBack;
            var s = Db.Row(@"SELECT COUNT(*) AS N, IFNULL(SUM(TotalPayable - PaidAmount), 0) AS R FROM InstallmentContracts WHERE Status = 'Active'");
            var overdue = Db.Dec(@"SELECT IFNULL(SUM(s.Amount - s.PaidAmount), 0) FROM InstallmentSchedule s
                                   JOIN InstallmentContracts k ON k.ContractId = s.ContractId WHERE k.Status = 'Active' AND " + OverdueCond);
            var month = Db.Dec("SELECT IFNULL(SUM(Amount), 0) FROM InstallmentPayments WHERE PaymentDate >= @m",
                ("@m", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)));
            _summary.Text = $"Active contracts: {Conv.Int(s["N"])}   •   Still to collect: Rs. {Ui.Money(Conv.Dec(s["R"]))}   •   " +
                            $"Overdue now: Rs. {Ui.Money(overdue)}   •   Collected this month: Rs. {Ui.Money(month)}";
            if (_contracts.Rows.Count == 0) ShowContract();
        });
    }

    private string Selected => _contracts.CurrentRow == null ? null : Conv.Str(_contracts.CurrentRow.Cells["Contract"].Value);

    private void ShowContract()
    {
        var id = Selected;
        _pay.Enabled = _default.Enabled = _receipt.Enabled = false;
        if (string.IsNullOrEmpty(id))
        {
            _title.Text = "Select a contract"; _info.Text = "";
            _schedule.DataSource = null; _payments.DataSource = null;
            return;
        }
        Ui.Try(() =>
        {
            var k = Db.Row(@"SELECT k.*, c.CustomerName, c.PhoneNumber FROM InstallmentContracts k JOIN Customers c ON c.CustomerId = k.CustomerId
                             WHERE k.ContractId = @k", ("@k", id));
            var status = Conv.Str(k["Status"]);
            _title.Text = $"{id}  -  {k["CustomerName"]}  ({k["PhoneNumber"]})";
            _info.Text = $"Invoice {k["InvoiceNumber"]}   •   Bill Rs. {Ui.Money(Conv.Dec(k["BillTotal"]))}   •   Down payment Rs. {Ui.Money(Conv.Dec(k["DownPayment"]))}" +
                         $"   •   Interest {Conv.Dec(k["InterestRate"]):0.##}%   •   {Conv.Int(k["Months"])} x Rs. {Ui.Money(Conv.Dec(k["MonthlyAmount"]))}" +
                         $"   •   Paid Rs. {Ui.Money(Conv.Dec(k["PaidAmount"]))} of Rs. {Ui.Money(Conv.Dec(k["TotalPayable"]))}   •   {status}";
            _schedule.DataSource = Db.Query(@"
                SELECT InstallmentNo AS [No], DueDate AS [Due Date], Amount, PaidAmount AS Paid, ROUND(Amount - PaidAmount, 2) AS Balance,
                       CASE WHEN PaidAmount >= Amount - 0.001 THEN 'Paid'
                            WHEN DueDate < date('now', 'localtime') THEN 'Overdue'
                            WHEN PaidAmount > 0 THEN 'Part paid' ELSE 'Due' END AS Status,
                       PaidDate AS [Paid On]
                FROM InstallmentSchedule WHERE ContractId = @k ORDER BY InstallmentNo", ("@k", id));
            foreach (DataGridViewRow row in _schedule.Rows)
            {
                var st = Conv.Str(row.Cells["Status"].Value);
                if (st == "Overdue") row.DefaultCellStyle.BackColor = Theme.OutStockBack;
                else if (st == "Paid") row.DefaultCellStyle.ForeColor = Theme.Success;
            }
            _payments.DataSource = Db.Query(@"SELECT p.PaymentDate AS [Date], p.Amount, p.Method, IFNULL(p.Reference, '') AS Reference, u.FullName AS [Received By]
                                             FROM InstallmentPayments p JOIN Users u ON u.UserId = p.UserId
                                             WHERE p.ContractId = @k ORDER BY p.PaymentId DESC", ("@k", id));
            _pay.Enabled = status == "Active" || status == "Defaulted";
            _default.Enabled = status == "Active";
            _receipt.Enabled = _payments.Rows.Count > 0;
        });
    }

    private void AddPayment()
    {
        var id = Selected;
        if (id == null) return;
        var k = Db.Row("SELECT TotalPayable - PaidAmount AS Remaining FROM InstallmentContracts WHERE ContractId = @k", ("@k", id));
        var remaining = Conv.Dec(k["Remaining"]);
        var overdue = Db.Dec($"SELECT IFNULL(SUM(s.Amount - s.PaidAmount), 0) FROM InstallmentSchedule s WHERE s.ContractId = @k AND {OverdueCond}", ("@k", id));
        var next = Db.Dec("SELECT IFNULL((SELECT Amount - PaidAmount FROM InstallmentSchedule WHERE ContractId = @k AND PaidAmount < Amount - 0.001 ORDER BY InstallmentNo LIMIT 1), 0)", ("@k", id));
        var suggested = Math.Min(remaining, overdue > 0 ? overdue : next);
        using var d = new CollectDialog("Installment Payment", $"Remaining: Rs. {Ui.Money(remaining)}",
            overdue > 0 ? $"Overdue now: Rs. {Ui.Money(overdue)}" : $"Next installment: Rs. {Ui.Money(next)}", suggested, remaining);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (Ui.Try(() => Pay(id, d.Amount, d.Method, d.Reference)))
        {
            if (Ui.Confirm("Payment saved. Print the receipt?")) PrintLastReceipt();
            var keep = id;
            LoadData();
            SelectContract(keep);
        }
    }

    /// <summary>Records a payment and applies it to the oldest unpaid installments first.</summary>
    public static void Pay(string contractId, decimal amount, string method, string reference)
    {
        Db.Transaction(tx =>
        {
            var remaining = tx.Dec("SELECT TotalPayable - PaidAmount FROM InstallmentContracts WHERE ContractId = @k", ("@k", contractId));
            if (amount > remaining + 0.001m) throw new BusinessException($"Amount is more than the remaining Rs. {Ui.Money(remaining)}.");
            tx.Execute("INSERT INTO InstallmentPayments (ContractId, Amount, Method, Reference, UserId) VALUES (@k, @a, @m, @r, @u)",
                ("@k", contractId), ("@a", amount), ("@m", method), ("@r", Conv.DbNullIfEmpty(reference)), ("@u", Session.User.UserId));
            var left = amount;
            foreach (DataRow s in tx.Query("SELECT Id, Amount - PaidAmount AS Due FROM InstallmentSchedule WHERE ContractId = @k AND PaidAmount < Amount - 0.001 ORDER BY InstallmentNo",
                         ("@k", contractId)).Rows)
            {
                if (left <= 0) break;
                var pay = Math.Min(left, Conv.Dec(s["Due"]));
                tx.Execute(@"UPDATE InstallmentSchedule SET PaidAmount = ROUND(PaidAmount + @p, 2),
                               PaidDate = CASE WHEN ROUND(PaidAmount + @p, 2) >= Amount - 0.001 THEN datetime('now', 'localtime') ELSE PaidDate END
                             WHERE Id = @id", ("@p", pay), ("@id", s["Id"]));
                left -= pay;
            }
            tx.Execute(@"UPDATE InstallmentContracts SET PaidAmount = ROUND(PaidAmount + @a, 2),
                           Status = CASE WHEN ROUND(PaidAmount + @a, 2) >= TotalPayable - 0.01 THEN 'Completed' ELSE 'Active' END
                         WHERE ContractId = @k", ("@a", amount), ("@k", contractId));
        });
    }

    private void SelectContract(string id)
    {
        foreach (DataGridViewRow row in _contracts.Rows)
            if (Conv.Str(row.Cells["Contract"].Value) == id) { _contracts.CurrentCell = row.Cells[0]; break; }
    }

    private void MarkDefaulted()
    {
        var id = Selected;
        if (id == null || !Ui.Confirm($"Mark {id} as DEFAULTED (customer stopped paying)?")) return;
        if (Ui.Try(() => Db.Execute("UPDATE InstallmentContracts SET Status = 'Defaulted' WHERE ContractId = @k", ("@k", id)))) LoadData();
    }

    private void PrintLastReceipt()
    {
        var id = Selected;
        if (id == null) return;
        Ui.Try(() =>
        {
            var k = Db.Row(@"SELECT k.*, c.CustomerName, c.PhoneNumber FROM InstallmentContracts k JOIN Customers c ON c.CustomerId = k.CustomerId WHERE k.ContractId = @k", ("@k", id));
            var p = Db.Row("SELECT * FROM InstallmentPayments WHERE ContractId = @k ORDER BY PaymentId DESC LIMIT 1", ("@k", id))
                    ?? throw new BusinessException("No payments yet.");
            var next = Db.Row("SELECT DueDate, Amount - PaidAmount AS Due FROM InstallmentSchedule WHERE ContractId = @k AND PaidAmount < Amount - 0.001 ORDER BY InstallmentNo LIMIT 1", ("@k", id));
            var b = new ReceiptBuilder();
            b.ShopHeader("INSTALLMENT PAYMENT RECEIPT");
            b.Row("Contract: " + id, Conv.Date(p["PaymentDate"])?.ToString("dd/MM/yyyy hh:mm tt"));
            b.Row("Invoice: " + Conv.Str(k["InvoiceNumber"]));
            b.Row("Customer: " + Conv.Str(k["CustomerName"]), Conv.Str(k["PhoneNumber"]));
            b.Sep();
            b.Row("Amount received (" + Conv.Str(p["Method"]) + ")", "Rs. " + Ui.Money(Conv.Dec(p["Amount"])), b.Big);
            b.Row("Total paid", Ui.Money(Conv.Dec(k["PaidAmount"])));
            b.Row("Remaining", Ui.Money(Conv.Dec(k["TotalPayable"]) - Conv.Dec(k["PaidAmount"])), b.Bold);
            if (next != null) b.Row("Next due " + Conv.Date(next["DueDate"])?.ToString("dd/MM/yyyy"), Ui.Money(Conv.Dec(next["Due"])));
            else b.Center("PLAN FULLY PAID - THANK YOU!", b.Bold);
            b.Sep().Center("Thank you!").Center(" ");
            ReceiptBuilder.Output(b.Build("Installment " + id), true);
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
