using System.Drawing.Drawing2D;

namespace PhonePOS.Forms;

/// <summary>Main window: modern white side menu (role based), top bar and the content area.</summary>
public class MainForm : Form
{
    private sealed class NavItem
    {
        public string Key, Text, Section, Icon;
        public Func<Form> Create;
        public bool KeepAlive;   // POS keeps its cart when switching screens
        public NavButton Button;
    }

    private readonly Panel _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly FlowLayoutPanel _menu;
    private readonly Label _pageTitle = new Label { AutoSize = true, Font = Theme.F(14f, FontStyle.Bold), ForeColor = Theme.Text, UseMnemonic = false };
    private readonly Label _pageSection = new Label { AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, UseMnemonic = false };
    private readonly Label _clock = new Label { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body, Margin = new Padding(10, 20, 14, 0) };
    private readonly Timer _timer = new Timer { Interval = 1000 };
    private readonly BellButton _bell = new BellButton();
    private readonly ContextMenuStrip _alertMenu = new ContextMenuStrip { Font = Theme.Body, ShowImageMargin = false };
    private List<(string Text, Action Open)> _alerts = new List<(string, Action)>();
    private int _tick;
    private readonly List<NavItem> _items = new List<NavItem>();
    private readonly Dictionary<string, Form> _alive = new Dictionary<string, Form>();
    private Form _current;
    private NavItem _active;
    private string _section = "";

    public bool LogoutRequested { get; private set; }

    public MainForm()
    {
        Text = $"{AppConfig.Settings.ShopName} - POS System";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1200, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        Font = Theme.Body;
        KeyPreview = true;

        // ---------- side menu ----------
        var side = new Panel { Dock = DockStyle.Left, Width = 244, BackColor = Theme.SidebarBack };
        side.Paint += (s, e) => { using var pen = new Pen(Theme.Border); e.Graphics.DrawLine(pen, side.Width - 1, 0, side.Width - 1, side.Height); };
        var logo = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Theme.SidebarBack };
        logo.Paint += PaintLogo;
        _menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Theme.SidebarBack, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(0, 4, 0, 12)
        };
        side.Controls.Add(_menu);
        side.Controls.Add(logo);

        Section("MAIN");
        Nav("dashboard", "Dashboard", "dashboard", () => new DashboardForm(this), adminOnly: true);
        Nav("pos", "POS / Sales  (F1)", "cart", () => new SalesForm(), keepAlive: true);
        Nav("history", "Sales History", "receipt", () => new SalesHistoryForm(), adminOnly: true);
        Nav("repairs", "Repairs & Service", "wrench", () => new RepairsForm());
        Nav("installments", "Installments", "calendar", () => new InstallmentsForm());
        Nav("warranty", "IMEI / Warranty Check", "shield", () => new WarrantyCheckForm());
        Nav("stock", "Stock Search", "search", () => new StockSearchForm());
        Nav("customers", "Customers", "user", () => new CustomerManagementForm());
        Section("INVENTORY", true);
        Nav("products", "Products", "box", () => new ProductManagementForm(), adminOnly: true);
        Nav("grn", "GRN (Receive Stock)", "inbox", () => new GRNForm(), adminOnly: true);
        Nav("returns", "Purchase Returns", "return", () => new PurchaseReturnForm(), adminOnly: true);
        Nav("suppliers", "Suppliers", "truck", () => new SupplierManagementForm(), adminOnly: true);
        Section("REPORTS", true);
        Nav("rep_sales", "Sales Reports", "chart", () => new SalesReportForm(), adminOnly: true);
        Nav("rep_purchase", "Purchase Reports", "clipboard", () => new PurchaseReportForm(), adminOnly: true);
        Nav("rep_profit", "Profit Reports", "trend", () => new ProfitReportForm(), adminOnly: true);
        Nav("rep_best", "Best Selling Products", "star", () => new BestSellingProductsForm(), adminOnly: true);
        Nav("rep_slow", "Stock & Slow Moving", "clock", () => new SlowMovingProductsForm(), adminOnly: true);
        Nav("rep_ri", "Repair & Installment Rpt", "calendar", () => new RepairsInstallmentsReportForm(), adminOnly: true);
        Nav("rep_export", "Report Export Center", "download", () => new ReportExportForm(), adminOnly: true);
        Section("ADMIN", true);
        Nav("expenses", "Expenses", "wallet", () => new ExpenseForm(), adminOnly: true);
        Nav("users", "User Management", "users", () => new UserManagementForm(), adminOnly: true);
        Nav("settings", "Shop Settings", "gear", () => new ShopSettingsForm(), adminOnly: true);

        // ---------- top bar ----------
        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 64, BackColor = Theme.HeaderBack, ColumnCount = 6, Padding = new Padding(22, 0, 14, 0) };
        top.Paint += (s, e) => { using var pen = new Pen(Theme.Border); e.Graphics.DrawLine(pen, 0, top.Height - 1, top.Width, top.Height - 1); };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 10, 0, 0), BackColor = Theme.HeaderBack };
        _pageSection.Margin = new Padding(1, 0, 0, 0);
        _pageTitle.Margin = new Padding(0);
        titles.Controls.Add(_pageSection);
        titles.Controls.Add(_pageTitle);
        top.Controls.Add(titles, 0, 0);
        top.Controls.Add(_clock, 1, 0);
        _bell.Margin = new Padding(0, 12, 8, 0);
        _bell.Click += (s, e) => ShowAlerts();
        top.Controls.Add(_bell, 2, 0);
        var avatar = new Avatar { Text = Session.User.FullName, Margin = new Padding(6, 14, 6, 0) };
        top.Controls.Add(avatar, 3, 0);
        var who = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 13, 14, 0), BackColor = Theme.HeaderBack };
        who.Controls.Add(new Label { Text = Session.User.FullName, AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Text, Margin = new Padding(0), UseMnemonic = false });
        who.Controls.Add(new Label { Text = Session.User.Role, AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = new Padding(1, 0, 0, 0) });
        top.Controls.Add(who, 4, 0);
        var logout = Ui.Outline("Logout", Theme.Accent, (s, e) => Logout(), 92, 34);
        logout.Margin = new Padding(0, 15, 0, 0);
        top.Controls.Add(logout, 5, 0);

        // docking order: fill first, then top, then left (so the side menu runs full height)
        Controls.Add(_content);
        Controls.Add(top);
        Controls.Add(side);

        _timer.Tick += (s, e) =>
        {
            _clock.Text = DateTime.Now.ToString("ddd, dd MMM yyyy   hh:mm:ss tt");
            if (++_tick % 60 == 0) RefreshAlerts();
        };
        _timer.Start();
        _clock.Text = DateTime.Now.ToString("ddd, dd MMM yyyy   hh:mm:ss tt");

        Load += (s, e) => { ShowModule(Session.IsAdmin ? "dashboard" : "pos"); RefreshAlerts(); };
    }

    private void PaintLogo(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int textX = 72;
        if (Branding.Logo != null)
        {
            Branding.DrawFit(g, Branding.Logo, new RectangleF(14, 16, 74, 46));
            textX = 96;
        }
        else
        {
            var box = new RectangleF(20, 18, 42, 42);
            using (var path = Shapes.Round(box, 10))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, path);
            Icons.Draw(g, "phone", new RectangleF(box.X + 8, box.Y + 7, 26, 28), Color.White, 2.2f);
        }
        using var f1 = Theme.F(12f, FontStyle.Bold);
        using var f2 = Theme.F(8.5f);
        TextRenderer.DrawText(g, AppConfig.Settings.ShopName, f1, new Rectangle(textX, 19, 240 - textX, 22), Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, "Mobile Shop POS", f2, new Rectangle(textX, 41, 240 - textX, 18), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void Section(string title, bool adminOnly = false)
    {
        if (adminOnly && !Session.IsAdmin) return;
        _section = title;
        _menu.Controls.Add(new Label
        {
            Text = title, ForeColor = Color.FromArgb(156, 163, 175), Font = Theme.F(8f, FontStyle.Bold),
            AutoSize = false, Width = 190, Height = 28, TextAlign = ContentAlignment.BottomLeft, Margin = new Padding(24, 8, 0, 2)
        });
    }

    private void Nav(string key, string text, string icon, Func<Form> create, bool adminOnly = false, bool keepAlive = false)
    {
        if (adminOnly && !Session.IsAdmin) return;
        var item = new NavItem { Key = key, Text = text, Icon = icon, Section = _section, Create = create, KeepAlive = keepAlive };
        var b = new NavButton(text, icon) { Width = 206, Margin = new Padding(12, 1, 6, 1) };
        b.Click += (s, e) => ShowModule(key);
        item.Button = b;
        _items.Add(item);
        _menu.Controls.Add(b);
    }

    /// <summary>Opens a screen inside the main window (used by the menu and dashboard quick actions).</summary>
    public void ShowModule(string key)
    {
        var item = _items.FirstOrDefault(i => i.Key == key);
        if (item == null) return;
        Form form = null;
        if (!Ui.Try(() =>
        {
            if (item.KeepAlive && _alive.TryGetValue(key, out var existing)) form = existing;
            else form = item.Create();
        })) return;
        ShowForm(form, item);
    }

    /// <summary>Opens a custom form instance in the content area (e.g. Stock Search filtered to Low Stock).</summary>
    public void ShowForm(Form form, string highlightKey) => ShowForm(form, _items.FirstOrDefault(i => i.Key == highlightKey));

    private void ShowForm(Form form, NavItem item)
    {
        if (_current != null && _current != form)
        {
            if (_alive.ContainsValue(_current)) _current.Hide();
            else { _current.Close(); _current.Dispose(); }
        }
        form.TopLevel = false;
        form.FormBorderStyle = FormBorderStyle.None;
        form.Dock = DockStyle.Fill;
        if (!_content.Controls.Contains(form)) _content.Controls.Add(form);
        if (item != null && item.KeepAlive) _alive[item.Key] = form;
        form.Show();
        form.BringToFront();
        _current = form;

        _active?.Button?.SetActive(false);
        _active = item;
        item?.Button?.SetActive(true);
        _pageTitle.Text = item == null ? form.Text : item.Text.Replace("  (F1)", "");
        _pageSection.Text = item == null ? "" : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(item.Section.ToLower());
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // F1 opens the POS screen from anywhere (inside POS, F1 = New Sale)
        if (keyData == Keys.F1 && !(_current is SalesForm)) { ShowModule("pos"); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Counts things that need attention (low stock, overdue installments, late / ready repair jobs).</summary>
    public void RefreshAlerts()
    {
        try
        {
            var list = new List<(string, Action)>();
            var st = Db.Row(@"SELECT SUM(CurrentStock > 0 AND CurrentStock <= MinimumStock) AS Low, SUM(CurrentStock <= 0) AS OutOf
                              FROM Products WHERE IsActive = 1");
            int low = Conv.Int(st["Low"]), outOf = Conv.Int(st["OutOf"]);
            if (outOf > 0) list.Add(($"{outOf} product(s) OUT OF STOCK", () => ShowForm(new StockSearchForm("Out"), "stock")));
            if (low > 0) list.Add(($"{low} product(s) low on stock", () => ShowForm(new StockSearchForm("Low"), "stock")));
            var overdue = Db.Int(@"SELECT COUNT(DISTINCT s.ContractId) FROM InstallmentSchedule s JOIN InstallmentContracts k ON k.ContractId = s.ContractId
                                   WHERE k.Status = 'Active' AND s.PaidAmount < s.Amount - 0.001 AND s.DueDate < date('now', 'localtime')");
            if (overdue > 0) list.Add(($"{overdue} installment plan(s) overdue", () => ShowModule("installments")));
            var dueToday = Db.Int(@"SELECT COUNT(*) FROM InstallmentSchedule s JOIN InstallmentContracts k ON k.ContractId = s.ContractId
                                    WHERE k.Status = 'Active' AND s.PaidAmount < s.Amount - 0.001 AND date(s.DueDate) = date('now', 'localtime')");
            if (dueToday > 0) list.Add(($"{dueToday} installment(s) due today", () => ShowModule("installments")));
            var late = Db.Int("SELECT COUNT(*) FROM Repairs WHERE Status IN ('Pending', 'In Progress') AND ExpectedDate < date('now', 'localtime')");
            if (late > 0) list.Add(($"{late} repair job(s) late", () => ShowModule("repairs")));
            var ready = Db.Int("SELECT COUNT(*) FROM Repairs WHERE Status = 'Completed'");
            if (ready > 0) list.Add(($"{ready} repaired phone(s) ready to deliver", () => ShowModule("repairs")));
            _alerts = list;
            _bell.SetCount(low + outOf + overdue + dueToday + late + ready);
        }
        catch { /* alerts must never interrupt work */ }
    }

    private void ShowAlerts()
    {
        RefreshAlerts();
        _alertMenu.Items.Clear();
        if (_alerts.Count == 0) _alertMenu.Items.Add(new ToolStripMenuItem("No alerts - all good") { Enabled = false });
        foreach (var (text, open) in _alerts)
        {
            var item = new ToolStripMenuItem(text) { Padding = new Padding(4, 6, 4, 6) };
            item.Click += (s, e) => open();
            _alertMenu.Items.Add(item);
        }
        _alertMenu.Show(_bell, new Point(_bell.Width - _alertMenu.PreferredSize.Width, _bell.Height));
    }

    private bool PosHasItems() => _alive.TryGetValue("pos", out var f) && f is SalesForm s && s.HasItems;

    private void Logout()
    {
        if (PosHasItems() && !Ui.Confirm("There are items in the current sale. Logout anyway? (Use Hold Bill to keep them.)")) return;
        if (!Ui.Confirm("Do you want to logout?")) return;
        LogoutRequested = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!LogoutRequested && e.CloseReason == CloseReason.UserClosing)
        {
            if (PosHasItems() && !Ui.Confirm("There are items in the current sale. Exit anyway?")) { e.Cancel = true; return; }
            if (!Ui.Confirm("Exit PhonePOS?")) { e.Cancel = true; return; }
        }
        _timer.Stop();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
