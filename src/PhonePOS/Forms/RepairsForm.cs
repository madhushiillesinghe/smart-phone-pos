namespace PhonePOS.Forms;

/// <summary>
/// Phone repairs (from phone-pos "Repairs"). Typing the IMEI shows whether the phone was bought here and is under warranty.
/// Pending -> In Progress -> Completed -> Delivered (balance collected), or Cancelled.
/// </summary>
public class RepairsForm : MasterFormBase
{
    private readonly TextBox _id = Ui.Txt(true);
    private readonly TextBox _created = Ui.Txt(true);
    private readonly TextBox _status = Ui.Txt(true);
    private readonly ComboBox _customer = Ui.Combo(true);
    private readonly TextBox _phone = Ui.Txt(true);
    private readonly TextBox _device = Ui.Txt(false, 100);
    private readonly TextBox _imei = Ui.Txt(false, 20);
    private readonly TextBox _accessories = Ui.Txt(false, 200);
    private readonly Label _warrantyInfo = Ui.Lbl("", Theme.BodyBold, Theme.Muted);
    private readonly ComboBox _technician = Ui.Combo();
    private readonly TextBox _problem = Ui.Txt(false, 500);
    private readonly TextBox _condition = Ui.Txt(false, 250);
    private readonly DateTimePicker _expected = Ui.Date();
    private readonly TextBox _estimate = Ui.MoneyBox();
    private readonly TextBox _advance = Ui.MoneyBox();
    private readonly TextBox _actual = Ui.MoneyBox();
    private readonly TextBox _notes = Ui.Txt(false, 250);
    private readonly Label _money = Ui.Lbl("", Theme.BodyBold, Theme.Primary);
    private readonly ComboBox _filter = Ui.Combo();
    private readonly Label _counts = Ui.Lbl("", Theme.BodyBold, Theme.Muted);
    private readonly Button _start, _complete, _deliver, _ticket;

    public RepairsForm() : base("Repairs & Service Jobs", "Phone repair job cards - device, IMEI, fault, technician, advance and balance payments", 3,
        "Search job no / customer / phone / device / IMEI")
    {
        _problem.Multiline = true; _problem.Height = 54; _problem.ScrollBars = ScrollBars.Vertical;
        _imei.CharacterCasing = CharacterCasing.Upper;
        _warrantyInfo.MaximumSize = new Size(700, 0);
        _expected.Anchor = AnchorStyles.Left;
        Fields.Add("Job No", _id, true);
        Fields.Add("Received", _created);
        Fields.Add("Status", _status);
        Fields.Add("Customer", Ui.WithButton(_customer, Ui.SmallPlus((s, e) => NewCustomer())), true, 2);
        Fields.Add("Phone", _phone);
        Fields.Add("IMEI / Serial", _imei);
        Fields.Add("Device / Model", _device, true);
        Fields.Add("Technician", _technician);
        Fields.Add("Warranty", _warrantyInfo, false, 3);
        Fields.Add("Fault / Problem", _problem, true, 3);
        Fields.Add("Condition", _condition, false, 2);
        Fields.Add("Accessories Recv.", _accessories);
        Fields.Add("Expected Date", _expected);
        Fields.Add("Cost Estimate", _estimate);
        Fields.Add("Advance Paid", _advance);
        Fields.Add("Actual Cost", _actual);
        Fields.Add("Notes", _notes, false, 2);
        Fields.Add("", _money);

        _start = AddButton("Start Work", Theme.Purple, (s, e) => ChangeStatus("In Progress"), 110);
        _complete = AddButton("Mark Completed", Theme.Teal, (s, e) => Complete(), 135);
        _deliver = AddButton("Deliver & Collect", Theme.Success, (s, e) => Deliver(), 145);
        _ticket = AddButton("Print Job Ticket", Theme.Neutral, (s, e) => PrintTicket(true), 140);

        _filter.Items.AddRange(new object[] { "Open jobs", "All", "Pending", "In Progress", "Completed", "Delivered", "Cancelled" });
        _filter.SelectedIndex = 0;
        _filter.Width = 130; _filter.Anchor = AnchorStyles.Left;
        SearchBar.Controls.Add(Ui.Lbl("Status:", Theme.BodyBold));
        SearchBar.Controls.Add(_filter);
        SearchBar.Controls.Add(_counts);
        _filter.SelectedIndexChanged += (s, e) => RefreshGrid();
        _customer.SelectedIndexChanged += (s, e) => ShowPhone();
        foreach (var t in new[] { _estimate, _actual }) t.TextChanged += (s, e) => ShowMoney();
        _imei.Leave += (s, e) => CheckWarranty(true);
    }

    protected override string KeyColumn => "Job No";

    protected override void InitData()
    {
        LoadCustomers(null);
        var users = Db.Query("SELECT UserId, FullName FROM Users WHERE IsActive = 1 ORDER BY FullName");
        var none = users.NewRow(); none["UserId"] = ""; none["FullName"] = "(not assigned)"; users.Rows.InsertAt(none, 0);
        Ui.Bind(_technician, users, "UserId", "FullName", "");
    }

    private void LoadCustomers(string select)
    {
        var dt = Repo.Customers();
        foreach (var r in dt.Rows.Cast<DataRow>().Where(r => Conv.Str(r["CustomerId"]) == Constants.WalkInCustomerId).ToList()) dt.Rows.Remove(r);
        Ui.Bind(_customer, dt, "CustomerId", "Display", select);
    }

    private void NewCustomer()
    {
        using var f = new CustomerManagementForm { StartPosition = FormStartPosition.CenterParent };
        f.ShowDialog(this);
        Ui.Try(() => LoadCustomers(f.LastSavedId ?? _customer.SelectedValue as string));
    }

    private void ShowPhone()
    {
        if (_customer.SelectedValue is string id)
            _phone.Text = Conv.Str(Ui.TryGet(() => Db.Scalar("SELECT PhoneNumber FROM Customers WHERE CustomerId = @c", ("@c", id))));
        else _phone.Clear();
    }

    private decimal PaidSoFar => IsEditing ? Db.Dec("SELECT AdvancePayment + BalancePaid FROM Repairs WHERE RepairId = @r", ("@r", EditingId)) : Validators.Money(_advance.Text);

    private void ShowMoney()
    {
        var cost = Validators.Money(_actual.Text);
        if (cost == 0) cost = Validators.Money(_estimate.Text);
        var paid = Ui.TryGet(() => PaidSoFar);
        _money.Text = $"Paid Rs. {Ui.Money(paid)}   •   Balance Rs. {Ui.Money(Math.Max(0, cost - paid))}";
    }

    protected override DataTable LoadData(string search)
    {
        var filter = _filter.SelectedIndex <= 0 ? "Open" : _filter.SelectedItem.ToString();
        var dt = Db.Query(@"
            SELECT r.RepairId AS [Job No], r.CreatedAt AS [Received], c.CustomerName AS Customer, c.PhoneNumber AS Phone,
                   r.Device, IFNULL(r.Imei, '') AS IMEI, r.Problem AS [Fault / Problem],
                   IFNULL(u.FullName, '') AS Technician, r.CostEstimate AS Estimate, r.ActualCost AS [Actual Cost],
                   r.AdvancePayment + r.BalancePaid AS Paid,
                   CASE WHEN r.Status = 'Cancelled' THEN 0
                        ELSE MAX((CASE WHEN r.ActualCost > 0 THEN r.ActualCost ELSE r.CostEstimate END) - r.AdvancePayment - r.BalancePaid, 0) END AS Balance,
                   r.ExpectedDate AS [Expected], r.Status
            FROM Repairs r
            JOIN Customers c ON c.CustomerId = r.CustomerId
            LEFT JOIN Users u ON u.UserId = r.TechnicianId
            WHERE (@f = 'All' OR (@f = 'Open' AND r.Status IN ('Pending', 'In Progress', 'Completed')) OR r.Status = @f)
              AND (@s = '' OR r.RepairId LIKE @l ESCAPE '\' OR c.CustomerName LIKE @l ESCAPE '\' OR c.PhoneNumber LIKE @l ESCAPE '\'
                   OR r.Device LIKE @l ESCAPE '\' OR r.Imei LIKE @l ESCAPE '\')
            ORDER BY r.CreatedAt DESC
            LIMIT 2000", ("@f", filter), ("@s", search), ("@l", "%" + Repo.EscapeLike(search) + "%"));
        var counts = Db.Row(@"SELECT SUM(Status = 'Pending') AS P, SUM(Status = 'In Progress') AS I, SUM(Status = 'Completed') AS C,
                                     SUM(Status IN ('Pending', 'In Progress') AND ExpectedDate < date('now', 'localtime')) AS O FROM Repairs");
        _counts.Text = counts == null ? "" :
            $"   Pending {Conv.Int(counts["P"])}  •  In progress {Conv.Int(counts["I"])}  •  Ready to deliver {Conv.Int(counts["C"])}  •  Late {Conv.Int(counts["O"])}";
        return dt;
    }

    protected override void OnGridLoaded()
    {
        foreach (DataGridViewRow row in Grid.Rows)
        {
            var status = Conv.Str(row.Cells["Status"].Value);
            var exp = row.Cells["Expected"].Value as DateTime?;
            if (status == "Completed") row.DefaultCellStyle.BackColor = Color.FromArgb(220, 252, 231);
            else if ((status == "Pending" || status == "In Progress") && exp.HasValue && exp.Value.Date < DateTime.Today)
                row.DefaultCellStyle.BackColor = Theme.OutStockBack;
            else if (status == "Cancelled") row.DefaultCellStyle.ForeColor = Theme.Muted;
        }
    }

    protected override void ClearFields()
    {
        _id.Text = IdGenerator.Repair();
        _created.Text = DateTime.Now.ToString("dd/MM/yyyy hh:mm tt");
        _status.Text = "Pending";
        _customer.SelectedIndex = -1; _customer.Text = "";
        _phone.Clear(); _device.Clear(); _imei.Clear(); _accessories.Clear(); _problem.Clear(); _condition.Clear(); _notes.Clear();
        _warrantyInfo.Text = "Type the IMEI to check if the phone was bought here / is under warranty.";
        _warrantyInfo.ForeColor = Theme.Muted;
        _technician.SelectedValue = "";
        _expected.Value = DateTime.Today.AddDays(1);
        _estimate.Text = ""; _advance.Text = ""; _actual.Text = "";
        _advance.ReadOnly = false;
        _actual.ReadOnly = true;
        UpdateButtons("");
        ShowMoney();
    }

    private void UpdateButtons(string status)
    {
        _start.Enabled = status == "Pending";
        _complete.Enabled = status == "Pending" || status == "In Progress";
        _deliver.Enabled = status == "Completed";
        _ticket.Enabled = status.Length > 0;
    }

    protected override void LoadRecord(string id)
    {
        var r = Db.Row("SELECT * FROM Repairs WHERE RepairId = @id", ("@id", id));
        if (r == null) return;
        _id.Text = id;
        _created.Text = Conv.Date(r["CreatedAt"])?.ToString("dd/MM/yyyy hh:mm tt");
        _status.Text = Conv.Str(r["Status"]);
        if (_customer.Items.Count > 0) _customer.SelectedValue = Conv.Str(r["CustomerId"]);
        if (_customer.SelectedValue == null) { LoadCustomers(Conv.Str(r["CustomerId"])); }
        ShowPhone();
        _device.Text = Conv.Str(r["Device"]);
        _imei.Text = Conv.Str(r["Imei"]);
        _accessories.Text = Conv.Str(r["Accessories"]);
        CheckWarranty(false);
        _technician.SelectedValue = Conv.Str(r["TechnicianId"]);
        if (_technician.SelectedValue == null) _technician.SelectedValue = "";
        _problem.Text = Conv.Str(r["Problem"]);
        _condition.Text = Conv.Str(r["Condition"]);
        _notes.Text = Conv.Str(r["Notes"]);
        _expected.Value = Conv.Date(r["ExpectedDate"]) ?? DateTime.Today;
        _estimate.Text = Conv.Dec(r["CostEstimate"]).ToString("0.00", CultureInfo.InvariantCulture);
        _advance.Text = Conv.Dec(r["AdvancePayment"]).ToString("0.00", CultureInfo.InvariantCulture);
        _actual.Text = Conv.Dec(r["ActualCost"]) > 0 ? Conv.Dec(r["ActualCost"]).ToString("0.00", CultureInfo.InvariantCulture) : "";
        _advance.ReadOnly = true;   // advance is a recorded payment - not edited later
        var status = Conv.Str(r["Status"]);
        _actual.ReadOnly = status == "Delivered" || status == "Cancelled";
        UpdateButtons(status);
        BeginInvoke(new Action(ShowMoney));
    }

    private bool ValidateInput()
    {
        var v = new ValidationList();
        v.RequiredSelection(_customer, "Customer");
        v.Required(_device, "Device / Model");
        v.Required(_problem, "Fault / Problem");
        var est = Validators.Money(_estimate.Text);
        var adv = Validators.Money(_advance.Text);
        if (!IsEditing && adv > 0 && est > 0 && adv > est) v.Add(_advance, "Advance cannot be more than the cost estimate.");
        return v.Ok;
    }

    private (string, object)[] Params(string id) => new (string, object)[]
    {
        ("@id", id), ("@c", _customer.SelectedValue), ("@b", _device.Text.Trim()), ("@m", Conv.DbNullIfEmpty(_imei.Text.Trim().ToUpperInvariant())),
        ("@acc", Conv.DbNullIfEmpty(_accessories.Text)),
        ("@cond", Conv.DbNullIfEmpty(_condition.Text)), ("@p", _problem.Text.Trim()),
        ("@t", Conv.DbNullIfEmpty(_technician.SelectedValue as string)), ("@e", Validators.Money(_estimate.Text)),
        ("@a", Validators.Money(_actual.Text)), ("@x", _expected.Value.Date), ("@n", Conv.DbNullIfEmpty(_notes.Text)),
        ("@u", Session.User.UserId)
    };

    protected override bool Insert()
    {
        if (!ValidateInput()) return false;
        var advance = Validators.Money(_advance.Text);
        string job = null;
        Db.Transaction(tx =>
        {
            job = IdGenerator.Repair(tx);
            tx.Execute(@"INSERT INTO Repairs (RepairId, CustomerId, Device, Imei, Accessories, Condition, Problem, TechnicianId, CostEstimate,
                             ActualCost, AdvancePayment, ExpectedDate, Status, Notes, UserId)
                         VALUES (@id, @c, @b, @m, @acc, @cond, @p, @t, @e, @a, @adv, @x, 'Pending', @n, @u)",
                Params(job).Concat(new (string, object)[] { ("@adv", advance) }).ToArray());
            if (advance > 0)
                tx.Execute("INSERT INTO RepairPayments (RepairId, PaymentType, Amount, Method, UserId) VALUES (@r, 'Advance', @a, 'Cash', @u)",
                    ("@r", job), ("@a", advance), ("@u", Session.User.UserId));
        });
        if (Ui.Confirm($"Job {job} saved.\n\nPrint the job ticket for the customer?")) Ui.Try(() => RepairPrinter.Print(job, false));
        return true;
    }

    protected override bool UpdateRecord()
    {
        if (!ValidateInput()) return false;
        Db.Execute(@"UPDATE Repairs SET CustomerId = @c, Device = @b, Imei = @m, Accessories = @acc, Condition = @cond, Problem = @p, TechnicianId = @t,
                       CostEstimate = @e, ActualCost = @a, ExpectedDate = @x, Notes = @n WHERE RepairId = @id", Params(EditingId));
        return true;
    }

    /// <summary>Looks the IMEI up in our sales: shows the invoice and warranty status, and fills the device if empty.</summary>
    private void CheckWarranty(bool fillDevice)
    {
        var imei = _imei.Text.Trim();
        if (imei.Length == 0)
        {
            _warrantyInfo.Text = "Type the IMEI to check if the phone was bought here / is under warranty.";
            _warrantyInfo.ForeColor = Theme.Muted;
            return;
        }
        var w = Ui.TryGet(() => WarrantyCheckForm.Lookup(imei));
        if (w == null)
        {
            _warrantyInfo.Text = "Not sold by this shop (no invoice with this IMEI) - normal paid repair.";
            _warrantyInfo.ForeColor = Theme.Muted;
            return;
        }
        _warrantyInfo.Text = w.Summary;
        _warrantyInfo.ForeColor = w.UnderWarranty ? Theme.Success : Theme.Danger;
        if (fillDevice && _device.Text.Trim().Length == 0) _device.Text = w.Product;
        if (fillDevice && !IsEditing && _customer.SelectedValue == null && w.CustomerId != Constants.WalkInCustomerId)
            _customer.SelectedValue = w.CustomerId;
    }

    protected override bool DeleteRecord()
    {
        var paid = Db.Int("SELECT COUNT(*) FROM RepairPayments WHERE RepairId = @r", ("@r", EditingId));
        if (paid > 0)
        {
            Db.Execute("UPDATE Repairs SET Status = 'Cancelled' WHERE RepairId = @r", ("@r", EditingId));
            Ui.Info("This job has payments, so it was marked Cancelled (not deleted). Refund the advance if needed.");
        }
        else
        {
            Db.Execute("DELETE FROM Repairs WHERE RepairId = @r", ("@r", EditingId));
            Ui.Info("Job deleted.");
        }
        return true;
    }

    private void ChangeStatus(string status)
    {
        if (!IsEditing) { Ui.Warn("Select a job from the list first."); return; }
        if (Ui.Try(() => Db.Execute("UPDATE Repairs SET Status = @s WHERE RepairId = @r", ("@s", status), ("@r", EditingId))))
            Reload();
    }

    private void Complete()
    {
        if (!IsEditing) { Ui.Warn("Select a job from the list first."); return; }
        var actual = Validators.Money(_actual.Text);
        if (actual <= 0)
        {
            var est = Validators.Money(_estimate.Text);
            var v = InputDialog.AskMoney(this, "Mark Completed", "Final repair cost (Rs.):", est);
            if (v == null) return;
            actual = v.Value;
        }
        if (Ui.Try(() => Db.Execute(@"UPDATE Repairs SET Status = 'Completed', ActualCost = @a, CompletedAt = datetime('now', 'localtime')
                                      WHERE RepairId = @r", ("@a", actual), ("@r", EditingId))))
        {
            Ui.Info($"Job {EditingId} is ready. Call the customer on {_phone.Text} to collect the phone.");
            Reload();
        }
    }

    private void Deliver()
    {
        if (!IsEditing) { Ui.Warn("Select a job from the list first."); return; }
        var r = Db.Row("SELECT ActualCost, AdvancePayment, BalancePaid FROM Repairs WHERE RepairId = @r", ("@r", EditingId));
        var balance = Math.Max(0, Conv.Dec(r["ActualCost"]) - Conv.Dec(r["AdvancePayment"]) - Conv.Dec(r["BalancePaid"]));
        decimal amount = 0; string method = "Cash";
        if (balance > 0)
        {
            using var d = new CollectDialog("Deliver & Collect", $"Balance due: Rs. {Ui.Money(balance)}",
                $"Repair cost Rs. {Ui.Money(Conv.Dec(r["ActualCost"]))} - advance Rs. {Ui.Money(Conv.Dec(r["AdvancePayment"]))}", balance, balance);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            amount = d.Amount; method = d.Method;
            if (amount < balance && !Ui.Confirm($"Rs. {Ui.Money(balance - amount)} will remain unpaid. Deliver anyway?")) return;
        }
        var job = EditingId;
        var ok = Ui.Try(() => Db.Transaction(tx =>
        {
            if (amount > 0)
            {
                tx.Execute("INSERT INTO RepairPayments (RepairId, PaymentType, Amount, Method, UserId) VALUES (@r, 'Final', @a, @m, @u)",
                    ("@r", job), ("@a", amount), ("@m", method), ("@u", Session.User.UserId));
                tx.Execute("UPDATE Repairs SET BalancePaid = BalancePaid + @a WHERE RepairId = @r", ("@a", amount), ("@r", job));
            }
            tx.Execute("UPDATE Repairs SET Status = 'Delivered', DeliveredAt = datetime('now', 'localtime') WHERE RepairId = @r", ("@r", job));
        }));
        if (!ok) return;
        if (Ui.Confirm($"Job {job} delivered.\n\nPrint the receipt?")) Ui.Try(() => RepairPrinter.Print(job, false));
        Reload();
    }

    private void PrintTicket(bool preview)
    {
        if (!IsEditing) { Ui.Warn("Select a job from the list first."); return; }
        Ui.Try(() => RepairPrinter.Print(EditingId, preview));
    }

    private void Reload()
    {
        var id = EditingId;
        RefreshGrid();
        if (id != null && Ui.Try(() => LoadRecord(id))) SetEditing(id);
    }
}

/// <summary>Repair job ticket (when the phone is received) / delivery receipt.</summary>
public static class RepairPrinter
{
    public static void Print(string repairId, bool preview) => ReceiptBuilder.Output(BuildDocument(repairId), preview);

    public static System.Drawing.Printing.PrintDocument BuildDocument(string repairId)
    {
        var r = Db.Row(@"SELECT r.*, c.CustomerName, c.PhoneNumber, IFNULL(u.FullName, '') AS Technician
                         FROM Repairs r JOIN Customers c ON c.CustomerId = r.CustomerId LEFT JOIN Users u ON u.UserId = r.TechnicianId
                         WHERE r.RepairId = @r", ("@r", repairId)) ?? throw new BusinessException("Job not found.");
        var status = Conv.Str(r["Status"]);
        var delivered = status == "Delivered";
        var b = new ReceiptBuilder();
        b.ShopHeader(delivered ? "REPAIR RECEIPT" : "REPAIR JOB TICKET");
        b.Row("Job No: " + repairId, Conv.Date(r["CreatedAt"])?.ToString("dd/MM/yyyy hh:mm tt"), b.Bold);
        b.Row("Customer: " + Conv.Str(r["CustomerName"]), Conv.Str(r["PhoneNumber"]));
        b.Row("Device: " + Conv.Str(r["Device"]));
        if (Conv.Str(r["Imei"]).Length > 0) b.Row("IMEI: " + Conv.Str(r["Imei"]));
        if (Conv.Str(r["Technician"]).Length > 0) b.Row("Technician: " + Conv.Str(r["Technician"]));
        b.Sep();
        b.Para("Work", Conv.Str(r["Problem"]));
        if (Conv.Str(r["Condition"]).Length > 0) b.Para("Condition", Conv.Str(r["Condition"]));
        if (Conv.Str(r["Accessories"]).Length > 0) b.Para("Accessories received", Conv.Str(r["Accessories"]));
        b.Sep();
        if (Conv.Dec(r["CostEstimate"]) > 0) b.Row("Estimate", Ui.Money(Conv.Dec(r["CostEstimate"])));
        if (Conv.Dec(r["ActualCost"]) > 0) b.Row("Final cost", Ui.Money(Conv.Dec(r["ActualCost"])), b.Bold);
        b.Row("Advance paid", Ui.Money(Conv.Dec(r["AdvancePayment"])));
        if (Conv.Dec(r["BalancePaid"]) > 0) b.Row("Paid on delivery", Ui.Money(Conv.Dec(r["BalancePaid"])));
        var cost = Conv.Dec(r["ActualCost"]) > 0 ? Conv.Dec(r["ActualCost"]) : Conv.Dec(r["CostEstimate"]);
        var bal = Math.Max(0, cost - Conv.Dec(r["AdvancePayment"]) - Conv.Dec(r["BalancePaid"]));
        b.Row(delivered ? "Balance" : "Balance to pay", "Rs. " + Ui.Money(bal), b.Big);
        b.Sep();
        b.Row("Status: " + status, delivered ? Conv.Date(r["DeliveredAt"])?.ToString("dd/MM/yyyy") :
              "Ready by " + Conv.Date(r["ExpectedDate"])?.ToString("dd/MM/yyyy"));
        b.Sep();
        if (!delivered) b.Center("Please back up your data. We are not responsible for data loss.");
        b.Center(delivered ? "Thank you for choosing us!" : "Please bring this ticket when collecting your phone.");
        if (!delivered) b.Center("Phones not collected within 60 days may be disposed of.");
        b.Center(" ");
        return b.Build("Repair " + repairId);
    }
}
