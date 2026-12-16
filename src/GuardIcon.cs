using System.Drawing.Drawing2D;

namespace CodexInputGuard;

internal static class GuardIcon
{
    internal static Icon Create(bool active)
    {
        using var bitmap = new Bitmap(64, 64);
        using (var canvas = Graphics.FromImage(bitmap))
        {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            using var color = new SolidBrush(active ? Color.FromArgb(189, 69, 24) : Color.FromArgb(0, 106, 103));
            canvas.FillEllipse(color, 1, 1, 62, 62);
            using var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            int x = active ? 22 : 29;
            canvas.DrawArc(pen, x, 13, 20, 22, 180, 180);
            canvas.DrawLine(pen, x, 24, x, 32);
            if (active) canvas.DrawLine(pen, 42, 24, 42, 32);
            canvas.FillRectangle(Brushes.White, 16, 29, 32, 21);
            canvas.FillEllipse(color, 28, 35, 8, 8);
        }
        nint handle = bitmap.GetHicon();
        try { using Icon icon = Icon.FromHandle(handle); return (Icon)icon.Clone(); }
        finally { Native.DestroyIcon(handle); }
    }
}
