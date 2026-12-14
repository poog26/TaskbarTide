using System.Runtime.InteropServices;

internal sealed class DiskActivity : IDisposable
{
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(nint source, nuint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhAddEnglishCounterW(nint query, string path, nuint user, out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")] static extern uint PdhGetRawCounterArrayW(nint counter, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);

    // PDH_FMT_COUNTERVALUE_ITEM_W and PDH_RAW_COUNTER_ITEM_W; only the names and
    // formatted values are read.
    [StructLayout(LayoutKind.Sequential)]
    struct CounterItem { public nint Name; public uint Status; public double Idle; }
    [StructLayout(LayoutKind.Sequential)]
    struct RawItem { public nint Name; public uint Status, TimeLow, TimeHigh; public long First, Second; public uint MultiCount; }
    const uint DoubleFormat = 0x200, MoreData = 0x800007D2;
    const string CounterPath = @"\PhysicalDisk(*)\% Idle Time";
    nint query, counter, buffer;
    uint capacity;
    long retryAt;
    readonly double[] active = new double[26];
    public string Detected { get; private set; } = "";
    public double this[char letter] => active[letter - 'A'];

    public DiskActivity() => Array.Fill(active, double.NaN);

    public void Sample()
    {
        Array.Fill(active, double.NaN);
        bool first = false;
        if (query == 0)
        {
            // Counters can be unavailable right after sign-in or while perf counters are rebuilt.
            if (Environment.TickCount64 < retryAt) return;
            if (PdhOpenQueryW(0, 0, out query) != 0 || PdhAddEnglishCounterW(query, CounterPath, 0, out counter) != 0)
            {
                Fail();
                return;
            }
            first = true;
        }
        if (PdhCollectQueryData(query) != 0)
        {
            if (first) Fail();
            return;
        }
        // Rates need two samples, but raw counters already name the drives, so the
        // strip has its final width from the first paint.
        uint result = Fill(first, out uint count);
        if (result != 0) return;
        int stride = first ? Marshal.SizeOf<RawItem>() : Marshal.SizeOf<CounterItem>();
        Span<bool> present = stackalloc bool[26];
        present.Clear();
        for (int i = 0; i < count; i++)
        {
            nint item = buffer + i * stride;
            if (Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) is not string name) continue;
            double idle = double.NaN;
            if (!first)
            {
                var value = Marshal.PtrToStructure<CounterItem>(item);
                if (value.Status <= 1) idle = value.Idle;
            }
            // A physical instance can contain multiple volume letters, e.g. "1 D: E:".
            for (int j = 1; j + 1 < name.Length; j++)
                if (name[j - 1] == ' ' && name[j + 1] == ':' && name[j] is >= 'A' and <= 'Z')
                {
                    int index = name[j] - 'A';
                    present[index] = true;
                    if (!double.IsNaN(idle)) active[index] = Math.Clamp(100 - idle, 0, 100);
                }
        }
        Span<char> letters = stackalloc char[4];
        int length = 0;
        for (int i = 0; i < present.Length && length < letters.Length; i++)
            if (present[i]) letters[length++] = (char)('A' + i);
        if (!letters[..length].SequenceEqual(Detected)) Detected = new string(letters[..length]);
    }

    uint Fill(bool raw, out uint count)
    {
        uint size = capacity;
        uint result = Read(raw, ref size, out count, buffer);
        if (result != MoreData) return result;
        if (capacity != 0)
        {
            size = 0;
            if (Read(raw, ref size, out _, 0) != MoreData) return result;
        }
        buffer = buffer == 0 ? Marshal.AllocHGlobal((nint)size) : Marshal.ReAllocHGlobal(buffer, (nint)size);
        capacity = size;
        return Read(raw, ref size, out count, buffer);
    }

    uint Read(bool raw, ref uint size, out uint count, nint target) => raw
        ? PdhGetRawCounterArrayW(counter, ref size, out count, target)
        : PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out count, target);

    void Fail()
    {
        Close();
        retryAt = Environment.TickCount64 + 15000;
    }

    void Close()
    {
        if (query != 0) PdhCloseQuery(query);
        Marshal.FreeHGlobal(buffer);
        query = counter = buffer = 0;
        capacity = 0;
    }

    public void Dispose()
    {
        Close();
        retryAt = 0;
        Array.Fill(active, double.NaN);
    }
}
