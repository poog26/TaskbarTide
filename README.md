# Taskbar Tide

A two-row Windows monitor for **download, upload, CPU and memory**. Each reading has a tiny graph so you can tell a spike from a trend without opening Task Manager.

![Compact strip with four live readings and sparklines](images/strip.png)

[Download the Windows x64 preview](https://github.com/poog26/TaskbarTide/releases/tag/v0.1.0) · [Report a bug](https://github.com/poog26/TaskbarTide/issues)

## Get started

1. Save `TaskbarTide.exe` somewhere you want to keep it and run it. The Windows 11 x64 preview is self-contained and unsigned. Windows may show a SmartScreen prompt; compare the SHA-256 hash with the release notes or build from source.
2. Drag the strip from above the taskbar onto an empty stretch of the taskbar. Drag up to float it again. Tide remembers the position.
3. Click the strip for history and session totals. Click again or click the chart to close it. Right-click the strip or tray icon for **Settings**, placement options, resetting totals, Task Manager and Exit.
4. Hover a graph to inspect all four readings at the same timestamp. The marker follows that sample as the graphs scroll. Move off the graph to return to live readings. Click the **Last … s** button to cycle through 30, 60 and 120 seconds and save that range.

![One minute of history with network peaks, CPU and physical memory usage](images/history.png)

## Settings

Right-click → **Settings** to preview the strip before saving. You can also launch a stopped copy with `--settings`.

- **Appearance:** show everything, network only or system only. Choose the palette, line or filled graphs, or turn strip graphs off. The default background samples a small patch of the adjacent taskbar every five seconds. It matches the local color, not the Windows blur effect. Use light or dark mode for a fixed background.
- **Network:** choose one adapter or the combined traffic of all active non-loopback, non-tunnel interfaces. Changing adapters clears network history and session totals. Rate labels can use binary bytes/s or decimal bits/s.
- **History:** choose 30, 60 or 120 seconds. Session totals cover the time since launch, adapter change or the last reset, not just the visible graph.
- **Behavior:** lock dragging, hide the strip over full-screen apps or start at sign-in. Startup is off by default.

### Choosing a network scale

![Network settings with a live preview and separate manual limits](images/settings.png)

**Adaptive per direction** starts both graphs at zero by default. In **Settings → Network**, enable **Allow a nonzero baseline for steady traffic** to zoom in on sustained rates. The lower label is highlighted when the baseline rises above zero. Bursty traffic still starts at zero.

**Shared adaptive** keeps both directions on the same zero-based scale. Both adaptive modes leave at least 20% of the chart above the largest visible reading. A spike stops affecting the scale when it leaves the displayed window.

**Manual** sets separate ceilings in decimal Mbps, regardless of the display units. For a 100/20 Mbps connection, enter 100 for download and 20 for upload. Only the chart is capped; readings, peaks and totals still reflect the measured traffic.

## How it fits

Tide is an independent overlay, not an Explorer extension. **It does not reserve space or move your taskbar icons.** If an icon slides underneath it, drag Tide aside or choose **Move above taskbar** from its tray menu. This preview targets a bottom taskbar on the primary display. If the work area doesn't leave enough room (including auto-hide), Tide floats above the bottom edge. `--left` starts it at the left edge for that launch.

## What the numbers mean

- Virtual adapters can count traffic twice. Select your physical adapter to avoid double counting. This isn't an ISP usage meter.
- CPU is non-idle time. Memory is physical RAM in use. Both graphs run from 0 to 100%.
- Tide keeps the most recent 120 samples in memory, sampling about once a second. A dash means there's no valid reading yet. It doesn't inspect packets, send telemetry or save a usage log.

To remove Tide, disable start at sign-in if enabled, exit from the tray and delete the executable. Preferences live in `HKEY_CURRENT_USER\Software\TaskbarTide`. The optional startup entry is `TaskbarTide` in the current user's `Software\Microsoft\Windows\CurrentVersion\Run` key.

## Build and contribute

On Windows with the .NET 8 SDK, from the repository root:

```powershell
dotnet run --project checks -c Release
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
.\publish\TaskbarTide.exe
```

Exit any running copy first. The checks exercise counter resets, interval timing, CPU math, formatting and history rollover. For UI changes, try both floating and docked positions and open the history panel. In bug reports please include Windows version, display scaling and taskbar auto-hide state. Crop screenshots to the widget.

[MIT](LICENSE)
