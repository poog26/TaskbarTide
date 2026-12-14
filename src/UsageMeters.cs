using System.Globalization;
using System.Xml;
using System.Xml.Linq;

internal readonly record struct UsageWindow(double Five, double Week, long Checked, bool Stale)
{
    public static UsageWindow Empty => new(double.NaN, double.NaN, 0, true);
    public bool IsStale(long now) => Stale || now - Checked > 600;

    public static UsageWindow Parse(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { MaxCharactersInDocument = 16384 });
        var root = XElement.Load(reader);
        string Field(string key) => root.Element(key)?.Value ?? "";
        if (root.Name != "usage" || Field("status") is not ("OK" or "STALE") ||
            !long.TryParse(Field("checked"), out long time) || time <= 0) return Empty;
        double Percent(string key) => double.TryParse(Field(key), NumberStyles.Float, CultureInfo.InvariantCulture,
            out double value) && value is >= 0 and <= 100 ? value : double.NaN;
        return new(Percent("five_used"), Percent("weekly_used"), time, Field("status") != "OK");
    }
}

internal sealed class UsageMeters
{
    static readonly string[] Files = ["codex", "claude", "antigravity"];
    public static readonly string[] Names = ["Codex", "Claude", "Gemini"];
    static readonly string LocalPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TaskbarTide", "Usage");
    static readonly string RainmeterPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Rainmeter", "Skins", "UsageGlance");
    public static bool Available { get; } = Directory.Exists(LocalPath) || Directory.Exists(RainmeterPath);
    public UsageWindow[] Values { get; } = [UsageWindow.Empty, UsageWindow.Empty, UsageWindow.Empty];
    long nextRead;

    public void Refresh()
    {
        if (Environment.TickCount64 < nextRead) return;
        nextRead = Environment.TickCount64 + 15000;
        bool local = Directory.Exists(LocalPath);
        for (int i = 0; i < Files.Length; i++)
        {
            if (local)
            {
                Values[i] = Read(LocalPath, Files[i] + ".xml");
                continue;
            }
            var a = Read(RainmeterPath, Files[i] + "-a.txt");
            var b = Read(RainmeterPath, Files[i] + "-b.txt");
            Values[i] = a.Checked > b.Checked || (a.Checked == b.Checked && a.Stale) ? a : b;
        }
    }

    static UsageWindow Read(string directory, string file)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(directory, file), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return UsageWindow.Parse(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            // The alternate snapshot may still be complete while Rainmeter writes this one.
            return UsageWindow.Empty;
        }
    }
}
