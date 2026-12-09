using System.Drawing.Printing;

namespace PhonePOS.Forms;

/// <summary>
/// Barcode sticker / price label (from phone-pos "Print Stickers"). One label per page for label printers.
/// Barcode = the product SKU, or for IMEI phones one sticker per phone in stock with its IMEI barcode.
/// </summary>
public class StickerPrintForm : Form
{
    private sealed class StickerData { public string Shop, Name, Sku, Spec, Price, Location; }

    private readonly ComboBox _size = Ui.Combo();
    private readonly NumericUpDown _copies = new NumericUpDown { Minimum = 1, Maximum = 500, Value = 1, Width = 80, Anchor = AnchorStyles.Left, Font = Theme.Body };
    private readonly CheckBox _price = new CheckBox { Text = "Show selling price", Checked = true, AutoSize = true };
    private readonly CheckBox _shop = new CheckBox { Text = "Show shop name", Checked = true, AutoSize = true };
    private readonly ComboBox _codeMode = Ui.Combo();
    private readonly List<string> _imeis = new List<string>();
    private readonly Panel _preview = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(241, 245, 249) };
    private readonly StickerData _data;

    private static readonly (string Name, float W, float H)[] Sizes = { ("50 x 25 mm", 50, 25), ("38 x 25 mm", 38, 25), ("60 x 40 mm", 60, 40), ("40 x 30 mm", 40, 30) };

    public StickerPrintForm(string productId)
    {
        var p = Repo.Product(productId) ?? throw new BusinessException("Product not found.");
        _data = new StickerData
        {
            Shop = AppConfig.Settings.ShopName, Name = Conv.Str(p["ProductName"]), Sku = Conv.Str(p["SKU"]),
            Spec = string.Join("/", new[] { Conv.Str(p["Ram"]), Conv.Str(p["Storage"]) }.Where(x => x.Length > 0)),
            Price = "Rs. " + Ui.Money(Conv.Dec(p["SellingPrice"])), Location = Conv.Str(p["Location"])
        };
        if (Conv.Int(p["TrackImei"]) == 1)
            _imeis.AddRange(Repo.UnitsInStock(productId).Rows.Cast<DataRow>().Select(x => Conv.Str(x["IMEI 1"])));
        _codeMode.Items.Add("Product SKU");
        if (_imeis.Count > 0) _codeMode.Items.Add($"IMEI - one per phone in stock ({_imeis.Count})");
        _codeMode.SelectedIndex = _imeis.Count > 0 ? 1 : 0;
        Ui.StyleDialog(this, "Print Barcode Stickers", 760, 480);
        var root = Ui.Columns(45, 55);
        root.Padding = new Padding(16);
        Controls.Add(root);
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.Controls.Add(Ui.Lbl(_data.Name, Theme.H3));
        left.Controls.Add(Ui.Lbl($"SKU {_data.Sku}   •   {(_data.Spec.Length > 0 ? _data.Spec + "   •   " : "")}Stock {Conv.Int(p["CurrentStock"])}", Theme.Small, Theme.Muted));
        var f = new FieldLayout(1, 100);
        foreach (var s in Sizes) _size.Items.Add(s.Name);
        _size.SelectedIndex = 0;
        f.Add("Barcode", _codeMode, true);
        f.Add("Label size", _size, true);
        f.Add("Copies", _copies, true);
        f.Add("", _price);
        f.Add("", _shop);
        left.Controls.Add(f);
        left.Controls.Add(Ui.Lbl("Tip: set the label printer's paper to the same size.\nScanners read the SKU barcode at the POS.", Theme.Small, Theme.Muted));
        left.Controls.Add(Ui.Flow(Ui.Btn("Print", Theme.Primary, (s, e) => Print(), 110), Ui.Outline("Close", Theme.Neutral, (s, e) => Close(), 90)));
        root.Controls.Add(left, 0, 0);
        root.Controls.Add(_preview, 1, 0);
        _copies.Value = Math.Max(1, Math.Min(500, Conv.Int(p["CurrentStock"])));
        _preview.Paint += PaintPreview;
        _size.SelectedIndexChanged += (s, e) => _preview.Invalidate();
        _codeMode.SelectedIndexChanged += (s, e) =>
        {
            if (ImeiMode) _copies.Value = Math.Min(500, _imeis.Count);
            _copies.Enabled = !ImeiMode;
            _preview.Invalidate();
        };
        if (ImeiMode) { _copies.Value = Math.Min(500, _imeis.Count); _copies.Enabled = false; }
        _price.CheckedChanged += (s, e) => _preview.Invalidate();
        _shop.CheckedChanged += (s, e) => _preview.Invalidate();
        _preview.Resize += (s, e) => _preview.Invalidate();
    }

    private bool ImeiMode => _codeMode.SelectedIndex == 1;

    /// <summary>Barcode text of sticker number i (0-based).</summary>
    private string CodeFor(int i) => ImeiMode && _imeis.Count > 0 ? _imeis[Math.Min(i, _imeis.Count - 1)] : _data.Sku;

    private (float W, float H) SizeMm => (Sizes[Math.Max(0, _size.SelectedIndex)].W, Sizes[Math.Max(0, _size.SelectedIndex)].H);

    private void PaintPreview(object sender, PaintEventArgs e)
    {
        var (wmm, hmm) = SizeMm;
        float scale = Math.Min((_preview.Width - 40) / wmm, (_preview.Height - 40) / hmm);
        var rect = new RectangleF((_preview.Width - wmm * scale) / 2, (_preview.Height - hmm * scale) / 2, wmm * scale, hmm * scale);
        e.Graphics.FillRectangle(Brushes.White, rect);
        e.Graphics.DrawRectangle(Pens.Silver, rect.X, rect.Y, rect.Width, rect.Height);
        DrawSticker(e.Graphics, rect, scale / 3.78f, CodeFor(0));   // 3.78 px per mm at 96 dpi
    }

    /// <summary>Draws one sticker into the rectangle. fontScale 1 = actual size.</summary>
    private void DrawSticker(Graphics g, RectangleF r, float fontScale, string code)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        float pad = r.Width * 0.04f, y = r.Y + pad, w = r.Width - pad * 2, x = r.X + pad;
        float unit = r.Height / 100f;
        using var fShop = new Font(Theme.FontName, Math.Max(4f, 6.5f * fontScale), FontStyle.Bold);
        using var fName = new Font(Theme.FontName, Math.Max(4f, 7.5f * fontScale), FontStyle.Bold);
        using var fSmall = new Font(Theme.FontName, Math.Max(4f, 6.5f * fontScale));
        using var fPrice = new Font(Theme.FontName, Math.Max(4f, 9f * fontScale), FontStyle.Bold);
        var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        var center = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        var right = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap };
        if (_shop.Checked) { g.DrawString(_data.Shop, fShop, Brushes.Black, new RectangleF(x, y, w, fShop.GetHeight(g)), center); y += fShop.GetHeight(g); }
        // shrink the name font until it fits the label width
        var nameFont = fName;
        while (nameFont.Size > 4f && g.MeasureString(_data.Name, nameFont).Width > w)
        {
            var smaller = new Font(nameFont.FontFamily, nameFont.Size - 0.5f, FontStyle.Bold);
            if (nameFont != fName) nameFont.Dispose();
            nameFont = smaller;
        }
        g.DrawString(_data.Name, nameFont, Brushes.Black, new RectangleF(x, y, w, nameFont.GetHeight(g)), center);
        y += nameFont.GetHeight(g) + unit * 2;
        if (nameFont != fName) nameFont.Dispose();
        float bottomH = fPrice.GetHeight(g) + unit * 2;
        float codeTextH = fSmall.GetHeight(g);
        float barH = Math.Max(unit * 18, r.Bottom - pad - bottomH - codeTextH - y);
        Barcode128.Draw(g, code, new RectangleF(x, y, w, barH));
        y += barH;
        g.DrawString((code == _data.Sku ? "" : "IMEI ") + code, fSmall, Brushes.Black, new RectangleF(x, y, w, codeTextH), center);
        y += codeTextH;
        g.DrawString(_data.Spec + (_data.Location.Length > 0 ? "  [" + _data.Location + "]" : ""), fSmall, Brushes.Black,
            new RectangleF(x, y + unit, w * 0.55f, bottomH), nowrap);
        if (_price.Checked) g.DrawString(_data.Price, fPrice, Brushes.Black, new RectangleF(x, y, w, bottomH), right);
    }

    /// <summary>Renders one sticker to a bitmap (used for testing / saving).</summary>
    public Bitmap RenderBitmap(int pxPerMm = 12)
    {
        var (wmm, hmm) = SizeMm;
        var bmp = new Bitmap((int)(wmm * pxPerMm), (int)(hmm * pxPerMm));
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        DrawSticker(g, new RectangleF(0, 0, bmp.Width, bmp.Height), pxPerMm / 3.78f, CodeFor(0));
        return bmp;
    }

    private void Print()
    {
        var (wmm, hmm) = SizeMm;
        int copies = (int)_copies.Value, printed = 0;
        var doc = new PrintDocument { DocumentName = "Stickers " + _data.Sku };
        doc.DefaultPageSettings.PaperSize = new PaperSize("Label", (int)Math.Round(wmm / 25.4 * 100), (int)Math.Round(hmm / 25.4 * 100));
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        doc.OriginAtMargins = false;
        doc.BeginPrint += (s, e) => printed = 0;
        doc.PrintPage += (s, e) =>
        {
            var r = new RectangleF(0, 0, wmm / 25.4f * 100, hmm / 25.4f * 100);
            // page units are 1/100 inch; fonts are in points, so scale 1
            DrawSticker(e.Graphics, r, 1f, CodeFor(printed));
            printed++;
            e.HasMorePages = printed < copies;
        };
        Ui.Try(() => ReceiptBuilder.Output(doc, true));
    }
}
