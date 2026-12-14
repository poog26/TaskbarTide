using System.Net.NetworkInformation;
using static Readings;

void Check(bool ok, string scenario)
{
    if (!ok) throw new Exception(scenario);
    Console.WriteLine($"PASS  {scenario}");
}

Check(Rate(Delta(1200, 200), 2.5) == 400, "actual elapsed interval");
Check(Delta(5, 800) == 0, "adapter counter reset");
Check(Busy(10, 30, 20) == 80, "kernel includes idle time");
Check(double.IsNaN(Busy(0, 0, 0)), "empty CPU interval");
Check(Speed(0) == "0 B/s" && Speed(1024) == "1.0 KiB/s", "binary units");
Check(Speed(1048575) == "1.0 MiB/s", "rounding at unit boundary");
var history = new Readings();
for (int i = 0; i <= 120; i++) history.Add(i, 0, 0, 0);
Check(history.Count == 120 && history[0, 0] == 1 && history[0, 119] == 120, "rolling history order");
var defaults = new Options();
var graphics = new Readings();
for (int i = 0; i <= Capacity; i++) graphics.Add(0, 0, 0, 0, i % 100, 75);
graphics.ClearNetwork();
Check(graphics[4, 0] == 1 && graphics[4, 119] == 20 && graphics[5, 119] == 75, "GPU history survives wrap and adapter changes");
graphics.Add(0, 0, 0, 0);
Check(double.IsNaN(graphics[4, 119]) && graphics.Scale(5, defaults) == new Axis(0, 100, 75), "missing GPU samples leave gaps without changing VRAM scale");
Check(Options.NormalizeDrives("x:, D x, Z r, B") == "XDZR", "custom drive order, duplicate removal and four-drive limit");
Check(Options.Parse("{}").DriveLetters == "" && Options.NormalizeDrives("  ,  ") == "", "automatic drive discovery when no letters are set");
var auto = defaults with { AllowNonzeroBaseline = true };
var shared = auto with { ScaleMode = 1 };
var manual = auto with { ScaleMode = 2, DownMbps = 10, UpMbps = 0.25 };
history.Add(1_000_000, 230, 30, 40);
double high = history.Scale(0, auto).Ceiling;
Check(high > 1_000_000 && history.Scale(1, auto).Ceiling is >= 230 and < 400, "independent auto scales and low rates");
Check(history.Scale(1, shared).Ceiling == high && history.Scale(0, shared).Ceiling == high, "shared automatic scale");
Check(history.Scale(0, manual).Ceiling == 1_250_000 && history.Scale(1, manual).Ceiling == 31_250, "manual decimal Mbps conversion");
for (int j = 0; j < 32; j++) history.Add(1000, 0, 31, 41);
var shortWindow = auto with { Seconds = 30 };
Check(history.Scale(0, auto).Ceiling == high && history.Scale(0, shortWindow).Ceiling < high / 100, "spike retains headroom only while visible");
Check(history.Scale(0, shortWindow).Floor > 0 && history.Scale(0, auto).Floor == 0, "zoom follows selected window");
Check(history.Scale(0, manual).Ceiling == 1_250_000 && history.Scale(2, manual).Ceiling == 100, "fixed scale independent of history");
history.ClearNetwork();
Check(double.IsNaN(history.Scale(0, auto with { Seconds = 120 }).Peak) && history.Scale(2, shortWindow).Peak == 31, "adapter changes isolate network history");
history.Add(double.NaN, 0, 1, 2);
Check(history.Scale(0, auto).Ceiling > 0 && history.Scale(1, auto).Ceiling > 0, "missing and idle rates have usable axes");

var traffic = new Readings();
traffic.Add(double.NaN, double.NaN, 100, 95);
traffic.Add(581 * 1024, 4.8 * 1048576, 100, 95);
for (int j = 0; j < 58; j++)
    traffic.Add((j == 57 ? 531 : 400 + j % 50) * 1024, (j % 2 == 0 ? 95 : 31) * 1024, 100, 95);
var zeroBased = traffic.Scale(0, Options.Parse("{\"ScaleMode\":0}"));
Check(zeroBased.Floor == 0 && zeroBased.Fraction(zeroBased.Peak) <= 0.8, "existing preferences use zero with headroom until zoom is enabled");
var download = traffic.Scale(0, auto);
var upload = traffic.Scale(1, auto);
Check(download.Floor > 0 && download.Fraction(400 * 1024) > 0 && download.Fraction(581 * 1024) < 1 &&
    download.Fraction(581 * 1024) - download.Fraction(400 * 1024) > 0.6, "steady 400–581 KiB/s fills most of the graph without clipping");
Check(download.Fraction(download.Peak) <= 0.8 && upload.Floor == 0 && upload.Fraction(upload.Peak) <= 0.8,
    "zoomed and bursty traffic leave at least 20% headroom");
var common = traffic.Scale(0, shared);
Check(common.Ceiling == traffic.Scale(1, shared).Ceiling && common.Fraction(upload.Peak) <= 0.8,
    "larger upload spike sets shared headroom");
Check(traffic.Scale(1, manual).Clipped && traffic.Scale(1, manual).Fraction(upload.Peak) == 1,
    "manual ceilings still clip at the requested limit");
Check(traffic.IndexAt(0, 60) == 0 && traffic.IndexAt(1, 60) == 59 && traffic.IndexAt(0, 120) == -1,
    "history inspection skips empty space and reaches both endpoints");
Check(history.IndexAt(0, 30) == 90 && history.IndexAt(1, 30) == 119, "inspection follows the selected rolling window");
Check(traffic.Scale(0, shared).Floor == 0 && traffic.Scale(0, manual).Floor == 0, "shared and manual axes stay zero-based");
traffic.Add(0, 0, 100, 95);
Check(traffic.Scale(0, auto).Floor == 0, "real drop to idle restores zero immediately");
Check(Format(0, 125_000, true) == "1.0 Mbps" && Amount(1048576) == "1.0 MiB", "bit rates and byte totals");
Check(Options.Parse(System.Text.Json.JsonSerializer.Serialize(manual)) == manual, "preferences round trip");
Check(Options.Parse("{broken") == defaults && Options.Parse("{\"DownMbps\":0}").DownMbps == 0.01, "invalid settings recovery");

UsageWindow ParseUsage(string fields) => UsageWindow.Parse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
    $"<usage><checked>1000</checked><status>OK</status>{fields}</usage>")));
var usage = ParseUsage("<five_used>12.5</five_used><weekly_used>89</weekly_used>");
Check(usage.Five == 12.5 && usage.Week == 89 && !usage.IsStale(1100) && usage.IsStale(1601), "usage windows and cache expiry");
var missing = ParseUsage("<weekly_used>101</weekly_used>");
Check(double.IsNaN(missing.Five) && double.IsNaN(missing.Week), "missing or invalid quotas are not zero");

// Network adapter selection: each byte must be counted exactly once.
AdapterInfo Nic(string id, AdapterKind kind, bool addressed = true, NetworkInterfaceType type = NetworkInterfaceType.Ethernet,
    bool gateway = false, OperationalStatus status = OperationalStatus.Up) => new(id, id, status, type, addressed, gateway, kind);
string Pick(string selection, params AdapterInfo[] nics) => string.Join(",", NetworkAdapters.Choose(nics, selection));
AdapterInfo[] desktop =
[
    Nic("ethernet", AdapterKind.Hardware, gateway: true),
    Nic("wfp", AdapterKind.Filter, false), Nic("qos", AdapterKind.Filter, false), Nic("vbox", AdapterKind.Filter, false),
    Nic("wfp-native", AdapterKind.Filter, false),
    Nic("tailscale", AdapterKind.Virtual, type: (NetworkInterfaceType)53),
    Nic("miniport", AdapterKind.Virtual, false),
    Nic("loopback", AdapterKind.Virtual, type: NetworkInterfaceType.Loopback),
    Nic("wifi", AdapterKind.Hardware, false, NetworkInterfaceType.Wireless80211, status: OperationalStatus.Down)
];
Check(Pick("", desktop) == "ethernet", "automatic counts Ethernet once despite filter layers, VPN and loopback");
Check(Pick(NetworkAdapters.All, desktop) == "ethernet,tailscale", "All adds addressed virtual adapters but never filter layers");
Check(Pick("wfp", desktop) == "wfp" && Pick("wifi", desktop) == "", "explicit selection is honored and down adapters read nothing");
Check(Pick("", Nic("member", AdapterKind.Hardware, false), Nic("bridge", AdapterKind.Virtual, gateway: true),
    Nic("wifi", AdapterKind.Hardware, gateway: true)) == "member,wifi", "bridged or switched NIC still counts beside Wi-Fi");
Check(Pick("", Nic("vm-a", AdapterKind.Virtual), Nic("vm-b", AdapterKind.Virtual, gateway: true)) == "vm-b",
    "VM without hardware uses one adapter, preferring a gateway");
Check(Pick("", Nic("a", AdapterKind.Unknown), Nic("b", AdapterKind.Unknown, gateway: true), Nic("f", AdapterKind.Unknown, false)) == "b",
    "unclassified adapters fall back to one adapter rather than none or all");
Check(!NetworkAdapters.Listed(desktop[1]) && !NetworkAdapters.Listed(desktop[7]) && !NetworkAdapters.Listed(desktop[6]) &&
    NetworkAdapters.Listed(desktop[8]) && !NetworkAdapters.Listed(Nic("ghost", AdapterKind.Hardware, status: OperationalStatus.NotPresent)),
    "adapter list hides filters, loopback, unaddressed virtual and removed devices");
if (OperatingSystem.IsWindows())
{
    // Verify the hand-written MIB_IF_ROW2 offsets against .NET's own interface data.
    var table = NetworkAdapters.ReadTable();
    var nics = NetworkInterface.GetAllNetworkInterfaces();
    Check(table != null && nics.All(nic => !Guid.TryParse(nic.Id, out var g) || !table.TryGetValue(g, out var row) ||
        row.Type == (int)nic.NetworkInterfaceType) && nics.Count(nic => Guid.TryParse(nic.Id, out var g) && table.ContainsKey(g)) > 0,
        "MIB_IF_TABLE2 layout matches this Windows build");
}

// Sleep or a stalled UI thread leaves a gap instead of compressing hours into one second.
Check(Missed(1.02) == 0 && Missed(2.4) == 0 && Missed(5) == 4 && Missed(86400) == Capacity, "missed sample intervals");
var gap = new Readings();
gap.Add(1, 1, 1, 1);
gap.Pad(Missed(4));
gap.Add(2, 2, 2, 2);
Check(gap.Count == 5 && double.IsNaN(gap[0, 1]) && double.IsNaN(gap[2, 3]) && gap[0, 4] == 2 && gap.Added == 5 &&
    (gap.TimeAt(4) - gap.TimeAt(1)).TotalSeconds is > 2.5 and < 3.5, "gaps keep one-second spacing and timestamps");

// Saving the dialog only applies its own edits over changes made meanwhile.
var opened = new Options { Seconds = 60, Bits = false, Adapter = "" };
var edited = opened with { Bits = true };
var meanwhile = opened with { Seconds = 120 };
var saved = Options.Merge(opened, edited, meanwhile);
Check(saved.Seconds == 120 && saved.Bits && Options.Merge(opened, opened, meanwhile) == meanwhile,
    "settings dialog keeps a range change made in the history panel");
