using System.Runtime.InteropServices;

internal sealed class DiskActivity : IDisposable
{
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(nint source, nuint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint PdhAddEnglishCounterW(nint query, string path, nuint user, out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);

    [StructLayout(LayoutKind.Sequential)]
    struct CounterItem { public nint Name; public uint Status; public double Idle; }
    const uint DoubleFormat = 0x200, MoreData = 0x800007D2;
    nint query, counter, buffer;
    uint capacity;
    readonly double[] active = new double[26];
    public string Detected { get; private set; } = "";
    public double this[char letter] => active[letter - 'A'];

    public DiskActivity() => Array.Fill(active, double.NaN);

    public void Sample()
    {
        Array.Fill(active, double.NaN);
        if (query == 0)
        {
            if (PdhOpenQueryW(0, 0, out query) != 0) return;
            if (PdhAddEnglishCounterW(query, @"\PhysicalDisk(*)\% Idle Time", 0, out counter) != 0) return;
            PdhCollectQueryData(query); // Two samples are required for an interval.
            return;
        }
        if (counter == 0 || PdhCollectQueryData(query) != 0) return;
        uint size = capacity;
        uint result = PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out uint count, buffer);
        if (result == MoreData)
        {
            if (capacity != 0)
            {
                size = 0;
                if (PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out _, 0) != MoreData) return;
            }
            buffer = buffer == 0 ? Marshal.AllocHGlobal((nint)size) : Marshal.ReAllocHGlobal(buffer, (nint)size);
            capacity = size;
            result = PdhGetFormattedCounterArrayW(counter, DoubleFormat, ref size, out count, buffer);
        }
        if (result != 0) return;
        Span<bool> present = stackalloc bool[26];
        present.Clear();
        for (int i = 0; i < count; i++)
        {
            var item = Marshal.PtrToStructure<CounterItem>(buffer + i * Marshal.SizeOf<CounterItem>());
            if (Marshal.PtrToStringUni(item.Name) is not string name) continue;
            // A physical instance can contain multiple volume letters, e.g. "1 D: E:".
            for (int j = 1; j + 1 < name.Length; j++)
                if (name[j - 1] == ' ' && name[j + 1] == ':' && name[j] is >= 'A' and <= 'Z')
                {
                    int index = name[j] - 'A';
                    present[index] = true;
                    if (item.Status <= 1) active[index] = Math.Clamp(100 - item.Idle, 0, 100);
                }
        }
        Span<char> letters = stackalloc char[4];
        int length = 0;
        for (int i = 0; i < present.Length && length < letters.Length; i++)
            if (present[i]) letters[length++] = (char)('A' + i);
        if (!letters[..length].SequenceEqual(Detected)) Detected = new string(letters[..length]);
    }

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        Marshal.FreeHGlobal(buffer);
        query = counter = buffer = 0;
        capacity = 0;
        Array.Fill(active, double.NaN);
    }
}
