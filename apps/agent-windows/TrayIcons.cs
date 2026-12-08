using System.Drawing.Drawing2D;

namespace ActivityLogger.Agent;

/// <summary>Draws the tray icon at runtime, so there is no .ico asset to keep in sync.</summary>
internal static class TrayIcons
{
    public static readonly Icon Recording = Make(Color.FromArgb(239, 68, 68), filled: true);
    public static readonly Icon Paused = Make(Color.FromArgb(148, 163, 184), filled: false);
    public static readonly Icon Warning = Make(Color.FromArgb(245, 158, 11), filled: true);

    private static Icon Make(Color color, bool filled)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var ring = new Pen(color, 3);
            g.DrawEllipse(ring, 3, 3, 26, 26);
            if (filled)
            {
                using var dot = new SolidBrush(color);
                g.FillEllipse(dot, 10, 10, 12, 12);
            }
            else
            {
                using var bar = new SolidBrush(color);
                g.FillRectangle(bar, 11, 10, 4, 12);
                g.FillRectangle(bar, 17, 10, 4, 12);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}
