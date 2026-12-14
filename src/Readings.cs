using System.Globalization;

internal sealed class Readings
{
    public const int Capacity = 120;
    readonly DateTime[] timestamps = new DateTime[Capacity];
    readonly double[,] values = new double[6, Capacity];
    int next;
    public int Count { get; private set; }
    /// <summary>Samples ever added, so a sample keeps its identity as the window scrolls.</summary>
    public long Added { get; private set; }
    int Slot(int index) => (next + Capacity - Count + index) % Capacity;
    public double this[int metric, int index] => values[metric, Slot(index)];
    public DateTime TimeAt(int index) => timestamps[Slot(index)];

    public int IndexAt(double fraction, int seconds)
    {
        if (fraction < 0 || fraction > 1) return -1;
        int age = (int)Math.Round((1 - fraction) * (seconds - 1));
        return age < Count ? Count - 1 - age : -1;
    }

    public void Add(double down, double up, double cpu, double ram, double gpu = double.NaN, double vram = double.NaN) =>
        Add(DateTime.Now, down, up, cpu, ram, gpu, vram);

    /// <summary>Whole sample intervals skipped when <paramref name="elapsed"/> seconds passed since the last sample.</summary>
    public static int Missed(double elapsed) => elapsed > 2.5 ? Math.Min(Capacity, (int)Math.Round(elapsed) - 1) : 0;

    /// <summary>Insert empty samples, one second apart, that end just before now.</summary>
    public void Pad(int count)
    {
        var now = DateTime.Now;
        for (int i = count; i > 0; i--)
            Add(now.AddSeconds(-i), double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
    }

    void Add(DateTime time, double down, double up, double cpu, double ram, double gpu, double vram)
    {
        timestamps[next] = time;
        values[0, next] = down;
        values[1, next] = up;
        values[2, next] = cpu;
        values[3, next] = ram;
        values[4, next] = gpu;
        values[5, next] = vram;
        next = (next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
        Added++;
    }

    public void ClearNetwork()
    {
        for (int m = 0; m < 2; m++)
            for (int j = 0; j < Count; j++) values[m, j] = double.NaN;
    }

    public readonly record struct Axis(double Floor, double Ceiling, double Peak)
    {
        public bool Clipped => Peak > Ceiling;
        public double Fraction(double sample) => Math.Clamp((sample - Floor) / (Ceiling - Floor), 0, 1);
    }

    public Axis Scale(int metric, Options options)
    {
        double peak = double.NaN, low = double.PositiveInfinity;
        bool shared = metric < 2 && options.ScaleMode == 1;
        double otherPeak = 0;
        int valid = 0;
        for (int j = Math.Max(0, Count - options.Seconds); j < Count; j++)
        {
            if (shared) otherPeak = double.MaxNumber(otherPeak, this[1 - metric, j]);
            double sample = this[metric, j];
            if (double.IsNaN(sample)) continue;
            peak = double.MaxNumber(peak, sample);
            low = Math.Min(low, sample);
            valid++;
        }

        if (metric >= 2) return new(0, 100, peak);
        if (options.ScaleMode == 2)
            return new(0, (metric == 0 ? options.DownMbps : options.UpMbps) * 125_000, peak);

        // Zoom sustained traffic without magnifying counter jitter.
        double floor = 0;
        if (options.AllowNonzeroBaseline && !shared && valid >= 4 && peak >= 128 && low >= peak / 2)
        {
            double padding = Math.Max((peak - low) * 0.1, peak * 0.05);
            double tick = Math.Pow(2, Math.Floor(Math.Log2(padding)));
            floor = Math.Floor((low - padding) / tick) * tick;
        }

        // Reserve the upper fifth of the displayed span, not of the absolute rate.
        // Round outwards so even a spike at the left edge stays below the gridline.
        double highest = double.MaxNumber(peak, otherPeak);
        double span = Math.Max(128, (highest - floor) / 0.8);
        double step = Math.Pow(2, Math.Floor(Math.Log2(span)) - 4);
        return new(floor, floor + Math.Ceiling(span / step) * step, peak);
    }

    public static long Delta(long current, long previous) => Math.Max(0, current - previous);

    public static double Rate(double bytes, double seconds) => bytes / seconds;

    // GetSystemTimes counts idle ticks as part of kernel time.
    public static double Busy(ulong idle, ulong kernel, ulong user) =>
        Math.Clamp(100 - 100d * idle / (kernel + user), 0, 100);

    static readonly string[] Units = ["B/s", "KiB/s", "MiB/s", "GiB/s", "TiB/s"];
    static readonly string[] BitUnits = ["bps", "kbps", "Mbps", "Gbps", "Tbps"];
    static readonly string[] AmountUnits = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
    public static string Speed(double value) => Quantity(value, Units, 1024);
    public static string Amount(double bytes) => Quantity(bytes, AmountUnits, 1024);

    static string Quantity(double value, string[] units, int radix)
    {
        int unit = 0;
        while (value >= radix - 0.5 && unit < units.Length - 1)
        {
            value /= radix;
            unit++;
        }
        return value.ToString(unit == 0 || value >= 10 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    public static string Format(int metric, double value, bool bits = false) => double.IsNaN(value) ? "—" :
        metric >= 2 ? $"{value:0}%" : bits ? Quantity(value * 8, BitUnits, 1000) : Speed(value);
}
