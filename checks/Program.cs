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
var auto = new Options();
var shared = auto with { ScaleMode = 1 };
var manual = auto with { ScaleMode = 2, DownMbps = 10, UpMbps = 0.25 };
history.Add(1_000_000, 230, 30, 40);
double high = history.Ceiling(0, auto);
Check(high > 1_000_000 && history.Ceiling(1, auto) is >= 230 and < 400, "independent auto scales and low rates");
Check(history.Ceiling(1, shared) == high && history.Ceiling(0, shared) == high, "shared automatic scale");
Check(history.Ceiling(0, manual) == 1_250_000 && history.Ceiling(1, manual) == 31_250, "manual decimal Mbps conversion");
for (int j = 0; j < 32; j++) history.Add(1000, 0, 31, 41);
Check(history.Ceiling(0, auto) < high / 100 && history.Peak(0, 60) == 1_000_000 && history.Peak(0, 30) == 1000, "spike decays without losing historical peak");
Check(history.Ceiling(0, manual) == 1_250_000 && history.Ceiling(2, manual) == 100, "fixed scale independent of history");
history.ClearNetwork();
Check(double.IsNaN(history.Peak(0, 120)) && history.Peak(2, 30) == 31, "adapter changes isolate network history");
history.Add(double.NaN, 0, 1, 2);
Check(history.Ceiling(0, auto) > 0 && history.Ceiling(1, auto) > 0, "missing and idle rates have usable axes");
Check(Format(0, 125_000, true) == "1.0 Mbps" && Amount(1048576) == "1.0 MiB", "bit rates and byte totals");
Check(Options.Parse(System.Text.Json.JsonSerializer.Serialize(manual)) == manual, "preferences round trip");
Check(Options.Parse("{broken") == auto && Options.Parse("{\"DownMbps\":0}").DownMbps == 0.01, "invalid settings recovery");
