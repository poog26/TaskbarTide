# Taskbar Tide

A two-row monitor for the **Windows 11 taskbar**. Watch network speeds, CPU, memory, NVIDIA GPU compute, VRAM and disk activity, then click to inspect a spike across the last two minutes. No installer, administrator access or account required.

![Compact strip with four live readings and sparklines](images/strip.png)

[Download Taskbar Tide for Windows x64](https://github.com/poog26/TaskbarTide/releases/latest/download/TaskbarTide.exe) · [Release notes and SHA-256](https://github.com/poog26/TaskbarTide/releases/latest) · [Report a bug](https://github.com/poog26/TaskbarTide/issues)

## Get started

1. Save `TaskbarTide.exe` in a permanent folder. The Windows 11 x64 build includes its runtime and is unsigned. If SmartScreen warns you, verify the file against the release digest with `Get-FileHash .\TaskbarTide.exe -Algorithm SHA256` in PowerShell, or build from source. Run the executable once verified.
2. Drag the strip from above the taskbar onto an empty stretch of the taskbar. Drag up to float it again. Tide remembers the position.
3. Click the strip for history and session totals. Click again or click the chart to close it. Right-click the strip or tray icon for **Settings**, placement options, resetting totals, Task Manager and Exit.
4. Hover a graph to inspect all readings at the same timestamp. The marker follows that sample as the graphs scroll. Move off the graph to return to live readings. Click the **Last … s** button to cycle through 30, 60 and 120 seconds and save that range.

![History panel with network peaks, CPU, memory, session transfers and disk activity](images/history.png)

## Settings

Right-click → **Settings** to preview the strip before saving. You can also launch a stopped copy with `--settings`.

- **Appearance:** show everything, network only or system only. Choose the palette, line or filled graphs, or turn strip graphs off. The default background samples a small patch of the adjacent taskbar every five seconds. It matches the local color, not the Windows blur effect. Use light or dark mode for a fixed background.
- **Network:** Automatic combines active physical adapters, so VPN traffic and the Windows filter layers stacked on each adapter are not counted twice. A physical adapter that belongs to a network bridge, team or Hyper-V external switch is still counted. If no physical adapter is available, or Windows does not report which adapters are physical, Tide counts one active adapter and prefers one with a gateway; Settings says when this happens. You can select a specific adapter or choose **All adapters** to add virtual interfaces such as VPNs (never loopback, tunnel or filter layers). The list shows present adapters only; disconnected ones are marked. Changing adapters clears network history and session totals. Rate labels can use binary bytes/s or decimal bits/s.
- **History:** choose 30, 60 or 120 seconds. Session totals cover the time since launch, adapter change or the last reset, not just the visible graph. Time without samples, such as sleep, appears as a gap. If the panel doesn't fit above the strip, it is drawn smaller.
- **Behavior:** lock dragging, hide the strip over full-screen apps or start at sign-in. Startup is off by default. Maximized windows don't count as full-screen, even with an auto-hiding taskbar.

Saving applies only the settings changed in the dialog, so a history range picked meanwhile is kept. **Reset defaults** leaves **Launch on sign-in** unchanged.

### Compact meters

Under **Settings → Appearance**, switch the disk and usage groups on independently. Turn off **Compact meters** for wider bars with labels. Click the strip for exact percentages.

- **Disk active time:** leave Drive letters blank to detect the first four letters reported by Windows in alphabetical order. Enter letters such as `S, C, X` to set a custom top-to-bottom order. The bars show 100% minus physical disk idle time, not throughput or space used. Volumes on one disk share its activity. Missing counters show a dash.
- **Optional quota meters:** three rows show Codex, Claude and Antigravity Gemini, in that order. The left column is five-hour usage and the right is weekly usage. Amber indicates stale data; a dash means unavailable. Normal system monitoring works without a quota source.

### Supplying local quota data (experimental)

Tide does not sign in to AI services or request quotas. A separate data source must update the readings. Enable **Local quota files** under **Appearance** and supply `codex.xml`, `claude.xml` or `antigravity.xml` in `%LOCALAPPDATA%\TaskbarTide\Usage`. Use the Gemini pool for Antigravity. Each UTF-8 file contains one snapshot:

```xml
<usage>
  <five_used>12.5</five_used>
  <weekly_used>36</weekly_used>
  <checked>1790000000</checked>
  <status>OK</status>
</usage>
```

Use percentages **used** from 0 to 100, not remaining. Omit unavailable percentages. Set `checked` to the actual Unix timestamp in seconds and `status` to `OK` or `STALE`. Readings older than ten minutes are marked cached. Replace files atomically; never include credentials or account identifiers.

Tide checks every 15 seconds. If the folder is absent, it also supports UsageGlance's alternating `-a.txt` and `-b.txt` snapshots in `Documents\Rainmeter\Skins\UsageGlance`. The meters default on only if a source folder exists.

### Choosing a network scale

![Network settings with a live preview and separate manual limits](images/settings.png)

**Adaptive per direction** starts both graphs at zero by default. In **Settings → Network**, enable **Allow a nonzero baseline for steady traffic** to zoom in on sustained rates. The lower label is highlighted when the baseline rises above zero. Bursty traffic still starts at zero.

**Shared adaptive** keeps both directions on the same zero-based scale. Both adaptive modes leave at least 20% of the chart above the largest visible reading. A spike stops affecting the scale when it leaves the displayed window.

**Manual** sets separate ceilings in decimal Mbps, regardless of the display units. For a 100/20 Mbps connection, enter 100 for download and 20 for upload. Only the chart is capped; readings, peaks and totals still reflect the measured traffic.

## How it fits

Tide is an independent overlay, not an Explorer extension. **It does not reserve space or move your taskbar icons.** If an icon slides underneath it, drag Tide aside or choose **Move above taskbar** from its tray menu. Tide targets a bottom taskbar. Drag it to another display to keep it there; if that display is disconnected, Tide returns to the primary display. If the work area doesn't leave enough room (including auto-hide), Tide floats above the bottom edge. `--left` starts it at the left edge for that launch.

## What the numbers mean

- Adapter counters include LAN traffic, protocol overhead and other apps. **All adapters** can count the same transfer more than once. This isn't an ISP usage meter.
- CPU is non-idle time. Memory is physical RAM in use. Both graphs run from 0 to 100%.
- **GPU** shows the percentage of time kernels ran on the first NVIDIA GPU reported by the driver (NVML). **VRAM** measures dedicated memory occupied, not bandwidth. Click the strip for used and total GiB. Both graphs use a fixed 0–100% scale. Unsupported systems keep the original layout, and the strip returns to it if the NVIDIA driver stops responding. Disable **GPU compute and VRAM** under Appearance to stop polling, which can help keep a laptop GPU asleep.
- Tide keeps the most recent 120 samples in memory, sampling about once a second. A dash means there's no valid reading yet. It doesn't inspect packets, send telemetry or save a usage log.

## Updates, privacy and removal

To update, exit Tide from its tray menu and replace the executable in the same folder. Settings carry over. Tide reads system counters locally and does not transmit readings. Unexpected errors are written once per session to `%LOCALAPPDATA%\TaskbarTide\errors.log` instead of interrupting you. The taskbar color sample is processed in memory, not saved.

To remove Tide, disable start at sign-in if enabled, exit from the tray and delete the executable. Preferences live in `HKEY_CURRENT_USER\Software\TaskbarTide`; delete `%LOCALAPPDATA%\TaskbarTide` for any error log. The optional startup entry is `TaskbarTide` in the current user's `Software\Microsoft\Windows\CurrentVersion\Run` key. Quota files belong to the external data source and are not deleted.

## Build and contribute

On Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), from the repository root:

```powershell
dotnet run --project checks -c Release
dotnet publish src -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
.\publish\TaskbarTide.exe
```

Exit any running copy first. The checks exercise counter resets, interval timing, sleep gaps, CPU math, formatting, history rollover, settings merging and network adapter selection, including the Windows adapter table layout. For UI changes, try both floating and docked positions and open the history panel. In bug reports please include Windows version, display scaling and taskbar auto-hide state. Crop screenshots to the widget.

[MIT](LICENSE)
