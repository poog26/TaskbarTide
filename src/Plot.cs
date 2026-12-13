using System.Drawing.Drawing2D;
using System.Drawing.Text;

internal sealed class Plot : IDisposable
{
    const int StripHeight = 36;
    const int PanelWidth = 400;
    const int PanelHeight = 436;
    const int StripInset = 5;
    const int ColumnGap = 6;

    static readonly string[] Names = ["Download", "Upload", "CPU", "Memory"];
    static readonly string[] ShortNames = ["↓", "↑", "CPU", "RAM"];
    static readonly Color[][] Palettes =
    [
        [Color.FromArgb(68, 223, 193), Color.FromArgb(103, 190, 255), Color.FromArgb(194, 156, 255), Color.FromArgb(255, 183, 113)],
        [Color.FromArgb(62, 224, 239), Color.FromArgb(132, 163, 255), Color.FromArgb(109, 211, 172), Color.FromArgb(250, 153, 198)],
        [Color.FromArgb(0, 217, 255), Color.FromArgb(255, 228, 72), Color.FromArgb(255, 132, 218), Color.FromArgb(113, 255, 116)]
    ];
    static readonly Color Dark = Color.FromArgb(18, 26, 38);
    static readonly Color Light = Color.FromArgb(246, 248, 252);
    static readonly Color Amber = Color.FromArgb(249, 153, 30);

    readonly Font small = new("Segoe UI", 10, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font label = new("Segoe UI Semibold", 12, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font reading = new("Segoe UI Semibold", 16, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font title = new("Segoe UI Semibold", 22, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly StringFormat near = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near };
    readonly StringFormat far = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far };
    readonly Sampler sampler;
    readonly Readings data;
    const int GraphLeft = 23, GraphWidth = 276, FirstGraphTop = 84, GraphHeight = 38, RowHeight = 81;
    public static readonly Rectangle RangeButton = new(298, 18, 88, 25);
    int inspectedAge = -1;

    public bool Inspect(Point point)
    {
        int y = point.Y - FirstGraphTop;
        int index = y >= 0 && y < 4 * RowHeight && y % RowHeight <= GraphHeight
            ? data.IndexAt((point.X - GraphLeft) / (double)GraphWidth, Settings.Seconds) : -1;
        int age = index < 0 ? -1 : data.Count - 1 - index;
        if (age == inspectedAge) return false;
        inspectedAge = age;
        return true;
    }

    public void AdvanceInspection()
    {
        // Keep the selected instant under inspection as the traces scroll left.
        if (inspectedAge >= 0 && ++inspectedAge >= Settings.Seconds) inspectedAge = -1;
    }

    public Options Settings { get; set; } = new();
    public Color TaskbarColor { get; set; } = Dark;
    public Color StripBackground => Settings.Theme switch { 1 => Dark, 2 => Light, _ => TaskbarColor };
    int NetworkWidth => Settings.Graphs ? 146 : 109;
    int SystemWidth => Settings.Graphs ? 112 : 68;
    public int StripWidth => 2 * StripInset + (Settings.Layout switch
    {
        1 => NetworkWidth,
        2 => SystemWidth,
        _ => NetworkWidth + ColumnGap + SystemWidth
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
        int last = Settings.Layout == 1 ? 2 : 4;
        if (Settings.Layout == 0)
        {
            using var divider = new Pen(rule);
            float dividerX = StripInset + NetworkWidth + ColumnGap / 2f;
            g.DrawLine(divider, dividerX, 5, dividerX, 31);
        }

        for (int metric = first; metric < last; metric++)
        {
            bool network = metric < 2;
            float x = StripInset + (!network && first == 0 ? NetworkWidth + ColumnGap : 0);
            float y = 1 + 18 * (metric % 2);
            float width = network ? NetworkWidth : SystemWidth;
            float tag = network ? 16 : 29;
            Color accent = Accent(metric, background, ink);
            Text(g, brush, ShortNames[metric], label, accent, x, y);
            if (Settings.Graphs)
            {
                var box = new RectangleF(x + tag, y + 3, network ? 33 : 30, 11);
                Graph(g, metric, box, start, end, data.Scale(metric, Settings), accent, rule, warning, false);
                tag += box.Width + 6;
            }
            Text(g, brush, Format(metric, Current(metric, end)), label, ink, x + width, y, width - tag, true);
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
        int selected = inspectedAge >= 0 ? end - 1 - inspectedAge : -1;
        bool inspecting = selected >= start;
        string status = inspecting ? $"AT {data.TimeAt(selected):HH:mm:ss}   ·   {inspectedAge} s ago" : "LIVE   ·   Hover a graph to inspect";
        Text(g, brush, status, small, inspecting ? brand : muted, 56, 37);
        Rounded(g, brush, RangeButton, 12, card, outline);
        Text(g, brush, $"Last {Settings.Seconds} s", label, ink, 308, 22);
        Text(g, brush, "›", label, brand, 374, 21);

        for (int metric = 0; metric < Names.Length; metric++)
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
            Text(g, brush, Format(metric, current), reading, accent, 375, top + 4, clipped ? 103 : 165, true);

            var box = new RectangleF(GraphLeft, top + 30, GraphWidth, GraphHeight);
            Graph(g, metric, box, start, end, axis, accent, rule, warning, true);
            if (inspecting)
            {
                float x = box.Right - inspectedAge * box.Width / (Settings.Seconds - 1);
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

        Rounded(g, brush, new RectangleF(13, 379, 374, 44), 9, card, outline);
        Text(g, brush, "SESSION TRANSFERS", small, muted, 24, 383);
        Text(g, brush, "↓ Downloaded", label, Accent(0, card, ink), 24, 398);
        Text(g, brush, Readings.Amount(sampler.Downloaded), label, ink, 195, 398, 89, true);
        g.DrawLine(outline, 204, 398, 204, 416);
        Text(g, brush, "↑ Uploaded", label, Accent(1, card, ink), 214, 398);
        Text(g, brush, Readings.Amount(sampler.Uploaded), label, ink, 375, 398, 90, true);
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
        label.Dispose();
        reading.Dispose();
        title.Dispose();
        near.Dispose();
        far.Dispose();
    }
}
