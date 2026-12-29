using System.Runtime.InteropServices;
using System.Drawing;

namespace Nightshift.App;

internal static class TrayIconFactory
{
    internal static Icon Create(IconState state)
    {
        // Simple line-drawing marks: crescent for night/recovery variants, sun for normal.
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            var ink = state switch
            {
                IconState.Normal => Color.FromArgb(255, 245, 200, 60),
                IconState.Night => Color.FromArgb(255, 150, 190, 255),
                IconState.Switching => Color.FromArgb(255, 170, 170, 170),
                IconState.RecoveryRequired => Color.FromArgb(255, 240, 90, 90),
                _ => Color.DimGray
            };

            using var brush = new SolidBrush(ink);
            using var pen = new Pen(ink, 2.4f);

            if (state == IconState.Normal)
            {
                // Sun: filled disc plus eight rays.
                g.FillEllipse(brush, 10, 10, 12, 12);
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Math.PI / 4;
                    var x1 = 16 + (float)Math.Cos(angle) * 9;
                    var y1 = 16 + (float)Math.Sin(angle) * 9;
                    var x2 = 16 + (float)Math.Cos(angle) * 13;
                    var y2 = 16 + (float)Math.Sin(angle) * 13;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
            else
            {
                // Crescent: outer disc minus an offset disc.
                using var region = new Region(new RectangleF(6, 6, 20, 20));
                region.Exclude(new RectangleF(11, 4, 20, 20));
                g.FillRegion(brush, region);
            }

            if (state == IconState.RecoveryRequired)
            {
                using var border = new Pen(ink, 2.4f);
                g.DrawRectangle(border, 2, 2, 27, 27);
            }
            else if (state == IconState.Switching)
            {
                using var border = new Pen(ink, 2.4f);
                g.DrawLine(border, 10, 27, 22, 27);
                g.DrawLine(border, 16, 22, 16, 27);
            }

            var handle = bitmap.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(handle).Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}

internal enum IconState
{
    Normal,
    Night,
    Switching,
    RecoveryRequired
}
