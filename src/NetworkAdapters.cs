using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

internal enum AdapterKind { Unknown, Hardware, Filter, Virtual }

internal readonly record struct AdapterInfo(string Id, string Name, OperationalStatus Status, NetworkInterfaceType Type,
    bool Addressed, bool Gateway, AdapterKind Kind)
{
    public bool Up => Status == OperationalStatus.Up;
    // Loopback, tunnels and NDIS filter layers never carry separate traffic worth counting.
    public bool Layered => Type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel || Kind == AdapterKind.Filter;
}

internal sealed class NetworkAdapters
{
    public const string All = "all";

    // Windows SDK netioapi.h: MIB_IF_TABLE2 holds NumEntries, then 8-byte aligned
    // MIB_IF_ROW2 entries. The checks verify these offsets against .NET's own view.
    public const int RowSize = 1352, TableHeader = 8, GuidOffset = 12, TypeOffset = 1128, FlagsOffset = 1152;

    [DllImport("iphlpapi.dll")] static extern uint GetIfTable2(out nint table);
    [DllImport("iphlpapi.dll")] static extern void FreeMibTable(nint table);

    readonly Dictionary<Guid, AdapterKind> kinds = new();
    long nextLookup;

    /// <summary>True while Windows refuses to report which interfaces are hardware.</summary>
    public bool ClassificationFailed { get; private set; }

    public static Dictionary<Guid, (AdapterKind Kind, int Type)>? ReadTable()
    {
        if (GetIfTable2(out nint table) != 0) return null;
        try
        {
            int count = Marshal.ReadInt32(table);
            var rows = new Dictionary<Guid, (AdapterKind, int)>(count);
            for (int i = 0; i < count; i++)
            {
                nint row = table + TableHeader + i * RowSize;
                byte flags = Marshal.ReadByte(row + FlagsOffset); // bit 0 HardwareInterface, bit 1 FilterInterface
                var kind = (flags & 2) != 0 ? AdapterKind.Filter : (flags & 1) != 0 ? AdapterKind.Hardware : AdapterKind.Virtual;
                rows[Marshal.PtrToStructure<Guid>(row + GuidOffset)] = (kind, Marshal.ReadInt32(row + TypeOffset));
            }
            return rows;
        }
        finally { FreeMibTable(table); }
    }

    AdapterKind KindOf(string id)
    {
        if (!Guid.TryParse(id, out var guid)) return AdapterKind.Unknown;
        if (kinds.TryGetValue(guid, out var kind)) return kind;
        // New adapter or an earlier failure: refresh, but never more than every five seconds.
        if (Environment.TickCount64 < nextLookup) return AdapterKind.Unknown;
        nextLookup = Environment.TickCount64 + 5000;
        var table = ReadTable();
        ClassificationFailed = table == null;
        if (table == null) return AdapterKind.Unknown;
        foreach (var (key, value) in table) kinds[key] = value.Kind;
        return kinds.TryGetValue(guid, out kind) ? kind : AdapterKind.Unknown;
    }

    public AdapterInfo Describe(NetworkInterface nic)
    {
        var properties = nic.GetIPProperties();
        return new(nic.Id, nic.Name, nic.OperationalStatus, nic.NetworkInterfaceType,
            properties.UnicastAddresses.Count > 0, properties.GatewayAddresses.Count > 0, KindOf(nic.Id));
    }

    /// <summary>Adapters worth offering in Settings: present, not a filter or loopback layer.</summary>
    public static bool Listed(AdapterInfo nic) =>
        nic.Status != OperationalStatus.NotPresent && !nic.Layered && (nic.Addressed || nic.Kind == AdapterKind.Hardware);

    public IEnumerable<NetworkInterface> Select(NetworkInterface[] interfaces, string selection)
    {
        var up = interfaces.Where(nic => nic.OperationalStatus == OperationalStatus.Up).ToArray();
        if (selection.Length != 0 && selection != All) return up.Where(nic => nic.Id == selection);
        var chosen = Choose(up.Select(Describe).ToArray(), selection).ToHashSet();
        return up.Where(nic => chosen.Contains(nic.Id));
    }

    public static IEnumerable<string> Choose(IReadOnlyList<AdapterInfo> adapters, string selection)
    {
        if (selection.Length != 0 && selection != All)
            return adapters.Where(a => a.Up && a.Id == selection).Select(a => a.Id);
        // .NET also enumerates unaddressed NDIS filter layers that mirror the physical
        // adapter's counters, so All still requires an address.
        var addressed = adapters.Where(a => a.Up && !a.Layered && a.Addressed).ToList();
        if (selection == All) return addressed.Select(a => a.Id);

        // Physical adapters carry every byte that reaches the wire exactly once, including
        // when they are unaddressed members of a bridge, team or Hyper-V external switch
        // whose addressed virtual adapter sits on top.
        var hardware = adapters.Where(a => a.Up && !a.Layered && a.Kind == AdapterKind.Hardware).Select(a => a.Id).ToList();
        if (hardware.Count > 0) return hardware;

        // A VM, or Windows refusing to classify adapters: use one adapter, never stack layers.
        var fallback = addressed.FirstOrDefault(a => a.Gateway);
        if (fallback.Id == null) fallback = addressed.FirstOrDefault();
        return fallback.Id == null ? [] : [fallback.Id];
    }
}
