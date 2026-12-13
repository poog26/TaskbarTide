using System.Globalization;

internal sealed class Readings
{
    public const int Capacity = 60;
    readonly double[,] values = new double[4, Capacity];
    int next;
    public int Count { get; private set; }
    public double this[int metric, int index] => values[metric, (next + Capacity - Count + index) % Capacity];

    public void Add(double down, double up, double cpu, double ram)
    {
        values[0, next] = down;
        values[1, next] = up;
        values[2, next] = cpu;
        values[3, next] = ram;
        next = (next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    public static double Rate(long current, long previous, double seconds) =>
        Math.Max(0, current - previous) / seconds;

    // GetSystemTimes counts idle ticks as part of kernel time.
    public static double Busy(ulong idle, ulong kernel, ulong user) =>
        Math.Clamp(100 - 100d * idle / (kernel + user), 0, 100);

    static readonly string[] Units = ["B/s", "KiB/s", "MiB/s", "GiB/s", "TiB/s"];
    public static string Speed(double value)
    {
        int unit = 0;
        while (value >= 1023.5 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return value.ToString(unit == 0 || value >= 10 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + Units[unit];
    }

    public static string Format(int metric, double value) => double.IsNaN(value) ? "—" :
        metric < 2 ? Speed(value) : $"{value:0}%";
}
