using System.Text.Json;

internal sealed record Options
{
    public int Theme { get; init; }
    public int Palette { get; init; }
    public int Layout { get; init; }
    public bool Graphs { get; init; } = true;
    public bool Filled { get; init; } = true;
    public bool Bits { get; init; }
    public bool Locked { get; init; }
    public bool HideFullscreen { get; init; } = true;
    public bool Startup { get; init; }
    public int ScaleMode { get; init; }
    public bool AllowNonzeroBaseline { get; init; }
    public double DownMbps { get; init; } = 100;
    public double UpMbps { get; init; } = 20;
    public string Adapter { get; init; } = "";
    public int Seconds { get; init; } = 60;

    public static Options Parse(string json)
    {
        Options value;
        try { value = JsonSerializer.Deserialize<Options>(json) ?? new(); }
        catch (JsonException) { return new(); }
        return value with
        {
            Theme = Math.Clamp(value.Theme, 0, 2),
            Palette = Math.Clamp(value.Palette, 0, 2),
            Layout = Math.Clamp(value.Layout, 0, 2),
            ScaleMode = Math.Clamp(value.ScaleMode, 0, 2),
            DownMbps = Math.Clamp(value.DownMbps, 0.01, 1_000_000),
            UpMbps = Math.Clamp(value.UpMbps, 0.01, 1_000_000),
            Adapter = value.Adapter ?? "",
            Seconds = value.Seconds is 30 or 60 or 120 ? value.Seconds : 60
        };
    }
}
