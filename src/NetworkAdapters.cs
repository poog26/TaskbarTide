using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

internal sealed class NetworkAdapters
{
    // Windows SDK netioapi.h: MIB_IF_ROW2, including the two WCHAR[257]
    // strings and physical addresses before InterfaceAndOperStatusFlags.
    [StructLayout(LayoutKind.Explicit, Size = 1352)]
    struct InterfaceRow
    {
        [FieldOffset(0)] public ulong Luid;
        [FieldOffset(1152)] public byte Flags;
    }

    [DllImport("iphlpapi.dll")]
    static extern uint ConvertInterfaceGuidToLuid(in Guid guid, out ulong luid);
    [DllImport("iphlpapi.dll")]
    static extern uint GetIfEntry2(ref InterfaceRow row);

    readonly Dictionary<string, bool> hardware = new();

    bool IsHardware(string id)
    {
        if (hardware.TryGetValue(id, out bool physical)) return physical;
        if (!Guid.TryParse(id, out var guid) || ConvertInterfaceGuidToLuid(guid, out var luid) != 0) return false;
        var row = new InterfaceRow { Luid = luid };
        if (GetIfEntry2(ref row) != 0) return false;
        return hardware[id] = (row.Flags & 3) == 1; // HardwareInterface, not FilterInterface
    }

    public const string All = "all";
    // .NET also enumerates unaddressed NDIS filter layers that mirror the
    // physical adapter's byte counters, sometimes several times per packet.
    public static bool Addressed(NetworkInterface nic) => nic.GetIPProperties().UnicastAddresses.Count > 0;

    public IEnumerable<NetworkInterface> Select(NetworkInterface[] interfaces, string selection)
    {
        NetworkInterface? fallback = null;
        bool found = false;
        foreach (var nic in interfaces)
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (selection.Length != 0 && selection != All)
            {
                if (selection == nic.Id) yield return nic;
                continue;
            }
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel || !Addressed(nic)) continue;
            if (selection == All) { yield return nic; continue; }
            if (IsHardware(nic.Id))
            {
                found = true;
                yield return nic;
            }
            else if (!found && (fallback == null || fallback.GetIPProperties().GatewayAddresses.Count == 0))
                fallback = nic;
        }
        // A VM may expose no hardware interface. Use one adapter, never stack layers.
        if (!found && fallback != null) yield return fallback;
    }
}
