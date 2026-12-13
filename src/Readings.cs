using System.Globalization;

internal sealed class Readings
{
    public const int Capacity = 120;
    readonly double[] envelope = new double[2];
    readonly double[,] values = new double[4, Capacity];
    int next;
    public int Count { get; private set; }
    public double this[int metric, int index] => values[metric, (next + Capacity - Count + index) % Capacity];

    public void Add(double down, double up, double cpu, double ram)
    {
        // Attack immediately, then halve the influence of an old spike every four samples.
        const double decay = 0.8408964152537145;
        envelope[0] = double.MaxNumber(down, envelope[0] * decay);
        envelope[1] = double.MaxNumber(up, envelope[1] * decay);
        values[0, next] = down;
        values[1, next] = up;
        values[2, next] = cpu;
        values[3, next] = ram;
        next = (next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    public void ClearNetwork()
    {
        Array.Clear(envelope);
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
        int valid = 0;
        for (int j = Math.Max(0, Count - options.Seconds); j < Count; j++)
        {
            double sample = this[metric, j];
            if (double.IsNaN(sample)) continue;
            peak = double.MaxNumber(peak, sample);
            low = Math.Min(low, sample);
            valid++;
        }

        if (metric >= 2) return new(0, 100, peak);
        if (options.ScaleMode == 2)
            return new(0, (metric == 0 ? options.DownMbps : options.UpMbps) * 125_000, peak);

        // Fit sustained traffic to its visible band. Leave room for small changes
        // without magnifying counter jitter into a full-height oscillation.
        if (options.ScaleMode == 0 && valid >= 4 && peak >= 128 && low >= peak / 2)
        {
            double padding = Math.Max((peak - low) * 0.1, peak * 0.05);
            double tick = Math.Pow(2, Math.Floor(Math.Log2(padding)));
            return new(Math.Floor((low - padding) / tick) * tick,
                Math.Ceiling((peak + padding) / tick) * tick, peak);
        }
        double rate = options.ScaleMode == 1 ? Math.Max(envelope[0], envelope[1]) : envelope[metric];
        // Stable steps with headroom, including low traffic on an otherwise idle adapter.
        double target = Math.Max(128, rate * 1.1);
        double step = Math.Pow(2, Math.Floor(Math.Log2(target)) - 2);
        return new(0, Math.Ceiling(target / step) * step, peak);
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
