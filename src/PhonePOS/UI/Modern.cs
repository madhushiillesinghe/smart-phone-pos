using System.Drawing.Drawing2D;

namespace PhonePOS.UI;

/// <summary>Rounded-rectangle helpers.</summary>
public static class Shapes
{
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>Very light tint of a color (for icon backgrounds, active menu items).</summary>
    public static Color Tint(Color c, float amount = 0.88f) => Mix(c, Color.White, amount);

    public static Color ParentBack(Control c)
    {
        var p = c.Parent;
        while (p != null && p.BackColor.A < 255) p = p.Parent;
        return p?.BackColor ?? Theme.Background;
    }
}

/// <summary>Modern flat button with rounded corners and hover / pressed states.</summary>
public class RoundButton : Button
{
    private bool _hover, _down;
    private int _radius = 8;
    private bool _outline;

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    public void SetRadius(int r) { _radius = r; Invalidate(); }

    /// <summary>White button with a colored border and text (secondary action).</summary>
    public void SetOutline(bool outline) { _outline = outline; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Shapes.ParentBack(this));
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var baseColor = BackColor;
        Color fill, text, border;
        if (!Enabled)
        {
            fill = _outline ? Color.White : Shapes.Mix(baseColor, Color.White, 0.55f);
            text = _outline ? Shapes.Mix(baseColor, Color.White, 0.5f) : Color.FromArgb(240, 255, 255, 255);
            border = Shapes.Mix(baseColor, Color.White, 0.55f);
        }
        else if (_outline)
        {
            fill = _down ? Shapes.Tint(baseColor, 0.80f) : _hover ? Shapes.Tint(baseColor, 0.90f) : Color.White;
            text = baseColor;
            border = Shapes.Mix(baseColor, Color.White, 0.35f);
        }
        else
        {
            fill = _down ? Shapes.Mix(baseColor, Color.Black, 0.12f) : _hover ? Shapes.Mix(baseColor, Color.White, 0.12f) : baseColor;
            text = ForeColor;
            border = fill;
        }
        using (var path = Shapes.Round(r, _radius))
        {
            using var b = new SolidBrush(fill);
            g.FillPath(b, path);
            using var pen = new Pen(border);
            g.DrawPath(pen, path);
            if (Focused && ShowFocusCues && Enabled)
            {
                using var fp = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f) { DashStyle = DashStyle.Dot };
                using var inner = Shapes.Round(new RectangleF(3, 3, Width - 7, Height - 7), Math.Max(2, _radius - 3));
                if (!_outline) g.DrawPath(fp, inner);
            }
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Padding.Left, 0, Width - Padding.Horizontal, Height), text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}

/// <summary>White card with rounded corners and a soft border. Used for every section of every screen.</summary>
public class CardPanel : TableLayoutPanel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Shapes.ParentBack(this));
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Shapes.Round(r, 10);
        using var b = new SolidBrush(BackColor);
        g.FillPath(b, path);
        using var pen = new Pen(Theme.Border);
        g.DrawPath(pen, path);
    }
}

/// <summary>Line icons drawn with GDI+ (look the same on every Windows version, no icon font needed).</summary>
public static class Icons
{
    public static void Draw(Graphics g, string name, RectangleF r, Color c, float stroke = 1.8f)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = new Pen(c, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var b = new SolidBrush(c);
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        PointF P(float fx, float fy) => new PointF(x + w * fx, y + h * fy);
        RectangleF R(float fx, float fy, float fw, float fh) => new RectangleF(x + w * fx, y + h * fy, w * fw, h * fh);
        void L(float x1, float y1, float x2, float y2) => g.DrawLine(p, P(x1, y1), P(x2, y2));
        void Box(float fx, float fy, float fw, float fh, float rad = 0.12f) { using var path = Shapes.Round(R(fx, fy, fw, fh), w * rad); g.DrawPath(p, path); }

        switch (name)
        {
            case "dashboard":
                Box(0.1f, 0.1f, 0.34f, 0.34f); Box(0.56f, 0.1f, 0.34f, 0.34f); Box(0.1f, 0.56f, 0.34f, 0.34f); Box(0.56f, 0.56f, 0.34f, 0.34f);
                break;
            case "cart":
                g.DrawLines(p, new[] { P(0.05f, 0.15f), P(0.2f, 0.15f), P(0.32f, 0.65f), P(0.82f, 0.65f), P(0.92f, 0.3f), P(0.25f, 0.3f) });
                g.DrawEllipse(p, R(0.3f, 0.75f, 0.12f, 0.12f)); g.DrawEllipse(p, R(0.7f, 0.75f, 0.12f, 0.12f));
                break;
            case "search":
                g.DrawEllipse(p, R(0.12f, 0.12f, 0.56f, 0.56f)); L(0.6f, 0.6f, 0.9f, 0.9f);
                break;
            case "user":
                g.DrawEllipse(p, R(0.32f, 0.1f, 0.36f, 0.36f)); g.DrawArc(p, R(0.14f, 0.55f, 0.72f, 0.7f), 200, 140);
                break;
            case "users":
                g.DrawEllipse(p, R(0.12f, 0.18f, 0.3f, 0.3f)); g.DrawArc(p, R(0.0f, 0.58f, 0.54f, 0.6f), 200, 140);
                g.DrawEllipse(p, R(0.56f, 0.18f, 0.3f, 0.3f)); g.DrawArc(p, R(0.46f, 0.58f, 0.54f, 0.6f), 200, 140);
                break;
            case "box":
                g.DrawPolygon(p, new[] { P(0.5f, 0.08f), P(0.9f, 0.28f), P(0.9f, 0.72f), P(0.5f, 0.92f), P(0.1f, 0.72f), P(0.1f, 0.28f) });
                L(0.1f, 0.28f, 0.5f, 0.48f); L(0.9f, 0.28f, 0.5f, 0.48f); L(0.5f, 0.48f, 0.5f, 0.92f);
                break;
            case "truck":
                Box(0.04f, 0.25f, 0.56f, 0.45f, 0.04f);
                g.DrawLines(p, new[] { P(0.6f, 0.38f), P(0.8f, 0.38f), P(0.95f, 0.55f), P(0.95f, 0.7f), P(0.6f, 0.7f) });
                g.DrawEllipse(p, R(0.14f, 0.68f, 0.16f, 0.16f)); g.DrawEllipse(p, R(0.7f, 0.68f, 0.16f, 0.16f));
                break;
            case "inbox":
                g.DrawLines(p, new[] { P(0.1f, 0.55f), P(0.1f, 0.88f), P(0.9f, 0.88f), P(0.9f, 0.55f) });
                L(0.5f, 0.1f, 0.5f, 0.6f); g.DrawLines(p, new[] { P(0.32f, 0.44f), P(0.5f, 0.62f), P(0.68f, 0.44f) });
                break;
            case "return":
                g.DrawArc(p, R(0.15f, 0.25f, 0.7f, 0.6f), 270, 200);
                g.DrawLines(p, new[] { P(0.42f, 0.1f), P(0.28f, 0.25f), P(0.42f, 0.4f) }); L(0.28f, 0.25f, 0.52f, 0.25f);
                break;
            case "chart":
                L(0.1f, 0.9f, 0.9f, 0.9f); L(0.22f, 0.9f, 0.22f, 0.55f); L(0.42f, 0.9f, 0.42f, 0.3f); L(0.62f, 0.9f, 0.62f, 0.45f); L(0.82f, 0.9f, 0.82f, 0.15f);
                break;
            case "trend":
                g.DrawLines(p, new[] { P(0.08f, 0.78f), P(0.38f, 0.48f), P(0.56f, 0.64f), P(0.9f, 0.28f) });
                g.DrawLines(p, new[] { P(0.66f, 0.28f), P(0.9f, 0.28f), P(0.9f, 0.52f) });
                break;
            case "clipboard":
                Box(0.18f, 0.16f, 0.64f, 0.76f); Box(0.36f, 0.06f, 0.28f, 0.16f, 0.05f);
                L(0.32f, 0.45f, 0.68f, 0.45f); L(0.32f, 0.62f, 0.68f, 0.62f); L(0.32f, 0.78f, 0.55f, 0.78f);
                break;
            case "receipt":
                g.DrawLines(p, new[] { P(0.2f, 0.92f), P(0.2f, 0.08f), P(0.8f, 0.08f), P(0.8f, 0.92f), P(0.7f, 0.84f), P(0.6f, 0.92f), P(0.5f, 0.84f), P(0.4f, 0.92f), P(0.3f, 0.84f), P(0.2f, 0.92f) });
                L(0.32f, 0.3f, 0.68f, 0.3f); L(0.32f, 0.47f, 0.68f, 0.47f); L(0.32f, 0.64f, 0.55f, 0.64f);
                break;
            case "star":
            {
                var pts = new PointF[10];
                for (int i = 0; i < 10; i++)
                {
                    double a = -Math.PI / 2 + i * Math.PI / 5; float rad = i % 2 == 0 ? 0.45f : 0.19f;
                    pts[i] = P(0.5f + rad * (float)Math.Cos(a), 0.53f + rad * (float)Math.Sin(a));
                }
                g.DrawPolygon(p, pts);
                break;
            }
            case "clock":
                g.DrawEllipse(p, R(0.1f, 0.1f, 0.8f, 0.8f)); g.DrawLines(p, new[] { P(0.5f, 0.28f), P(0.5f, 0.5f), P(0.66f, 0.62f) });
                break;
            case "download":
                L(0.5f, 0.1f, 0.5f, 0.66f); g.DrawLines(p, new[] { P(0.3f, 0.46f), P(0.5f, 0.66f), P(0.7f, 0.46f) });
                g.DrawLines(p, new[] { P(0.12f, 0.7f), P(0.12f, 0.9f), P(0.88f, 0.9f), P(0.88f, 0.7f) });
                break;
            case "wallet":
                Box(0.08f, 0.22f, 0.84f, 0.64f); Box(0.58f, 0.42f, 0.34f, 0.24f, 0.05f);
                g.FillEllipse(b, R(0.67f, 0.5f, 0.08f, 0.08f));
                break;
            case "gear":
                g.DrawEllipse(p, R(0.33f, 0.33f, 0.34f, 0.34f));
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    L(0.5f + 0.27f * (float)Math.Cos(a), 0.5f + 0.27f * (float)Math.Sin(a), 0.5f + 0.42f * (float)Math.Cos(a), 0.5f + 0.42f * (float)Math.Sin(a));
                }
                break;
            case "logout":
                g.DrawLines(p, new[] { P(0.5f, 0.12f), P(0.15f, 0.12f), P(0.15f, 0.88f), P(0.5f, 0.88f) });
                L(0.38f, 0.5f, 0.9f, 0.5f); g.DrawLines(p, new[] { P(0.72f, 0.32f), P(0.9f, 0.5f), P(0.72f, 0.68f) });
                break;
            case "money":
                Box(0.06f, 0.24f, 0.88f, 0.52f, 0.06f); g.DrawEllipse(p, R(0.39f, 0.37f, 0.22f, 0.26f));
                break;
            case "alert":
                g.DrawPolygon(p, new[] { P(0.5f, 0.1f), P(0.92f, 0.86f), P(0.08f, 0.86f) });
                L(0.5f, 0.38f, 0.5f, 0.6f); g.FillEllipse(b, R(0.46f, 0.68f, 0.08f, 0.08f));
                break;
            case "ban":
                g.DrawEllipse(p, R(0.1f, 0.1f, 0.8f, 0.8f)); L(0.22f, 0.22f, 0.78f, 0.78f);
                break;
            case "tag":
                g.DrawPolygon(p, new[] { P(0.1f, 0.1f), P(0.52f, 0.1f), P(0.9f, 0.48f), P(0.48f, 0.9f), P(0.1f, 0.52f) });
                g.DrawEllipse(p, R(0.24f, 0.24f, 0.12f, 0.12f));
                break;
            case "phone":
                Box(0.26f, 0.05f, 0.48f, 0.9f, 0.14f); L(0.42f, 0.16f, 0.58f, 0.16f); g.FillEllipse(b, R(0.45f, 0.78f, 0.1f, 0.08f));
                break;
            case "shield":
                g.DrawPolygon(p, new[] { P(0.5f, 0.06f), P(0.86f, 0.2f), P(0.82f, 0.56f), P(0.5f, 0.94f), P(0.18f, 0.56f), P(0.14f, 0.2f) });
                g.DrawLines(p, new[] { P(0.34f, 0.5f), P(0.46f, 0.62f), P(0.68f, 0.38f) });
                break;
            case "bell":
                g.DrawLines(p, new[] { P(0.2f, 0.72f), P(0.26f, 0.62f), P(0.26f, 0.42f) });
                g.DrawArc(p, R(0.26f, 0.14f, 0.48f, 0.56f), 180, 180);
                g.DrawLines(p, new[] { P(0.74f, 0.42f), P(0.74f, 0.62f), P(0.8f, 0.72f), P(0.2f, 0.72f) });
                g.DrawArc(p, R(0.4f, 0.72f, 0.2f, 0.18f), 0, 180);
                break;
            case "wrench":
                g.DrawArc(p, R(0.52f, 0.08f, 0.4f, 0.4f), 120, 270);
                L(0.6f, 0.4f, 0.14f, 0.86f); L(0.48f, 0.3f, 0.06f, 0.74f);
                break;
            case "calendar":
                Box(0.1f, 0.18f, 0.8f, 0.72f); L(0.1f, 0.4f, 0.9f, 0.4f); L(0.32f, 0.08f, 0.32f, 0.26f); L(0.68f, 0.08f, 0.68f, 0.26f);
                g.FillEllipse(b, R(0.27f, 0.55f, 0.1f, 0.1f)); g.FillEllipse(b, R(0.47f, 0.55f, 0.1f, 0.1f)); g.FillEllipse(b, R(0.67f, 0.55f, 0.1f, 0.1f));
                break;
            case "database":
                g.DrawEllipse(p, R(0.15f, 0.08f, 0.7f, 0.22f));
                L(0.15f, 0.19f, 0.15f, 0.81f); L(0.85f, 0.19f, 0.85f, 0.81f);
                g.DrawArc(p, R(0.15f, 0.4f, 0.7f, 0.22f), 0, 180); g.DrawArc(p, R(0.15f, 0.7f, 0.7f, 0.22f), 0, 180);
                break;
            default:
                g.DrawEllipse(p, R(0.2f, 0.2f, 0.6f, 0.6f));
                break;
        }
        g.SmoothingMode = old;
    }
}

/// <summary>Sidebar menu item: icon + text, rounded highlight when active.</summary>
public class NavButton : Control
{
    private readonly string _icon;
    private bool _hover;
    private bool _active;

    public NavButton(string text, string icon)
    {
        Text = text;
        _icon = icon;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 40;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        BackColor = Theme.SidebarBack;
        Margin = new Padding(10, 1, 10, 1);
        TabStop = false;
    }

    public void SetActive(bool active) { _active = active; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var r = new RectangleF(0.5f, 2.5f, Width - 1.5f, Height - 5f);
        if (_active || _hover)
        {
            using var path = Shapes.Round(r, 8);
            using var b = new SolidBrush(_active ? Theme.NavActiveBack : Theme.NavHoverBack);
            g.FillPath(b, path);
        }
        if (_active)
        {
            using var bar = new SolidBrush(Theme.Accent);
            g.FillRectangle(bar, 0, 10, 3, Height - 20);
        }
        var color = _active ? Theme.Accent : Theme.NavText;
        Icons.Draw(g, _icon, new RectangleF(14, (Height - 18) / 2f, 18, 18), color, 1.7f);
        using var f = _active ? new Font(Font, FontStyle.Bold) : (Font)Font.Clone();
        TextRenderer.DrawText(g, Text, f, new Rectangle(44, 0, Width - 48, Height), _active ? Theme.Accent : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Round avatar with the user's initials.</summary>
public class Avatar : Control
{
    public Avatar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(36, 36);
        Font = Theme.F(10f, FontStyle.Bold);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Shapes.ParentBack(this));
        using var b = new SolidBrush(Theme.Accent);
        g.FillEllipse(b, 0, 0, Width - 1, Height - 1);
        var initials = string.Concat((Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpper(w[0])));
        TextRenderer.DrawText(g, initials, Font, new Rectangle(0, 0, Width, Height), Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Notification bell with a red count badge.</summary>
public class BellButton : Control
{
    private int _count;
    private bool _hover;

    public BellButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(40, 40);
        Cursor = Cursors.Hand;
    }

    public void SetCount(int count) { _count = count; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Shapes.ParentBack(this));
        if (_hover) using (var hb = new SolidBrush(Theme.NavHoverBack)) g.FillEllipse(hb, 1, 1, Width - 3, Height - 3);
        Icons.Draw(g, "bell", new RectangleF(10, 9, 20, 20), Theme.Neutral, 1.7f);
        if (_count > 0)
        {
            var text = _count > 99 ? "99+" : _count.ToString();
            using var f = Theme.F(7f, FontStyle.Bold);
            var w = Math.Max(16, TextRenderer.MeasureText(text, f).Width + 2);
            var r = new Rectangle(Width - w - 1, 2, w, 16);
            using (var path = Shapes.Round(r, 8)) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            TextRenderer.DrawText(g, text, f, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
