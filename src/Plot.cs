using System.Drawing.Drawing2D;
using System.Drawing.Text;

internal sealed class Plot : IDisposable
{
    static readonly string[] Names = ["Download", "Upload", "CPU", "Memory"];
    static readonly string[] Short = ["↓", "↑", "CPU", "RAM"];
    static readonly Color[] Colors = [Color.FromArgb(86, 227, 201), Color.FromArgb(101, 190, 255),
        Color.FromArgb(191, 158, 255), Color.FromArgb(255, 186, 111)];
    static readonly Color Muted = Color.FromArgb(156, 174, 195);
    readonly Font small = new("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font label = new("Segoe UI Semibold", 12, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font large = new("Segoe UI Semibold", 18, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly StringFormat right = new() { Alignment = StringAlignment.Far };
    readonly Sampler sampler;
    readonly Readings data;

    public Plot(Sampler sampler)
    {
        this.sampler = sampler;
        data = sampler.History;
    }

    public void Draw(Graphics g, bool expanded, float scale)
    {
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        void Text(string text, Font font, Color color, float x, float y, bool end = false)
        {
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, x, y, end ? right : null);
        }
        if (expanded)
        {
            Text("Taskbar Tide", large, Color.White, 15, 11);
            Text("LAST 60 S", small, Muted, 342, 17, true);
        }
        for (int m = 0; m < 4; m++)
        {
            var color = Colors[m];
            double value = data[m, data.Count - 1];
            string current = Readings.Format(m, value);
            double peak = double.NaN;
            for (int j = 0; j < data.Count; j++) peak = double.MaxNumber(peak, data[m, j]);
            double ceiling = m >= 2 ? 100 : double.MaxNumber(1024, peak);
            if (expanded)
            {
                int top = 49 + m * 74;
                Text(Names[m], label, color, 16, top);
                Text(m == 3 && !double.IsNaN(value) ? $"{sampler.UsedGiB:0.0} / {sampler.TotalGiB:0.0} GiB" :
                    "Peak  " + Readings.Format(m, peak), small, Muted, 111, top + 1);
                Text(current, large, Color.White, 343, top - 5, true);
                Graph(g, m, new RectangleF(18, top + 23, 324, 34), ceiling);
            }
            else
            {
                int y = 1 + m % 2 * 18;
                int x = m < 2 ? 4 : 126;
                Text(Short[m], m < 2 ? label : small, color, x, y);
                Graph(g, m, new RectangleF(x + (m < 2 ? 18 : 32), y + 3, 34, 11), ceiling);
                Text(current, label, Color.White, m < 2 ? 122 : 235, y, true);
            }
        }
        if (expanded) Text("Drag the strip to move    /    Right-click for options", small, Muted, 16, 348);
    }

    void Graph(Graphics g, int metric, RectangleF box, double ceiling)
    {
        using var line = new Pen(Colors[metric], 1.4f) { LineJoin = LineJoin.Round };
        using var fill = new LinearGradientBrush(box, Color.FromArgb(95, line.Color), Color.FromArgb(12, line.Color), 90f);
        using var baseline = new Pen(Color.FromArgb(53, 68, 84));
        g.DrawLine(baseline, box.Left, box.Bottom, box.Right, box.Bottom);
        using var path = new GraphicsPath();
        float step = box.Width / (Readings.Capacity - 1);
        PointF? last = null;
        float start = 0;
        void Finish()
        {
            if (last is not PointF p) return;
            if (path.PointCount > 0)
            {
                g.DrawPath(line, path);
                path.AddLine(p.X, box.Bottom, start, box.Bottom);
                g.FillPath(fill, path);
                path.Reset();
            }
            else g.DrawLine(line, p.X - 1, p.Y, p.X, p.Y);
            last = null;
        }
        for (int j = 0; j < data.Count; j++)
        {
            double sample = data[metric, j];
            if (double.IsNaN(sample)) { Finish(); continue; }
            var point = new PointF(box.Right - (data.Count - 1 - j) * step, box.Bottom - (float)(box.Height * sample / ceiling));
            if (last is PointF previous) path.AddLine(previous, point);
            else start = point.X;
            last = point;
        }
        Finish();
    }

    public void Dispose()
    {
        small.Dispose();
        label.Dispose();
        large.Dispose();
        right.Dispose();
    }
}
