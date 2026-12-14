using System.ComponentModel;
using System.Runtime.InteropServices;

internal static class TaskbarColor
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindow(string className, string? title);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window, uint flags);

    public static Color Sample(Rectangle widget, Color fallback)
    {
        var screen = Screen.PrimaryScreen!;
        int height = screen.Bounds.Bottom - screen.WorkingArea.Bottom;
        if (height < 8) return fallback;
        nint tray = FindWindow("Shell_TrayWnd", null);
        if (tray == 0) return fallback;

        // Read a small patch beside the strip, never the widget's own background.
        // The median rejects text, separators and isolated bright icon pixels.
        const int width = 41;
        int y = screen.WorkingArea.Bottom + height / 2;
        Span<int> samples = stackalloc int[width * 3];
        int bestSpread = int.MaxValue;
        foreach (int x in new[] { widget.Left - width - 3, widget.Right + 3 })
        {
            if (x < screen.Bounds.Left || x + width > screen.Bounds.Right) continue;
            if (GetAncestor(WindowFromPoint(new Point(x + width / 2, y)), 2) != tray) continue;
            using var patch = new Bitmap(width, 3);
            using var g = Graphics.FromImage(patch);
            try { g.CopyFromScreen(x, y - 1, 0, 0, patch.Size); }
            catch (Win32Exception) { return fallback; } // Locked or inaccessible desktop.
            for (int i = 0; i < samples.Length; i++)
                samples[i] = patch.GetPixel(i % width, i / width).ToArgb();
            samples.Sort();
            // Prefer the quieter side when the strip abuts a taskbar icon.
            var median = Color.FromArgb(samples[samples.Length / 2]);
            int spread = 0;
            foreach (int pixel in samples)
            {
                var c = Color.FromArgb(pixel);
                spread += Math.Abs(c.R - median.R) + Math.Abs(c.G - median.G) + Math.Abs(c.B - median.B);
            }
            if (spread >= bestSpread) continue;
            fallback = median;
            bestSpread = spread;
            if (spread <= samples.Length * 3) break;
        }
        return fallback;
    }
}
