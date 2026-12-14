using System.Drawing.Drawing2D;
using System.Drawing.Text;

internal sealed class Plot : IDisposable
{
    const int StripHeight = 36;
    public const int PanelWidth = 400;
    string Drives => Settings.DriveLetters.Length == 0 ? sampler.Disks.Detected : Settings.DriveLetters;
    int MetricCount => Settings.ShowGpu && sampler.Gpu.Available ? 6 : 4;
    bool Dense => MetricCount == 6 && Settings.Layout != 1;
    public int PanelHeight => 112 + MetricCount * RowHeight + (Settings.ShowDisks ? 46 : 0) + (Settings.ShowUsage ? 98 : 0);
    const int StripInset = 3;
    int ColumnGap => Dense ? 5 : 8;
    int GraphGap => Dense ? 2 : 4;
    int NetworkGraph => Dense ? 24 : 33;
    int SystemGraph => Dense ? 20 : 30;
    int NetworkTag => Dense ? 10 : 12;
    int SystemTag => Dense ? 24 : 29;

    static readonly string[] Names = ["Download", "Upload", "CPU", "Memory", "GPU", "VRAM"];
    static readonly string[] ShortNames = ["↓", "↑", "CPU", "RAM", "GPU", "VRAM"];
    static readonly Color[][] Palettes =
    [
        [Color.FromArgb(68, 223, 193), Color.FromArgb(103, 190, 255), Color.FromArgb(194, 156, 255), Color.FromArgb(255, 183, 113), Color.FromArgb(158, 224, 98), Color.FromArgb(255, 137, 176)],
        [Color.FromArgb(62, 224, 239), Color.FromArgb(132, 163, 255), Color.FromArgb(109, 211, 172), Color.FromArgb(250, 153, 198), Color.FromArgb(255, 209, 123), Color.FromArgb(200, 162, 255)],
        [Color.FromArgb(0, 217, 255), Color.FromArgb(255, 228, 72), Color.FromArgb(255, 132, 218), Color.FromArgb(113, 255, 116), Color.FromArgb(255, 151, 67), Color.FromArgb(151, 187, 255)]
    ];
    static readonly Color Dark = Color.FromArgb(18, 26, 38);
    static readonly Color Light = Color.FromArgb(246, 248, 252);
    static readonly Color Amber = Color.FromArgb(249, 153, 30);

    readonly Font small = new("Segoe UI", 10, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font compact = new("Segoe UI Semibold", 11, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font label = new("Segoe UI Semibold", 12, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font reading = new("Segoe UI Semibold", 16, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font title = new("Segoe UI Semibold", 22, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly StringFormat near = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near };
    readonly StringFormat far = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far };
    readonly Sampler sampler;
    readonly Readings data;
    const int GraphLeft = 23, GraphWidth = 276, FirstGraphTop = 84, GraphHeight = 38, RowHeight = 81;
    public static readonly Rectangle RangeButton = new(298, 18, 88, 25);
    // Serial number of the inspected sample, so the marker follows it as traces scroll.
    long inspected = -1;

    public bool Inspect(Point point)
    {
        int y = point.Y - FirstGraphTop;
        int index = y >= 0 && y < MetricCount * RowHeight && y % RowHeight <= GraphHeight
            ? data.IndexAt((point.X - GraphLeft) / (double)GraphWidth, Settings.Seconds) : -1;
        long serial = index < 0 ? -1 : data.Added - data.Count + index;
        if (serial == inspected) return false;
        inspected = serial;
        return true;
    }

    public Options Settings { get; set; } = new();
    public Color TaskbarColor { get; set; } = Dark;
    public Color StripBackground => Settings.Theme switch { 1 => Dark, 2 => Light, _ => TaskbarColor };
    int NetworkWidth => NetworkTag + (Dense ? 48 : 54) + (Settings.Graphs ? NetworkGraph + GraphGap : 0);
    int SystemWidth => SystemTag + (Dense ? 26 : 30) + (Settings.Graphs ? SystemGraph + GraphGap : 0);
    const int VramExtra = 7;
    int HardwareWidth => SystemWidth + (Dense ? ColumnGap + SystemWidth + VramExtra : 0);
    int DiskWidth => Settings.ShowDisks && Drives.Length > 0 ? (Settings.CompactMeters ? 24 : 53) : 0;
    int UsageWidth => Settings.ShowUsage ? (Settings.CompactMeters ? 43 : 96) : 0;
    public int StripWidth => 2 * StripInset + DiskWidth + UsageWidth + (Settings.Layout switch
    {
        1 => NetworkWidth,
        2 => HardwareWidth,
        _ => NetworkWidth + ColumnGap + HardwareWidth
    });

    public Plot(Sampler sampler)
    {
        this.sampler = sampler;
        data = sampler.History;
        near.FormatFlags |= StringFormatFlags.NoWrap;
        far.FormatFlags |= StringFormatFlags.NoWrap;
    }

    public void Draw(Graphics g, bool expanded, float scale)
    {
        var state = g.Save();
        try
        {
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using var brush = new SolidBrush(Color.Empty);
            int end = data.Count;
            int start = Math.Max(0, end - Settings.Seconds);
            if (expanded) DrawPanel(g, brush, start, end);
            else DrawStrip(g, brush, start, end);
        }
        finally { g.Restore(state); }
    }

    void DrawStrip(Graphics g, SolidBrush brush, int start, int end)
    {
        Color background = StripBackground;
        Color ink = Ink(background);
        Color rule = Mix(background, ink, .19);
        Color warning = Contrast(Amber, background, ink);
        brush.Color = background;
        g.FillRectangle(brush, 0, 0, StripWidth, StripHeight);

        int first = Settings.Layout == 2 ? 2 : 0;
        int last = Settings.Layout == 1 ? 2 : MetricCount;
        var font = Dense ? compact : label;
        using var divider = new Pen(rule);

        for (int metric = first; metric < last; metric++)
        {
            bool network = metric < 2;
            float x = StripInset + (!network && first == 0 ? NetworkWidth + ColumnGap : 0);
            if (metric >= 4) x += SystemWidth + ColumnGap;
            if (metric > first && metric % 2 == 0)
            {
                float line = x - ColumnGap / 2f;
                g.DrawLine(divider, line, 5, line, 31);
            }
            float y = 1 + 18 * (metric % 2);
            int extra = metric >= 4 ? VramExtra : 0;
            float width = network ? NetworkWidth : SystemWidth + extra;
            float tag = network ? NetworkTag : SystemTag + extra;
            Color accent = Accent(metric, background, ink);
            Text(g, brush, ShortNames[metric], font, accent, x, y, tag - 1);
            if (Settings.Graphs)
            {
                var box = new RectangleF(x + tag, y + 3, network ? NetworkGraph : SystemGraph, 11);
                Graph(g, metric, box, start, end, data.Scale(metric, Settings), accent, rule, warning, false);
                tag += box.Width + GraphGap;
            }
            Text(g, brush, Format(metric, Current(metric, end)), font, ink, x + tag, y, width - tag);
        }

        int left = StripWidth - StripInset - UsageWidth - DiskWidth;
        if (Settings.ShowDisks)
        {
            for (int i = 0; i < Drives.Length; i++)
            {
                float row = Math.Min(14, 32f / Drives.Length);
                float center = 18 + (i - (Drives.Length - 1) / 2f) * row;
                if (!Settings.CompactMeters)
                    Text(g, brush, Drives[i].ToString(), micro, ink, left + 4, center - 5);
                int offset = Settings.CompactMeters ? 4 : 14;
                Meter(g, brush, new RectangleF(left + offset, center - row / 2 + 1, DiskWidth - offset, row - 2),
                    sampler.Disks[Drives[i]], Accent(i, background, ink), rule);
            }
            left += DiskWidth;
        }
        if (Settings.ShowUsage)
        {
            int offset = Settings.CompactMeters ? 4 : 42;
            int width = (UsageWidth - offset - 3) / 2;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i < 3; i++)
            {
                int y = 3 + i * 11;
                var value = sampler.Usage.Values[i];
                if (!Settings.CompactMeters)
                    Text(g, brush, UsageMeters.Names[i], small, ink, left + 5, y - 3);
                var color = value.IsStale(now) ? warning : ProviderColor(i, background, ink);
                Meter(g, brush, new RectangleF(left + offset, y, width, 8), value.Five, color, rule);
                Meter(g, brush, new RectangleF(left + offset + width + 3, y, width, 8), value.Week, color, rule);
            }
        }
    }

    readonly Font micro = new("Segoe UI", 8, FontStyle.Bold, GraphicsUnit.Pixel);
    Color ProviderColor(int i, Color background, Color ink) => Accent(i switch { 0 => 0, 1 => 3, _ => 1 }, background, ink);

    static void Meter(Graphics g, SolidBrush brush, RectangleF box, double percent, Color color, Color track)
    {
        brush.Color = track;
        g.FillRectangle(brush, box);
        if (double.IsNaN(percent))
        {
            brush.Color = color;
            g.FillRectangle(brush, box.X + box.Width / 2 - 2, box.Y + box.Height / 2 - 1, 4, 2);
        }
        else if (percent > 0)
        {
            brush.Color = color;
            g.FillRectangle(brush, box.X, box.Y, Math.Max(1, box.Width * (float)percent / 100), box.Height);
        }
    }

    void DrawPanel(Graphics g, SolidBrush brush, int start, int end)
    {
        bool light = Ink(StripBackground) == Color.Black;
        Color background = light ? Light : Dark;
        Color card = light ? Color.White : Color.FromArgb(25, 36, 52);
        Color ink = Ink(card);
        Color muted = Contrast(Mix(card, ink, .56), card, ink);
        Color rule = Mix(card, ink, .15);
        Color warning = Contrast(Amber, card, ink);
        Color brand = Accent(0, background, ink);

        brush.Color = background;
        g.FillRectangle(brush, 0, 0, PanelWidth, PanelHeight);
        using var outline = new Pen(rule);
        g.DrawRectangle(outline, 0.5f, 0.5f, PanelWidth - 1, PanelHeight - 1);

        Rounded(g, brush, new RectangleF(14, 14, 32, 32), 8, Mix(background, brand, .20));
        using (var wave = new Pen(brand, 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(wave, 20, 32, 25, 32);
            g.DrawLine(wave, 25, 32, 28, 24);
            g.DrawLine(wave, 28, 24, 33, 36);
            g.DrawLine(wave, 33, 36, 36, 29);
            g.DrawLine(wave, 36, 29, 40, 29);
        }
        Text(g, brush, "Taskbar Tide", title, ink, 55, 8);
        int selected = inspected < 0 ? -1 : (int)(inspected - (data.Added - data.Count));
        bool inspecting = selected >= start && selected < end;
        int age = end - 1 - selected;
        string status = inspecting
            ? $"AT {data.TimeAt(selected):HH:mm:ss}   ·   {Math.Round((data.TimeAt(end - 1) - data.TimeAt(selected)).TotalSeconds):0} s ago"
            : "LIVE   ·   Hover a graph to inspect";
        Text(g, brush, status, small, inspecting ? brand : muted, 56, 37);
        Rounded(g, brush, RangeButton, 12, card, outline);
        Text(g, brush, $"Last {Settings.Seconds} s", label, ink, 308, 22);
        Text(g, brush, "›", label, brand, 374, 21);

        for (int metric = 0; metric < MetricCount; metric++)
        {
            float top = FirstGraphTop - 30 + metric * RowHeight;
            double current = inspecting ? data[metric, selected] : Current(metric, end);
            var axis = data.Scale(metric, Settings);
            bool clipped = axis.Clipped;
            Color accent = Accent(metric, card, ink);
            Rounded(g, brush, new RectangleF(13, top, 374, 76), 9, card, outline);
            Rounded(g, brush, new RectangleF(22, top + 11, 5, 11), 2, accent);
            Text(g, brush, Names[metric], label, ink, 33, top + 7);
            Text(g, brush, "Peak " + Format(metric, axis.Peak), small, muted, 101, top + 9, 106);
            if (clipped)
            {
                Rounded(g, brush, new RectangleF(213, top + 6, 50, 17), 5, Mix(card, warning, .14));
                Text(g, brush, "CLIPPED", small, warning, 219, top + 7);
            }
            string value = Format(metric, current);
            if (metric == 5 && !double.IsNaN(current))
                value = $"{sampler.Gpu.Capacity / 1073741824d * current / 100:0.0} / {sampler.Gpu.Capacity / 1073741824d:0.#} GiB  ·  {value}";
            Text(g, brush, value, reading, accent, 375, top + 4, clipped ? 103 : 165, true);

            var box = new RectangleF(GraphLeft, top + 30, GraphWidth, GraphHeight);
            Graph(g, metric, box, start, end, axis, accent, rule, warning, true);
            if (inspecting)
            {
                float x = box.Right - age * box.Width / (Settings.Seconds - 1);
                using var cursor = new Pen(Color.FromArgb(160, ink));
                g.DrawLine(cursor, x, box.Top, x, box.Bottom);
                if (!double.IsNaN(current))
                {
                    float y = box.Bottom - box.Height * (float)axis.Fraction(current);
                    brush.Color = card;
                    g.FillEllipse(brush, x - 4, y - 4, 8, 8);
                    brush.Color = accent;
                    g.FillEllipse(brush, x - 2.5f, y - 2.5f, 5, 5);
                }
            }
            Text(g, brush, Format(metric, axis.Ceiling), small, clipped ? warning : muted, 375, box.Top - 5, 68, true);
            Text(g, brush, Format(metric, (axis.Floor + axis.Ceiling) / 2), small, muted, 375, box.Top + box.Height / 2 - 5, 68, true);
            Text(g, brush, Format(metric, axis.Floor), small, axis.Floor > 0 ? accent : muted, 375, box.Bottom - 7, 68, true);
        }

        g.TranslateTransform(0, (MetricCount - 4) * RowHeight);
        Rounded(g, brush, new RectangleF(13, 379, 374, 44), 9, card, outline);
        Text(g, brush, "SESSION TRANSFERS", small, muted, 24, 383);
        Text(g, brush, "↓ Downloaded", label, Accent(0, card, ink), 24, 398);
        Text(g, brush, Readings.Amount(sampler.Downloaded), label, ink, 195, 398, 89, true);
        g.DrawLine(outline, 204, 398, 204, 416);
        Text(g, brush, "↑ Uploaded", label, Accent(1, card, ink), 214, 398);
        Text(g, brush, Readings.Amount(sampler.Uploaded), label, ink, 375, 398, 90, true);

        int y0 = 429;
        if (Settings.ShowDisks)
        {
            Rounded(g, brush, new RectangleF(13, y0, 374, 40), 9, card, outline);
            Text(g, brush, "DISK ACTIVE TIME   ·   LIVE", small, muted, 24, y0 + 3);
            if (Drives.Length == 0) Text(g, brush, "No drive counters available", label, muted, 24, y0 + 17);
            for (int i = 0; i < Drives.Length; i++)
            {
                int x = 24 + i * 91;
                Text(g, brush, $"{Drives[i]}:", label, Accent(i, card, ink), x, y0 + 17);
                Text(g, brush, Readings.Format(2, sampler.Disks[Drives[i]]), label, ink, x + 22, y0 + 17);
            }
            y0 += 46;
        }
        if (Settings.ShowUsage)
        {
            Rounded(g, brush, new RectangleF(13, y0, 374, 92), 9, card, outline);
            Text(g, brush, "USAGE   ·   USED", small, muted, 24, y0 + 5);
            Text(g, brush, "5 HOURS", small, muted, 156, y0 + 5);
            Text(g, brush, "WEEKLY", small, muted, 271, y0 + 5);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i < 3; i++)
            {
                int row = y0 + 23 + i * 22;
                var value = sampler.Usage.Values[i];
                Color color = ProviderColor(i, card, ink);
                Text(g, brush, UsageMeters.Names[i], label, color, 24, row);
                if (value.IsStale(now)) Text(g, brush, value.Checked == 0 ? "No data" : "Cached", small, warning, 83, row + 1);
                for (int j = 0; j < 2; j++)
                {
                    int x = 156 + j * 115;
                    double used = j == 0 ? value.Five : value.Week;
                    Meter(g, brush, new RectangleF(x, row + 5, 59, 6), used, color, rule);
                    Text(g, brush, Readings.Format(2, used), label, ink, x + 102, row, 37, true);
                }
            }
        }
    }

    double Current(int metric, int end) => end == 0 ? double.NaN : data[metric, end - 1];
    string Format(int metric, double value) => Readings.Format(metric, value, Settings.Bits);

    void Graph(Graphics g, int metric, RectangleF box, int start, int end, Readings.Axis axis, Color accent,
        Color rule, Color warning, bool grid)
    {
        using (var baseline = new Pen(rule))
        {
            g.DrawLine(baseline, box.Left, box.Bottom, box.Right, box.Bottom);
            if (grid)
            {
                g.DrawLine(baseline, box.Left, box.Top, box.Right, box.Top);
                float middle = box.Top + box.Height / 2;
                g.DrawLine(baseline, box.Left, middle, box.Right, middle);
                for (int i = 0; i <= 4; i++)
                {
                    float x = box.Left + box.Width * i / 4;
                    g.DrawLine(baseline, x, box.Top, x, box.Bottom);
                }
            }
        }
        if (start == end) return;

        using var line = new Pen(accent, grid ? 1.5f : 1.15f) { LineJoin = LineJoin.Round };
        using var fill = Settings.Filled
            ? new LinearGradientBrush(box, Color.FromArgb(96, accent), Color.FromArgb(13, accent), 90f)
            : null;
        using var trace = new GraphicsPath();
        using var area = Settings.Filled ? new GraphicsPath() : null;
        float step = box.Width / (Settings.Seconds - 1);
        float X(int index) => box.Right - (end - 1 - index) * step;
        PointF first = default, previous = default;
        int points = 0;

        void Finish()
        {
            if (points == 0) return;
            if (points == 1)
                g.DrawLine(line, Math.Max(box.Left, previous.X - 1), previous.Y, Math.Min(box.Right, previous.X + 1), previous.Y);
            else
            {
                if (area != null)
                {
                    area.AddLine(previous.X, previous.Y, previous.X, box.Bottom);
                    area.AddLine(previous.X, box.Bottom, first.X, box.Bottom);
                    area.CloseFigure();
                    g.FillPath(fill!, area);
                    area.Reset();
                }
                g.DrawPath(line, trace);
                trace.Reset();
            }
            points = 0;
        }

        for (int i = start; i < end; i++)
        {
            double sample = data[metric, i];
            if (double.IsNaN(sample)) { Finish(); continue; }
            var point = new PointF(X(i), box.Bottom - box.Height * (float)axis.Fraction(sample));
            if (points == 0) first = point;
            else
            {
                trace.AddLine(previous, point);
                area?.AddLine(previous, point);
            }
            previous = point;
            points++;
        }
        Finish();

        if (!axis.Clipped) return;
        using var marker = new Pen(warning, 2);
        for (int i = start; i < end; i++)
        {
            if (!(data[metric, i] > axis.Ceiling)) continue;
            int begin = i;
            while (i + 1 < end && data[metric, i + 1] > axis.Ceiling) i++;
            g.DrawLine(marker, Math.Max(box.Left, X(begin) - 1.5f), box.Top,
                Math.Min(box.Right, X(i) + 1.5f), box.Top);
        }
    }

    void Text(Graphics g, SolidBrush brush, string text, Font font, Color color, float x, float y,
        float width = 0, bool right = false)
    {
        brush.Color = color;
        var format = right ? far : near;
        if (width > 0)
        {
            float natural = g.MeasureString(text, font, PointF.Empty, near).Width;
            if (natural > width)
            {
                var state = g.Save();
                g.TranslateTransform(x, y);
                g.ScaleTransform(width / natural, 1);
                g.DrawString(text, font, brush, PointF.Empty, format);
                g.Restore(state);
                return;
            }
        }
        g.DrawString(text, font, brush, x, y, format);
    }

    static void Rounded(Graphics g, SolidBrush brush, RectangleF box, float radius, Color color, Pen? outline = null)
    {
        float d = radius * 2;
        using var path = new GraphicsPath();
        path.AddArc(box.Left, box.Top, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        brush.Color = color;
        g.FillPath(brush, path);
        if (outline != null) g.DrawPath(outline, path);
    }

    Color Accent(int metric, Color background, Color ink) => Contrast(Palettes[Settings.Palette][metric], background, ink);

    static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            double c = value / 255d;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return .2126 * Channel(color.R) + .7152 * Channel(color.G) + .0722 * Channel(color.B);
    }

    static Color Ink(Color background) => Luminance(background) > .179 ? Color.Black : Color.White;

    static Color Contrast(Color color, Color background, Color ink)
    {
        double baseLight = Luminance(background) + .05;
        for (int step = 0; step < 8; step++)
        {
            double light = Luminance(color) + .05;
            if (Math.Max(light, baseLight) >= 4.5 * Math.Min(light, baseLight)) return color;
            color = Mix(color, ink, .23);
        }
        return ink;
    }

    static Color Mix(Color a, Color b, double fraction) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * fraction),
        (int)Math.Round(a.G + (b.G - a.G) * fraction),
        (int)Math.Round(a.B + (b.B - a.B) * fraction));

    public void Dispose()
    {
        small.Dispose();
        compact.Dispose();
        micro.Dispose();
        label.Dispose();
        reading.Dispose();
        title.Dispose();
        near.Dispose();
        far.Dispose();
    }
}
