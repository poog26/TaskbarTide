using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Text.Json;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\TaskbarTide", out bool first);
        if (!first) return;
        // A recurring fault in the 1 s timer must not stack modal crash dialogs.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorLog.Write(e.Exception);
        ApplicationConfiguration.Initialize();
        var widget = new Widget(args.Contains("--left"));
        if (args.Contains("--settings")) widget.Shown += (_, _) => widget.OpenSettings();
        // Not Application.Run(widget): that ends the app when the strip's window is destroyed,
        // which Windows does to owned windows when Explorer (the strip's owner) restarts.
        var context = new ApplicationContext();
        widget.FormClosed += (_, _) => context.ExitThread();
        widget.Show();
        Application.Run(context);
    }
}

internal static class ErrorLog
{
    static readonly HashSet<string> seen = new();

    /// <summary>Record each distinct failure once per session in %LOCALAPPDATA%\TaskbarTide\errors.log.</summary>
    public static void Write(Exception error)
    {
        if (seen.Count >= 20 || !seen.Add(error.GetType().FullName + "@" + error.TargetSite)) return;
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarTide");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "errors.log");
            if (new FileInfo(path) is { Exists: true, Length: > 256 * 1024 }) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:O} Taskbar Tide {Application.ProductVersion}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

internal class Surface : Form
{
    protected readonly Plot Chart;
    /// <summary>Set by the owner when the surface is drawn at a fixed or reduced scale.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float? PanelScale { get; set; }
    public float ScaleFactor => PanelScale ?? DeviceDpi / 96f;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Action? Rearrange { get; set; }
    protected int Px(int value) => (int)Math.Round(value * ScaleFactor);
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // Tool window: no Alt+Tab tile.
            return cp;
        }
    }

    public Surface(Plot chart, string title)
    {
        Chart = chart;
        Text = title;
        AccessibleName = title;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(18, 26, 38);
    }

    protected override void OnPaint(PaintEventArgs e) => Chart.Draw(e.Graphics, this is not Widget, ScaleFactor);

    // Form handlers run before WinForms applies the suggested rectangle; reposition after it.
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Rearrange?.Invoke();
    }
}

internal sealed class Widget : Surface
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out BoundsRect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowStyle(nint window, int index = -16);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [StructLayout(LayoutKind.Sequential)]
    struct BoundsRect { public int Left, Top, Right, Bottom; }

    delegate void WinEventProc(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint GetDesktopWindow();
    const uint Foreground = 3, Reorder = 0x8004, SkipOwnProcess = 2;
    WinEventProc? shellEvent;
    nint foregroundHook, reorderHook;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetOwner(nint window, int index = -8);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetOwner(nint window, int index, nint owner);
    /// <summary>Set when Windows destroyed the strip with its owner, e.g. on an Explorer restart.</summary>
    bool orphaned;

    const string Key = @"HKEY_CURRENT_USER\Software\TaskbarTide";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    SettingsForm? settings;
    long nextColorCheck;
    readonly Sampler sampler;
    readonly Surface details;
    readonly NotifyIcon tray;
    readonly Icon? trayIcon;
    readonly ContextMenuStrip menu = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    Point? anchor;
    Point origin;
    bool dragging, docked, hidden;
    int offset;
    string monitor = "";

    public Widget(bool left) : this(new Sampler(), left) { }
    Widget(Sampler source, bool left) : base(new Plot(source), "Taskbar Tide")
    {
        sampler = source;
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        Chart.Settings = Options.Parse(Registry.GetValue(Key, "Settings", null) as string ?? "{}") with
        {
            Startup = run?.GetValue("TaskbarTide") is string
        };
        sampler.SelectAdapter(Chart.Settings.Adapter);
        details = new Surface(Chart, "Taskbar Tide history") { PanelScale = ScaleFactor };
        // Use the panel's own drawing scale so hover and clicks match what is painted.
        Point Logical(Point p) => new((int)Math.Round(p.X / details.ScaleFactor), (int)Math.Round(p.Y / details.ScaleFactor));
        details.MouseMove += (_, e) =>
        {
            var point = Logical(e.Location);
            details.Cursor = Plot.RangeButton.Contains(point) ? Cursors.Hand : Cursors.Default;
            if (Chart.Inspect(point)) details.Invalidate();
        };
        details.MouseLeave += (_, _) =>
        {
            if (Chart.Inspect(Point.Empty)) details.Invalidate();
        };
        details.VisibleChanged += (_, _) => Chart.Inspect(Point.Empty);
        details.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (!Plot.RangeButton.Contains(Logical(e.Location))) { details.Hide(); return; }
            int seconds = Chart.Settings.Seconds switch { 30 => 60, 60 => 120, _ => 30 };
            if (ApplySettings(Chart.Settings with { Seconds = seconds }) && settings is { IsDisposed: false })
                settings.Rebase(Chart.Settings);
        };
        details.Rearrange = () => { if (details.Visible) PositionHistory(); };
        Rearrange = () => { if (anchor == null) PositionWidget(); };
        docked = left || Registry.GetValue(Key, "Docked", 0) is 1;
        offset = left ? 12 : Registry.GetValue(Key, "Offset", -1) as int? ?? -1;
        monitor = left ? "" : Registry.GetValue(Key, "Monitor", "") as string ?? "";
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Show / hide history", null, (_, _) => ToggleHistory());
        menu.Items.Add("Reset session totals", null, (_, _) => { sampler.ResetTotals(); details.Invalidate(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Move above taskbar", null, (_, _) => MoveTo(-1, false));
        menu.Items.Add("Dock at left edge", null, (_, _) => MoveTo(12, true));
        menu.Items.Add("Open Task Manager", null, (_, _) => Process.Start("taskmgr.exe"));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit Taskbar Tide", null, (_, _) => Close());
        ContextMenuStrip = details.ContextMenuStrip = menu;
        trayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray = new NotifyIcon { Icon = trayIcon,
            Text = Text, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleHistory(); };
        sampler.Sample(Chart.Settings);
        timer.Tick += (_, _) => RefreshData();
        timer.Start();
    }

    public void OpenSettings()
    {
        if (settings is { IsDisposed: false }) { settings.WindowState = FormWindowState.Normal; settings.Activate(); return; }
        details.Hide();
        settings = new SettingsForm(Chart.Settings, sampler, Chart.TaskbarColor, () => Chart.Settings, ApplySettings);
        settings.Show();
    }

    bool ApplySettings(Options value)
    {
        try
        {
            if (value.Startup != Chart.Settings.Startup)
            {
                using var run = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value.Startup) run.SetValue("TaskbarTide", $"\"{Application.ExecutablePath}\"");
                else run.DeleteValue("TaskbarTide", false);
            }
            Registry.SetValue(Key, "Settings", JsonSerializer.Serialize(value));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            MessageBox.Show(settings is { IsDisposed: false } ? settings : null, error.Message, "Could not save Taskbar Tide settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        sampler.SelectAdapter(value.Adapter);
        if (!value.ShowGpu) sampler.Gpu.Dispose();
        if (!value.ShowDisks && Chart.Settings.ShowDisks) sampler.Disks.Dispose();
        Chart.Settings = value;
        nextColorCheck = 0;
        PositionWidget();
        Invalidate();
        details.Invalidate();
        return true;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        PositionWidget();
        // Out-of-context events arrive on this UI thread. Keep the delegate
        // rooted and ignore our own changes to avoid a stacking feedback loop.
        shellEvent = OnShellEvent;
        foregroundHook = SetWinEventHook(Foreground, Foreground, 0, shellEvent, 0, 0, SkipOwnProcess);
        reorderHook = SetWinEventHook(Reorder, Reorder, 0, shellEvent, 0, 0, SkipOwnProcess);
    }

    void OnShellEvent(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time)
    {
        if (kind == Reorder && window != GetDesktopWindow()) return;
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        // Leaving a full-screen surface such as Task View must restore the strip at once.
        if (kind == Foreground) UpdateHidden();
        RestoreStrip();
    }

    void RestoreStrip()
    {
        if (!docked || hidden || !Visible || anchor != null || menu.Visible) return;
        // An owned strip already rides above its taskbar, even in the raised band Explorer
        // uses while the taskbar is focused or Start is open; re-raising it would only churn.
        if (GetOwner(Handle) == 0 && TaskbarColor.Covers(Bounds))
            SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x13); // Keep size, position and keyboard focus.
    }

    /// <summary>The taskbar on the strip's display, or 0 if Explorer has none there.</summary>
    nint TaskbarOf(Screen screen)
    {
        foreach (string name in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (nint bar = FindWindowEx(0, 0, name, null); bar != 0; bar = FindWindowEx(0, bar, name, null))
                if (GetWindowRect(bar, out var r) && screen.Bounds.IntersectsWith(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)))
                    return bar;
        return 0;
    }

    // A topmost window cannot rise above the taskbar once Explorer lifts it into a higher
    // band (taskbar focused, Start or Search open). An owned window is always kept above its
    // owner, so a docked strip owned by its taskbar never disappears behind it.
    void AdoptTaskbar(Screen screen)
    {
        nint owner = docked ? TaskbarOf(screen) : 0;
        if (GetOwner(Handle) != owner) SetOwner(Handle, -8, owner);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        base.OnHandleDestroyed(e);
        if (!Disposing && !IsDisposed && !RecreatingHandle) orphaned = true;
    }

    /// <summary>Rebuild the strip after Explorer destroyed it together with the old taskbar.</summary>
    void Recover()
    {
        orphaned = false;
        details.Visible = false;
        Visible = false;
        if (!hidden) Visible = true;
    }

    void UpdateHidden()
    {
        bool full = Chart.Settings.HideFullscreen && FullScreenApp(Home);
        if (hidden == full) return;
        hidden = full;
        if (full) { details.Hide(); Hide(); }
        else { Show(); PositionWidget(); }
    }

    void RefreshData()
    {
        if (orphaned) Recover();
        sampler.Sample(Chart.Settings);
        UpdateHidden();
        if (anchor != null && !Capture) anchor = null;
        if (hidden || anchor != null) return;
        PositionWidget();
        Invalidate();
        if (details.Visible) details.Invalidate();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(nint window, System.Text.StringBuilder name, int count);
    static bool IsDesktop(nint window)
    {
        var name = new System.Text.StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW";
    }

    bool FullScreenApp(Screen screen)
    {
        var foreground = GetForegroundWindow();
        if (foreground == 0 || IsDesktop(foreground) || !GetWindowRect(foreground, out var r)) return false;
        var b = screen.Bounds;
        if (r.Left > b.Left || r.Top > b.Top || r.Right < b.Right || r.Bottom < b.Bottom) return false;
        // With an auto-hiding taskbar an ordinary maximized window also covers the monitor.
        const int Caption = 0x00C00000;
        if (!IsZoomed(foreground) || (GetWindowStyle(foreground) & Caption) != Caption) return true;
        // Still honor apps Windows itself treats as full-screen (D3D, presentation, busy).
        return SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4;
    }

    /// <summary>The display Tide was placed on, or the primary display if it is gone.</summary>
    Screen Home => Screen.AllScreens.FirstOrDefault(s => s.DeviceName == monitor) ?? Screen.PrimaryScreen!;

    static int Fit(int value, int min, int max) => Math.Max(min, Math.Min(value, max));

    void PositionWidget()
    {
        var screen = Home;
        var work = screen.WorkingArea;
        int bar = screen.Bounds.Bottom - work.Bottom;
        int width = Px(Chart.StripWidth), height = Px(36);
        int x = offset < 0 ? work.Right - width - Px(12) : work.Left + Px(offset);
        int y = docked && bar >= height ? work.Bottom + (bar - height) / 2 : work.Bottom - height - Px(8);
        Bounds = new Rectangle(Fit(x, work.Left, work.Right - width), y, width, height);
        AdoptTaskbar(screen);
        if (Chart.Settings.Theme == 0 && Environment.TickCount64 >= nextColorCheck)
        {
            Chart.TaskbarColor = TaskbarColor.Sample(Bounds, screen, Chart.TaskbarColor);
            nextColorCheck = Environment.TickCount64 + 5000;
        }
        BackColor = Chart.StripBackground;
        if (details.Visible) PositionHistory();
        RestoreStrip(); // Fallback if shell notifications are unavailable.
    }

    void PositionHistory()
    {
        var work = Home.WorkingArea;
        // Shrink the panel to the room above the strip instead of pushing it off screen.
        int gap = Px(8);
        float room = Math.Max(0, Top - gap - work.Top);
        float zoom = Math.Min(room / (Chart.PanelHeight * ScaleFactor), work.Width / (Plot.PanelWidth * ScaleFactor));
        float scale = ScaleFactor * Math.Clamp(zoom, 0.6f, 1f);
        int width = (int)Math.Ceiling(Plot.PanelWidth * scale), height = (int)Math.Ceiling(Chart.PanelHeight * scale);
        bool rescaled = details.PanelScale != scale;
        details.PanelScale = scale;
        details.Bounds = new Rectangle(Fit(Left, work.Left, work.Right - width), Math.Max(work.Top, Top - gap - height), width, height);
        if (rescaled) details.Invalidate();
    }

    void ToggleHistory()
    {
        if (details.Visible) { details.Hide(); return; }
        if (hidden) return;
        PositionHistory();
        details.Show(this);
    }

    void MoveTo(int x, bool dock, string? display = null)
    {
        offset = x;
        docked = dock;
        monitor = display ?? monitor;
        nextColorCheck = 0;
        PositionWidget();
        try
        {
            Registry.SetValue(Key, "Offset", offset);
            Registry.SetValue(Key, "Docked", docked ? 1 : 0);
            Registry.SetValue(Key, "Monitor", monitor);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ErrorLog.Write(error); // The new position still applies for this session.
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        anchor = PointToScreen(e.Location);
        origin = Location;
        dragging = false;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Chart.Settings.Locked || anchor is not Point start) return;
        var delta = PointToScreen(e.Location) - new Size(start);
        if (!dragging && Math.Abs(delta.X) + Math.Abs(delta.Y) < Px(4)) return;
        dragging = true;
        details.Hide();
        Location = origin + new Size(delta);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || anchor == null) return;
        anchor = null;
        Capture = false;
        if (!dragging) ToggleHistory();
        else
        {
            var cursor = PointToScreen(e.Location);
            var screen = Screen.FromPoint(cursor);
            var work = screen.WorkingArea;
            MoveTo(Math.Max(0, (int)Math.Round((Left - work.Left) / ScaleFactor)), cursor.Y >= work.Bottom,
                screen.Primary ? "" : screen.DeviceName);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (foregroundHook != 0) UnhookWinEvent(foregroundHook);
            if (reorderHook != 0) UnhookWinEvent(reorderHook);
            foregroundHook = reorderHook = 0;
            timer.Dispose();
            sampler.Disks.Dispose();
            sampler.Gpu.Dispose();
            settings?.Dispose();
            tray.Dispose();
            trayIcon?.Dispose();
            details.Dispose();
            menu.Dispose();
            Chart.Dispose();
        }
        base.Dispose(disposing);
    }
}
