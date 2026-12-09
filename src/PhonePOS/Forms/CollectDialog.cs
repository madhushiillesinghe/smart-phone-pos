namespace PhonePOS.Forms;

/// <summary>Collect a payment: amount + method + reference (repairs, installments).</summary>
public class CollectDialog : Form
{
    private readonly TextBox _amount = Ui.MoneyBox();
    private readonly ComboBox _method = Ui.Combo();
    private readonly TextBox _reference = Ui.Txt(false, 60);
    private readonly decimal _max;

    public decimal Amount { get; private set; }
    public string Method { get; private set; }
    public string Reference { get; private set; }

    public CollectDialog(string title, string heading, string details, decimal suggested, decimal max)
    {
        _max = max;
        Ui.StyleDialog(this, title, 480, 360);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(Ui.Lbl(heading, Theme.H2));
        root.Controls.Add(new Label { Text = details, AutoSize = true, MaximumSize = new Size(420, 0), Font = Theme.Body, ForeColor = Theme.Muted, Margin = new Padding(3, 2, 3, 10), UseMnemonic = false });
        var f = new FieldLayout(1, 110);
        f.Add("Amount (Rs.)", _amount, true);
        f.Add("Method", _method, true);
        f.Add("Reference", _reference);
        root.Controls.Add(f);
        _method.Items.AddRange(new object[] { "Cash", "Card", "QR Pay", "Bank Transfer" });
        _method.SelectedIndex = 0;
        _amount.Text = suggested.ToString("0.00", CultureInfo.InvariantCulture);
        var ok = Ui.Btn("Save Payment", Theme.Success, (s, e) => Accept(), 130);
        var cancel = Ui.Outline("Cancel", Theme.Neutral, (s, e) => DialogResult = DialogResult.Cancel, 90);
        var bar = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        bar.Controls.Add(cancel); bar.Controls.Add(ok);
        root.Controls.Add(bar);
        Controls.Add(root);
        AcceptButton = ok; CancelButton = cancel;
        Shown += (s, e) => { _amount.Focus(); _amount.SelectAll(); };
    }

    private void Accept()
    {
        var a = Validators.Money(_amount.Text);
        if (a <= 0) { Ui.Warn("Enter an amount greater than zero."); return; }
        if (_max > 0 && a > _max) { Ui.Warn($"Amount cannot be more than Rs. {Ui.Money(_max)}."); return; }
        Amount = a;
        Method = _method.Text;
        Reference = _reference.Text.Trim();
        DialogResult = DialogResult.OK;
    }
}
