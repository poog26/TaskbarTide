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
        ApplicationConfiguration.Initialize();
        var widget = new Widget(args.Contains("--left"));
        if (args.Contains("--settings")) widget.Shown += (_, _) => widget.OpenSettings();
        Application.Run(widget);
    }
}

internal class Surface : Form
{
    protected readonly Plot Chart;
    protected float ScaleFactor => DeviceDpi / 96f;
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
}

internal sealed class Widget : Surface
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out BoundsRect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [StructLayout(LayoutKind.Sequential)]
    struct BoundsRect { public int Left, Top, Right, Bottom; }

    const string Key = @"HKEY_CURRENT_USER\Software\TaskbarTide";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    SettingsForm? settings;
    long nextColorCheck;
    readonly Sampler sampler;
    readonly Surface details;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    Point? anchor;
    Point origin;
    bool dragging, docked, hidden;
    int offset;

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
        details = new Surface(Chart, "Taskbar Tide history");
        Point Logical(Point p) => new((int)Math.Round(p.X / ScaleFactor), (int)Math.Round(p.Y / ScaleFactor));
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
            ApplySettings(Chart.Settings with { Seconds = seconds });
        };
        docked = left || Registry.GetValue(Key, "Docked", 0) is 1;
        offset = left ? 12 : Registry.GetValue(Key, "Offset", -1) as int? ?? -1;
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
        tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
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
        settings = new SettingsForm(Chart.Settings, sampler, Chart.TaskbarColor, ApplySettings);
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
            MessageBox.Show(settings, error.Message, "Could not save Taskbar Tide settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
    }

    void RefreshData()
    {
        sampler.Sample(Chart.Settings);
        Chart.AdvanceInspection();
        var screen = Screen.PrimaryScreen!.Bounds;
        var foreground = GetForegroundWindow();
        bool full = Chart.Settings.HideFullscreen && GetWindowRect(foreground, out var r) && r.Left <= screen.Left && r.Top <= screen.Top &&
            r.Right >= screen.Right && r.Bottom >= screen.Bottom && !IsDesktop(foreground);
        if (hidden != full)
        {
            hidden = full;
            if (full) { details.Hide(); Hide(); }
            else Show();
        }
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

    void PositionWidget()
    {
        var screen = Screen.PrimaryScreen!;
        var work = screen.WorkingArea;
        int bar = screen.Bounds.Bottom - work.Bottom;
        int width = Px(Chart.StripWidth), height = Px(36);
        int x = offset < 0 ? work.Right - width - Px(12) : work.Left + Px(offset);
        int y = docked && bar >= height ? work.Bottom + (bar - height) / 2 : work.Bottom - height - Px(8);
        Bounds = new Rectangle(Math.Clamp(x, work.Left, work.Right - width), y, width, height);
        if (Chart.Settings.Theme == 0 && Environment.TickCount64 >= nextColorCheck)
        {
            Chart.TaskbarColor = TaskbarColor.Sample(Bounds, Chart.TaskbarColor);
            nextColorCheck = Environment.TickCount64 + 5000;
        }
        BackColor = Chart.StripBackground;
        if (details.Visible) PositionHistory();
        else if (!menu.Visible) SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x13); // Above Explorer, no activation.
    }

    void PositionHistory()
    {
        var work = Screen.PrimaryScreen!.WorkingArea;
        int width = Px(400), height = Px(Chart.PanelHeight);
        details.Bounds = new Rectangle(Math.Clamp(Left, work.Left, work.Right - width), Top - height - Px(8), width, height);
    }

    void ToggleHistory()
    {
        if (details.Visible) { details.Hide(); return; }
        if (hidden) return;
        PositionHistory();
        details.Show(this);
    }

    void MoveTo(int x, bool dock)
    {
        offset = x;
        docked = dock;
        nextColorCheck = 0;
        PositionWidget();
        Registry.SetValue(Key, "Offset", offset);
        Registry.SetValue(Key, "Docked", docked ? 1 : 0);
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
            var work = Screen.PrimaryScreen!.WorkingArea;
            MoveTo(Math.Max(0, (int)Math.Round((Left - work.Left) / ScaleFactor)), PointToScreen(e.Location).Y >= work.Bottom);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            sampler.Disks.Dispose();
            sampler.Gpu.Dispose();
            settings?.Dispose();
            tray.Dispose();
            details.Dispose();
            menu.Dispose();
            Chart.Dispose();
        }
        base.Dispose(disposing);
    }
}
