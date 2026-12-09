namespace PhonePOS.UI;

/// <summary>Colors and fonts - a light, modern look with PhonePOS blue as the accent.</summary>
public static class Theme
{
    // page
    public static readonly Color Background = Color.FromArgb(244, 246, 250);
    public static readonly Color Surface = Color.White;
    public static readonly Color Border = Color.FromArgb(228, 231, 236);
    public static readonly Color Text = Color.FromArgb(17, 24, 39);
    public static readonly Color Muted = Color.FromArgb(107, 114, 128);

    // side menu + top bar
    public static readonly Color SidebarBack = Color.White;
    public static readonly Color NavText = Color.FromArgb(100, 116, 139);
    public static readonly Color NavHoverBack = Color.FromArgb(243, 244, 246);
    public static readonly Color NavActiveBack = Color.FromArgb(239, 246, 255);
    public static readonly Color HeaderBack = Color.White;

    // kept for older code
    public static readonly Color Sidebar = Color.FromArgb(15, 23, 42);
    public static readonly Color SidebarHover = Color.FromArgb(30, 41, 59);
    public static readonly Color SidebarText = Color.FromArgb(203, 213, 225);

    // actions
    public static readonly Color Primary = Color.FromArgb(79, 70, 229);
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);     // PhonePOS blue
    public static readonly Color Success = Color.FromArgb(22, 163, 74);
    public static readonly Color Warning = Color.FromArgb(217, 119, 6);
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);
    public static readonly Color Neutral = Color.FromArgb(71, 85, 105);
    public static readonly Color Purple = Color.FromArgb(124, 58, 237);
    public static readonly Color Teal = Color.FromArgb(13, 148, 136);

    // grids
    public static readonly Color GridHeader = Color.FromArgb(248, 250, 252);
    public static readonly Color GridHeaderText = Color.FromArgb(71, 85, 105);
    public static readonly Color GridAlt = Color.FromArgb(250, 251, 253);
    public static readonly Color GridSelect = Color.FromArgb(238, 242, 255);
    public static readonly Color GridLine = Color.FromArgb(238, 241, 246);
    public static readonly Color LowStockBack = Color.FromArgb(255, 247, 222);
    public static readonly Color OutStockBack = Color.FromArgb(254, 232, 232);
    public static readonly Color ReadOnlyBack = Color.FromArgb(241, 245, 249);

    public static readonly Color[] ChartPalette =
    {
        Color.FromArgb(37, 99, 235), Color.FromArgb(220, 38, 38), Color.FromArgb(22, 163, 74),
        Color.FromArgb(217, 119, 6), Color.FromArgb(124, 58, 237), Color.FromArgb(13, 148, 136),
        Color.FromArgb(219, 39, 119), Color.FromArgb(101, 163, 13), Color.FromArgb(234, 88, 12),
        Color.FromArgb(71, 85, 105)
    };

    public const string FontName = "Segoe UI";
    public static Font F(float size, FontStyle style = FontStyle.Regular) => new Font(FontName, size, style);

    public static readonly Font Body = F(10f);
    public static readonly Font BodyBold = F(10f, FontStyle.Bold);
    public static readonly Font Small = F(8.75f);
    public static readonly Font H1 = F(17f, FontStyle.Bold);
    public static readonly Font H2 = F(12.5f, FontStyle.Bold);
    public static readonly Font H3 = F(11f, FontStyle.Bold);
}
