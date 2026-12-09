using System.Drawing.Printing;

namespace PhonePOS.Printing;

/// <summary>Builds a 58 / 80 mm thermal receipt line by line (invoice, repair job ticket, payment receipt).</summary>
public sealed class ReceiptBuilder
{
    private sealed class Line
    {
        public string Left, Right;
        public Font Font;
        public bool Center, Separator;
        public Image Image;          // picture line (logo), drawn centred
        public string Barcode;       // Code 128 barcode line
        public float Height;         // 1/100 inch, for picture / barcode lines
    }

    private readonly List<Line> _lines = new List<Line>();
    public readonly Font Title, Bold, Body, Big, Small;

    public ReceiptBuilder()
    {
        var narrow = AppConfig.Settings.ReceiptPaperWidthMm <= 58;
        Title = Theme.F(narrow ? 11f : 13f, FontStyle.Bold);
        Bold = Theme.F(narrow ? 7.5f : 8.5f, FontStyle.Bold);
        Body = Theme.F(narrow ? 7f : 8f);
        Big = Theme.F(narrow ? 9f : 10.5f, FontStyle.Bold);
        Small = Theme.F(narrow ? 6f : 6.5f);
    }

    public ReceiptBuilder Center(string text, Font font = null) { _lines.Add(new Line { Left = text, Font = font ?? Body, Center = true }); return this; }
    public ReceiptBuilder Row(string left, string right = "", Font font = null) { _lines.Add(new Line { Left = left, Right = right, Font = font ?? Body }); return this; }
    public ReceiptBuilder Sep() { _lines.Add(new Line { Separator = true, Font = Body }); return this; }

    /// <summary>A picture (e.g. the shop logo), centred, about 0.75 inch high.</summary>
    public ReceiptBuilder Picture(Image img, float heightHundredthsInch = 75)
    {
        if (img != null) _lines.Add(new Line { Image = img, Font = Body, Height = heightHundredthsInch });
        return this;
    }

    /// <summary>A Code 128 barcode with the text printed under it (e.g. the invoice number).</summary>
    public ReceiptBuilder BarcodeLine(string text)
    {
        if (!string.IsNullOrEmpty(text)) _lines.Add(new Line { Barcode = text, Font = Body, Height = 48 });
        return this;
    }

    /// <summary>Long text wrapped over several left-aligned lines.</summary>
    public ReceiptBuilder Para(string label, string text)
    {
        int max = AppConfig.Settings.ReceiptPaperWidthMm <= 58 ? 30 : 42;
        var words = ((label.Length > 0 ? label + ": " : "") + (text ?? "")).Replace("\r", "").Replace("\n", " ").Split(' ');
        var line = "";
        foreach (var w in words)
        {
            if ((line + " " + w).Trim().Length > max && line.Length > 0) { Row(line); line = "   " + w; }
            else line = (line + " " + w).TrimStart();
        }
        if (line.Length > 0) Row(line);
        return this;
    }

    /// <summary>Shop name, address and phone + a document title.</summary>
    public ReceiptBuilder ShopHeader(string documentTitle)
    {
        var st = AppConfig.Settings;
        if (st.ReceiptShowLogo) Picture(Branding.ReceiptLogo);
        Center(st.ShopName, Title);
        if (!string.IsNullOrWhiteSpace(st.ShopAddress)) Center(st.ShopAddress);
        if (!string.IsNullOrWhiteSpace(st.ShopPhone)) Center("Tel: " + st.ShopPhone);
        Center(documentTitle, Bold);
        return Sep();
    }

    public PrintDocument Build(string documentName)
    {
        var st = AppConfig.Settings;
        // software provider line at the very bottom of every receipt
        if (!string.IsNullOrWhiteSpace(st.SoftwareBy)) { Sep(); Center(st.SoftwareBy, Small); }
        var lines = _lines.ToList();
        var widthIn = (int)Math.Round(st.ReceiptPaperWidthMm / 25.4 * 100);   // 1/100 inch
        const int margin = 8;
        var doc = new PrintDocument { DocumentName = documentName };
        if (!string.IsNullOrWhiteSpace(st.ReceiptPrinterName)) doc.PrinterSettings.PrinterName = st.ReceiptPrinterName;
        var heightIn = 40 + lines.Sum(l => l.Image != null || l.Barcode != null ? (int)l.Height + 20
                                           : (int)(l.Font.GetHeight(100) + 2) * (l.Center ? 2 : 1)) + 60;
        doc.DefaultPageSettings.PaperSize = new PaperSize("Receipt", widthIn, Math.Max(heightIn, 300));
        doc.DefaultPageSettings.Margins = new Margins(margin, margin, margin, margin);
        doc.OriginAtMargins = false;

        doc.PrintPage += (s, e) =>
        {
            var g = e.Graphics;
            float x = margin, w = widthIn - margin * 2, y = margin;
            using var pen = new Pen(Color.Black) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            var sfCenter = new StringFormat { Alignment = StringAlignment.Center };
            var sfRight = new StringFormat { Alignment = StringAlignment.Far };
            var sfLeft = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            foreach (var l in lines)
            {
                var h = l.Font.GetHeight(g) + 2;
                if (l.Image != null)
                {
                    // page units are 1/100 inch: keep the logo inside 70 % of the paper width
                    Branding.DrawFit(g, l.Image, new RectangleF(x + w * 0.15f, y + 2, w * 0.7f, l.Height));
                    y += l.Height + 6;
                    continue;
                }
                if (l.Barcode != null)
                {
                    var bw = Math.Min(w, 260f);
                    Barcode128.Draw(g, l.Barcode, new RectangleF(x + (w - bw) / 2, y + 4, bw, l.Height - 14));
                    g.DrawString(l.Barcode, l.Font, Brushes.Black, new RectangleF(x, y + l.Height - 10, w, h), sfCenter);
                    y += l.Height + h;
                    continue;
                }
                if (l.Separator) { g.DrawLine(pen, x, y + h / 2, x + w, y + h / 2); y += h; continue; }
                if (l.Center)
                {
                    var size = g.MeasureString(l.Left, l.Font, (int)w, sfCenter);
                    g.DrawString(l.Left, l.Font, Brushes.Black, new RectangleF(x, y, w, size.Height), sfCenter);
                    y += Math.Max(h, size.Height);
                    continue;
                }
                var rightW = string.IsNullOrEmpty(l.Right) ? 0 : g.MeasureString(l.Right, l.Font).Width + 4;
                g.DrawString(l.Left ?? "", l.Font, Brushes.Black, new RectangleF(x, y, w - rightW, h), sfLeft);
                if (!string.IsNullOrEmpty(l.Right))
                    g.DrawString(l.Right, l.Font, Brushes.Black, new RectangleF(x, y, w, h), sfRight);
                y += h;
            }
            e.HasMorePages = false;
        };
        return doc;
    }

    /// <summary>Shows a print preview (preview = true) or prints straight to the receipt printer.</summary>
    public static void Output(PrintDocument doc, bool preview)
    {
        using (doc)
        {
            if (preview)
            {
                using var dlg = new PrintPreviewDialog { Document = doc, Width = 520, Height = 760, StartPosition = FormStartPosition.CenterScreen };
                dlg.ShowDialog();
            }
            else doc.Print();
        }
    }
}
