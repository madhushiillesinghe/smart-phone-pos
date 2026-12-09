namespace PhonePOS.Forms;

/// <summary>Shop details and logo printed on invoices + printer and credit options.</summary>
public class ShopSettingsForm : Form
{
    private readonly TextBox _name = Ui.Txt();
    private readonly TextBox _address = Ui.Txt(false, 250);
    private readonly TextBox _phone = Ui.Txt();
    private readonly TextBox _footer = Ui.Txt(false, 250);
    private readonly ComboBox _printer = Ui.Combo(true);
    private readonly ComboBox _paper = Ui.Combo();
    private readonly CheckBox _autoPrint = new CheckBox { Text = "Print invoice automatically after every sale", AutoSize = true };
    private readonly CheckBox _creditApproval = new CheckBox { Text = "Cashier credit sales always need Admin approval", AutoSize = true };
    private readonly TextBox _softwareBy = Ui.Txt(false, 150);
    private readonly CheckBox _showLogo = new CheckBox { Text = "Print the logo at the top of receipts", AutoSize = true };
    private readonly CheckBox _showBarcode = new CheckBox { Text = "Print the invoice number as a barcode", AutoSize = true };
    private readonly Panel _logoPreview = new Panel { Width = 190, Height = 84, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3) };

    public ShopSettingsForm()
    {
        Ui.StyleForm(this, "Shop Settings", 900, 720);
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        root.Controls.Add(Ui.Header("Shop Settings", "These details are printed on the invoice"), 0, 0);
        var f = new FieldLayout(1, 160);
        f.Add("Shop Name", _name, true);
        f.Add("Address", _address);
        f.Add("Phone", _phone);
        f.Add("Shop Logo", Ui.Flow(_logoPreview,
            Ui.Btn("Change Logo...", Theme.Accent, (s, e) => ChangeLogo(), 130, 32),
            Ui.Outline("Use Default (AB)", Theme.Neutral, (s, e) => DefaultLogo(), 140, 32)));
        f.Add("Invoice Footer", _footer);
        f.Add("Software by (last line)", _softwareBy);
        f.Add("", _showLogo);
        f.Add("", _showBarcode);
        f.Add("Receipt Printer", _printer);
        f.Add("Paper Width", _paper);
        f.Add("", _autoPrint);
        f.Add("", _creditApproval);
        var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, BackColor = Theme.Surface };
        wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        wrap.Controls.Add(f);
        wrap.Controls.Add(Ui.Flow(Ui.Btn("Save Settings", Theme.Success, (s, e) => SaveSettings(), 140),
                                  Ui.Btn("Database & Backup", Theme.Neutral, (s, e) =>
                                  {
                                      using var d = new DatabaseSettingsForm();
                                      if (d.ShowDialog(this) == DialogResult.OK && d.RestartNeeded) { Application.Restart(); Environment.Exit(0); }
                                  }, 160)));
        root.Controls.Add(Ui.Card(wrap), 0, 1);

        _paper.Items.AddRange(new object[] { "58 mm", "80 mm" });
        _printer.Items.Add("(Default printer)");
        try { foreach (string p in System.Drawing.Printing.PrinterSettings.InstalledPrinters) _printer.Items.Add(p); } catch { }

        var st = AppConfig.Settings;
        _name.Text = st.ShopName;
        _address.Text = st.ShopAddress;
        _phone.Text = st.ShopPhone;
        _footer.Text = st.ReceiptFooter;
        _softwareBy.Text = st.SoftwareBy;
        _showLogo.Checked = st.ReceiptShowLogo;
        _showBarcode.Checked = st.ReceiptShowBarcode;
        _logoPreview.Paint += (s, e) => Branding.DrawFit(e.Graphics, Branding.Logo, new RectangleF(6, 6, _logoPreview.Width - 14, _logoPreview.Height - 14));
        _printer.Text = string.IsNullOrEmpty(st.ReceiptPrinterName) ? "(Default printer)" : st.ReceiptPrinterName;
        _paper.SelectedIndex = st.ReceiptPaperWidthMm <= 58 ? 0 : 1;
        _autoPrint.Checked = st.AutoPrintInvoice;
        _creditApproval.Checked = st.CreditRequiresAdminApproval;
    }

    private void SaveSettings()
    {
        if (_name.Text.Trim().Length == 0) { Ui.Warn("Shop Name is required."); return; }
        var st = AppConfig.Settings;
        st.ShopName = _name.Text.Trim();
        st.ShopAddress = _address.Text.Trim();
        st.ShopPhone = _phone.Text.Trim();
        st.ReceiptFooter = _footer.Text.Trim();
        st.SoftwareBy = _softwareBy.Text.Trim();
        st.ReceiptShowLogo = _showLogo.Checked;
        st.ReceiptShowBarcode = _showBarcode.Checked;
        st.ReceiptPrinterName = _printer.Text == "(Default printer)" ? "" : _printer.Text.Trim();
        st.ReceiptPaperWidthMm = _paper.SelectedIndex == 0 ? 58 : 80;
        st.AutoPrintInvoice = _autoPrint.Checked;
        st.CreditRequiresAdminApproval = _creditApproval.Checked;
        if (Ui.Try(AppConfig.Save)) Ui.Info("Settings saved. The new shop name / logo shows on the next login.");
    }

    private void ChangeLogo()
    {
        using var d = new OpenFileDialog { Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp", Title = "Choose the shop logo" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (Ui.Try(() => Branding.SetCustomLogo(d.FileName)))
        {
            _logoPreview.Invalidate();
            Ui.Info("Logo changed. It shows on the login screen, the side menu and the receipts (PNG with a transparent background looks best).");
        }
    }

    private void DefaultLogo()
    {
        if (!Branding.HasCustomLogo) { Ui.Info("The default AB logo is already in use."); return; }
        if (Ui.Try(Branding.RemoveCustomLogo)) _logoPreview.Invalidate();
    }
}
