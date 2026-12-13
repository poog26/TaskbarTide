using static Readings;

void Check(bool ok, string scenario)
{
    if (!ok) throw new Exception(scenario);
    Console.WriteLine($"PASS  {scenario}");
}

Check(Rate(1200, 200, 2.5) == 400, "actual elapsed interval");
Check(Rate(5, 800, 1) == 0, "adapter counter reset");
Check(Busy(10, 30, 20) == 80, "kernel includes idle time");
Check(double.IsNaN(Busy(0, 0, 0)), "empty CPU interval");
Check(Speed(0) == "0 B/s" && Speed(1024) == "1.0 KiB/s", "binary units");
Check(Speed(1048575) == "1.0 MiB/s", "rounding at unit boundary");
var history = new Readings();
for (int i = 0; i <= 60; i++) history.Add(i, 0, 0, 0);
Check(history.Count == 60 && history[0, 0] == 1 && history[0, 59] == 60, "rolling history order");
