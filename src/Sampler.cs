using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

internal sealed class Sampler
{
    public GpuActivity Gpu { get; } = new();
    public DiskActivity Disks { get; } = new();
    public UsageMeters Usage { get; } = new();
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Length, Load;
        public ulong Physical, Available, PageFile, FreePageFile, Virtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref Memory status);

    readonly Dictionary<string, (long Down, long Up)> previous = new();
    long timestamp;
    ulong idle, kernel, user;
    bool haveCpu;
    public Readings History { get; } = new();
    public double UsedGiB { get; private set; }
    public double TotalGiB { get; private set; }

    readonly HashSet<string> seen = new();
    public double Downloaded { get; private set; }
    public double Uploaded { get; private set; }
    public string Adapter { get; private set; } = "";

    public void SelectAdapter(string id)
    {
        if (id == Adapter) return;
        Adapter = id;
        previous.Clear();
        History.ClearNetwork();
        ResetTotals();
    }

    public void ResetTotals() => Downloaded = Uploaded = 0;

    public void Sample(Options options)
    {
        if (options.ShowDisks) Disks.Sample();
        if (options.ShowUsage) Usage.Refresh();
        long now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
        timestamp = now;
        double cpu = double.NaN, ram = double.NaN;
        bool valid = GetSystemTimes(out var i, out var k, out var u);
        if (valid && haveCpu) cpu = Readings.Busy(i - idle, k - kernel, u - user);
        (idle, kernel, user, haveCpu) = (i, k, u, valid);

        var memory = new Memory { Length = (uint)Marshal.SizeOf<Memory>() };
        if (GlobalMemoryStatusEx(ref memory))
        {
            TotalGiB = memory.Physical / 1073741824d;
            UsedGiB = (memory.Physical - memory.Available) / 1073741824d;
            ram = 100 * UsedGiB / TotalGiB;
        }

        double down = 0, up = 0;
        bool ready = false;
        seen.Clear();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (Adapter.Length > 0 ? nic.Id != Adapter :
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var stats = nic.GetIPStatistics();
                long received = stats.BytesReceived, sent = stats.BytesSent;
                seen.Add(nic.Id);
                if (previous.TryGetValue(nic.Id, out var last))
                {
                    down += Readings.Delta(received, last.Down);
                    up += Readings.Delta(sent, last.Up);
                    ready = true;
                }
                previous[nic.Id] = (received, sent);
            }
            if (previous.Count != seen.Count)
                foreach (var id in previous.Keys)
                    if (!seen.Contains(id)) previous.Remove(id);
        }
        catch (NetworkInformationException)
        {
            // An interface can disappear between enumeration and reading its counters.
            previous.Clear();
            ready = false;
        }
        if (ready)
        {
            Downloaded += down;
            Uploaded += up;
        }
        var (gpu, vram) = options.ShowGpu ? Gpu.Sample() : (double.NaN, double.NaN);
        History.Add(ready ? Readings.Rate(down, elapsed) : double.NaN,
            ready ? Readings.Rate(up, elapsed) : double.NaN, cpu, ram, gpu, vram);
    }
}
