using System.Runtime.InteropServices;

internal sealed class GpuActivity : IDisposable
{
    // NVML's GPU rate measures kernel busy time. Its memory rate is bandwidth
    // activity, so use the separate memory counters for VRAM occupancy.
    [StructLayout(LayoutKind.Sequential)]
    struct Rates { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)]
    struct Memory { public ulong Total, Free, Used; }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(nint device, out Rates rates);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(nint device, out Memory memory);

    nint device;
    bool initialized, unsupported;
    long retryAt;
    int failures;
    public bool Available { get; private set; }
    public ulong Capacity { get; private set; }

    public (double Compute, double Vram) Sample()
    {
        double compute = double.NaN, vram = double.NaN;
        if (unsupported || Environment.TickCount64 < retryAt) return (compute, vram);
        try
        {
            if (!initialized) initialized = nvmlInit_v2() == 0;
            if (initialized && (device != 0 || nvmlDeviceGetHandleByIndex_v2(0, out device) == 0))
            {
                if (nvmlDeviceGetUtilizationRates(device, out var rates) == 0 && rates.Gpu <= 100)
                    compute = rates.Gpu;
                if (nvmlDeviceGetMemoryInfo(device, out var memory) == 0 && memory.Total > 0 && memory.Used <= memory.Total)
                {
                    Capacity = memory.Total;
                    vram = 100d * memory.Used / memory.Total;
                }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            unsupported = true;
            Available = false;
        }
        if (double.IsNaN(compute) && double.IsNaN(vram))
        {
            Dispose();
            retryAt = Environment.TickCount64 + 15000;
            // Tolerate one transient failure; after the retry also fails (driver removed,
            // eGPU unplugged) return the strip to the four-metric layout until NVML recovers.
            if (++failures >= 2) Available = false;
        }
        else
        {
            failures = 0;
            Available = true;
        }
        return (compute, vram);
    }

    public void Dispose()
    {
        if (initialized) nvmlShutdown();
        initialized = false;
        device = 0;
    }
}
