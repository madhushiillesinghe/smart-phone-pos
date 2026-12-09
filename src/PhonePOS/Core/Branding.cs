using System.Reflection;

namespace PhonePOS.Core;

/// <summary>
/// Shop logo. Uses Documents\PhonePOS\logo.png (chosen in Shop Settings) when it exists,
/// otherwise the built-in AB logo. The receipt uses a black-and-white version for thermal printers.
/// </summary>
public static class Branding
{
    private static Image _logo, _receiptLogo;

    public static string CustomLogoPath => Path.Combine(AppConfig.DataFolder, "logo.png");
    public static string CustomReceiptLogoPath => Path.Combine(AppConfig.DataFolder, "receipt-logo.png");
    public static bool HasCustomLogo => File.Exists(CustomLogoPath);

    /// <summary>Colour logo for the login screen and the side menu.</summary>
    public static Image Logo => _logo ??= Load(CustomLogoPath, "logo.png");

    /// <summary>Black-and-white logo printed at the top of receipts.</summary>
    public static Image ReceiptLogo => _receiptLogo ??= HasCustomLogo
        ? Load(File.Exists(CustomReceiptLogoPath) ? CustomReceiptLogoPath : CustomLogoPath, "receipt-logo.png")
        : Load(null, "receipt-logo.png");

    private static Image Load(string file, string resource)
    {
        try
        {
            if (file != null && File.Exists(file))
            {
                // copy into memory so the file is not locked
                using var fs = File.OpenRead(file);
                using var tmp = Image.FromStream(fs);
                return new Bitmap(tmp);
            }
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (s == null) return null;
            using var img = Image.FromStream(s);
            return new Bitmap(img);
        }
        catch { return null; }
    }

    /// <summary>Uses the chosen picture as the shop logo (copied to Documents\PhonePOS).</summary>
    public static void SetCustomLogo(string sourceFile)
    {
        Directory.CreateDirectory(AppConfig.DataFolder);
        using (var fs = File.OpenRead(sourceFile))
        using (var img = Image.FromStream(fs))
        using (var copy = new Bitmap(img))
        {
            copy.Save(CustomLogoPath, System.Drawing.Imaging.ImageFormat.Png);
            // grey-scale copy for the receipt printer, on white
            using var grey = new Bitmap(copy.Width, copy.Height);
            using (var g = Graphics.FromImage(grey))
            {
                g.Clear(Color.White);
                var cm = new System.Drawing.Imaging.ColorMatrix(new[]
                {
                    new[] { .3f, .3f, .3f, 0, 0 }, new[] { .59f, .59f, .59f, 0, 0 }, new[] { .11f, .11f, .11f, 0, 0 },
                    new[] { 0f, 0, 0, 1, 0 }, new[] { 0f, 0, 0, 0, 1 }
                });
                using var ia = new System.Drawing.Imaging.ImageAttributes();
                ia.SetColorMatrix(cm);
                g.DrawImage(copy, new Rectangle(0, 0, copy.Width, copy.Height), 0, 0, copy.Width, copy.Height, GraphicsUnit.Pixel, ia);
            }
            grey.Save(CustomReceiptLogoPath, System.Drawing.Imaging.ImageFormat.Png);
        }
        Reset();
    }

    /// <summary>Back to the built-in logo.</summary>
    public static void RemoveCustomLogo()
    {
        foreach (var f in new[] { CustomLogoPath, CustomReceiptLogoPath })
            if (File.Exists(f)) File.Delete(f);
        Reset();
    }

    private static void Reset()
    {
        _logo?.Dispose(); _logo = null;
        _receiptLogo?.Dispose(); _receiptLogo = null;
    }

    /// <summary>Draws an image inside a box, keeping its shape (centred).</summary>
    public static void DrawFit(Graphics g, Image img, RectangleF box)
    {
        if (img == null) return;
        float scale = Math.Min(box.Width / img.Width, box.Height / img.Height);
        float w = img.Width * scale, h = img.Height * scale;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }
}
