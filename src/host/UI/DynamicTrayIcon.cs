using System.Drawing.Drawing2D;
using ConsumeStation.Models;

namespace ConsumeStation.UI;

public static class DynamicTrayIcon
{
    public static Icon Render(IReadOnlyList<ProviderSnapshot> providers)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Dark rounded background badge
        using var bgPath = CreateRoundedRect(new Rectangle(1, 1, size - 2, size - 2), 7);
        using var bgBrush = new SolidBrush(Color.FromArgb(245, 17, 20, 28));
        using var borderPen = new Pen(Color.FromArgb(200, 56, 66, 86), 1.2f);
        g.FillPath(bgBrush, bgPath);
        g.DrawPath(borderPen, bgPath);

        // 3 vertical bars: Codex, Claude, Antigravity
        var orderedIds = new[] { ProviderIds.Codex, ProviderIds.Claude, ProviderIds.Antigravity };
        const int barWidth = 5;
        const int gap = 3;
        const int totalWidth = (barWidth * 3) + (gap * 2);
        const int startX = (size - totalWidth) / 2;
        const int trackTop = 6;
        const int trackHeight = 20;

        for (var i = 0; i < orderedIds.Length; i++)
        {
            var x = startX + i * (barWidth + gap);
            var snap = providers.FirstOrDefault(p => p.ProviderId.Equals(orderedIds[i], StringComparison.OrdinalIgnoreCase));
            var primary = snap?.PrimaryWindow;

            // Track background
            using var trackBrush = new SolidBrush(Color.FromArgb(140, 42, 49, 64));
            g.FillRectangle(trackBrush, x, trackTop, barWidth, trackHeight);

            if (primary is not null)
            {
                var rem = primary.Pace.Status == "renewed" ? 100.0 : primary.RemainingPercent;
                var fillHeight = Math.Max(3, (int)Math.Round(trackHeight * (Math.Clamp(rem, 0, 100) / 100.0)));
                var y = trackTop + (trackHeight - fillHeight);
                var barColor = GetStatusColor(rem);
                using var fillBrush = new SolidBrush(barColor);
                g.FillRectangle(fillBrush, x, y, barWidth, fillHeight);
            }
            else
            {
                // Muted indicator dot at bottom when passive/not synced yet
                using var mutedBrush = new SolidBrush(Color.FromArgb(180, 100, 116, 139));
                g.FillRectangle(mutedBrush, x, trackTop + trackHeight - 3, barWidth, 3);
            }
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    public static Color GetStatusColor(double remainingPercent)
    {
        if (remainingPercent <= 15.0) return Color.FromArgb(244, 63, 94);  // Rose-500
        if (remainingPercent <= 40.0) return Color.FromArgb(245, 158, 11); // Amber-500
        return Color.FromArgb(16, 185, 129);                               // Emerald-500
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
