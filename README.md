# Taskbar Tide

A two-row Windows monitor for **download, upload, CPU and memory**. Each reading has a tiny graph so you can tell a spike from a trend without opening Task Manager.

![Compact strip with four live readings and sparklines](images/strip.png)

[Download the Windows x64 preview](https://github.com/poog26/TaskbarTide/releases/tag/v0.1.0) · [Report a bug](https://github.com/poog26/TaskbarTide/issues)

## Get started

1. Save `TaskbarTide.exe` somewhere you want to keep it and run it. The Windows 11 x64 preview is self-contained and unsigned. Windows may show a SmartScreen prompt; compare the SHA-256 hash with the release notes or build from source.
2. Drag the strip from above the taskbar onto an empty stretch of the taskbar. Drag up to float it again. Tide remembers the position.
3. Click the strip for the last minute of activity. Click again or click the chart to close it. Right-click the strip or tray icon for placement options, Task Manager and Exit.

![One minute of history with network peaks, CPU and physical memory usage](images/history.png)

## How it fits

Tide is an independent overlay, not an Explorer extension. **It does not reserve space or move your taskbar icons.** If an icon slides underneath it, drag Tide aside or choose **Move above taskbar** from its tray menu. This preview targets a bottom taskbar on the primary display. If the work area doesn't leave enough room (including auto-hide), Tide floats above the bottom edge. `--left` starts it at the left edge for that launch.

## What the numbers mean

- Network rates use binary bytes per second, measured across active interfaces except loopback and tunnel types. Virtual adapters can count traffic twice. This isn't an ISP usage meter. Each network graph scales independently.
- CPU is non-idle time. Memory is physical RAM in use. Both graphs run from 0 to 100%.
- Tide keeps the most recent 60 samples in memory, sampling about once a second. A dash means there's no valid reading yet. It doesn't inspect packets, send telemetry or save a usage log.

To remove Tide, exit from the tray and delete the executable. Its placement preferences live in `HKEY_CURRENT_USER\Software\TaskbarTide`. It doesn't register itself to start at sign-in.

## Build and contribute

On Windows with the .NET 8 SDK, from the repository root:

```powershell
dotnet run --project checks -c Release
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
.\publish\TaskbarTide.exe
```

Exit any running copy first. The checks exercise counter resets, interval timing, CPU math, formatting and history rollover. For UI changes, try both floating and docked positions and open the history panel. In bug reports please include Windows version, display scaling and taskbar auto-hide state. Crop screenshots to the widget.

[MIT](LICENSE)
