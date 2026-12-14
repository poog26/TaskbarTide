using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly Color SidebarColor = Color.FromArgb(19, 32, 46);
    private static readonly string[] PageNames = ["Appearance", "Network", "Behavior"];
    private static readonly string[] PageDescriptions =
    [
        "Choose what the taskbar strip shows and how it looks.",
        "Choose what to monitor and how traffic is displayed.",
        "Control where and when Taskbar Tide appears."
    ];
    private static readonly int[] HistorySeconds = [30, 60, 120];

    private readonly ComboBox theme = Choices("Match taskbar", "Dark", "Light");
    private readonly ComboBox layout = Choices("Network and system", "Network only", "System only");
    private readonly ComboBox palette = Choices("Tide", "Ocean", "High contrast");
    private readonly CheckBox graphs = Check("Show &graphs");
    private readonly CheckBox filled = Check("&Fill area beneath graph lines");
    private readonly CheckBox gpu = Check("GPU compute and VRAM (NVIDIA)");
    private readonly CheckBox disks = Check("Disk active time");
    private readonly TextBox drives = new() { PlaceholderText = "Auto-detect up to four drives (e.g. C, S, X)" };
    private readonly CheckBox usage = Check("Local quota files   ·   Codex, Claude and Gemini (5h / weekly)");
    private readonly CheckBox compact = Check("Compact meters   ·   bars only");
    private readonly ComboBox adapter = Choices();
    private readonly ComboBox units = Choices("Bytes per second (B/s)", "Bits per second (bit/s)");
    private readonly ComboBox history = Choices("30 seconds", "60 seconds", "120 seconds");
    private readonly ComboBox scaleMode = Choices("Adaptive per direction", "Shared adaptive", "Manual");
    private readonly CheckBox nonzeroBaseline = Check("Allow a &nonzero baseline for steady traffic");
    private readonly NumericUpDown down = SpeedLimit();
    private readonly NumericUpDown up = SpeedLimit();
    private readonly CheckBox locked = Check("&Lock the strip in place");
    private readonly CheckBox hideFullscreen = Check("&Hide the strip over full-screen apps");
    private readonly CheckBox startup = Check("&Launch on sign-in");
    private readonly Font headingFont = new("Segoe UI", 17, FontStyle.Bold);
    private readonly Font brandFont = new("Segoe UI", 13, FontStyle.Bold);
    private readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 1000 };
    private readonly Plot previewPlot;
    private readonly StripPreview preview;
    private readonly Label adapterNote = Caption("", new Padding(0, 0, 0, 6));
    private readonly Icon? windowIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    private readonly Sampler sampler;
    private Options baseline;
    private bool loading;

    public SettingsForm(Options current, Sampler sampler, Color taskbarColor, Func<Options> live, Func<Options, bool> apply)
    {
        this.sampler = sampler;
        baseline = current;
        Text = "Taskbar Tide Settings";
        Icon = windowIcon;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        MinimizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(790, 570);
        MinimumSize = new Size(620, 465);
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;

        previewPlot = new Plot(sampler) { TaskbarColor = taskbarColor, Settings = current };
        preview = new StripPreview(previewPlot);
        PopulateAdapters(current.Adapter);

        var shell = Grid(2, 2);
        shell.Dock = DockStyle.Fill;
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 174));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(shell);

        var navigation = new ListBox
        {
            AccessibleName = "Settings categories",
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 40,
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            BorderStyle = BorderStyle.None,
            Margin = new Padding(0),
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : SidebarColor,
            ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Color.White
        };
        navigation.Items.AddRange(PageNames);
        navigation.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool selected = e.State.HasFlag(DrawItemState.Selected);
            Color background = !selected ? navigation.BackColor :
                SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(33, 63, 77);
            Color foreground = !selected ? navigation.ForeColor :
                SystemInformation.HighContrast ? SystemColors.HighlightText : Color.FromArgb(106, 239, 212);
            using var fill = new SolidBrush(background);
            e.Graphics.FillRectangle(fill, e.Bounds);
            var bounds = Rectangle.Inflate(e.Bounds, -10, 0);
            TextRenderer.DrawText(e.Graphics, PageNames[e.Index], e.Font, bounds, foreground,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine);
            e.DrawFocusRectangle();
        };
        var sidebar = Grid(1, 3);
        sidebar.Dock = DockStyle.Fill;
        sidebar.Padding = new Padding(16, 22, 16, 12);
        sidebar.BackColor = navigation.BackColor;
        sidebar.ForeColor = navigation.ForeColor;
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var brand = Caption("Taskbar Tide", new Padding(0, 0, 0, 4));
        brand.Font = brandFont;
        sidebar.Controls.Add(brand, 0, 0);
        var brandSubtitle = Caption("SETTINGS", new Padding(0, 0, 0, 18));
        brandSubtitle.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(177, 207, 222);
        sidebar.Controls.Add(brandSubtitle, 0, 1);
        sidebar.Controls.Add(navigation, 0, 2);
        shell.Controls.Add(sidebar, 0, 0);

        var main = Grid(1, 4);
        main.Dock = DockStyle.Fill;
        main.Padding = new Padding(22, 16, 22, 6);
        main.TabIndex = 1;
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 85));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = Caption("", new Padding(0, 0, 0, 4));
        title.Font = headingFont;
        title.AccessibleRole = AccessibleRole.StaticText;
        var description = Caption("", new Padding(0, 0, 0, 12));
        description.Dock = DockStyle.Top;
        main.Controls.Add(title, 0, 0);
        main.Controls.Add(description, 0, 1);

        var card = Grid(1, 2);
        card.Dock = DockStyle.Fill;
        card.BackColor = SystemColors.Control;
        card.Padding = new Padding(12, 6, 12, 6);
        card.Margin = new Padding(0, 0, 0, 8);
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(Caption("Live taskbar preview", new Padding(0, 0, 0, 2)), 0, 0);
        card.Controls.Add(preview, 0, 1);
        main.Controls.Add(card, 0, 2);

        var pages = new[] { AppearancePage(), NetworkPage(), BehaviorPage() };
        var pageHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), TabIndex = 3 };
        foreach (var page in pages)
            pageHost.Controls.Add(page);
        navigation.SelectedIndexChanged += (_, _) =>
        {
            int selected = navigation.SelectedIndex;
            for (int i = 0; i < pages.Length; i++)
                pages[i].Visible = i == selected;
            title.Text = PageNames[selected];
            description.Text = PageDescriptions[selected];
        };
        navigation.SelectedIndex = 0;
        main.Controls.Add(pageHost, 0, 3);
        shell.Controls.Add(main, 1, 0);

        var reset = Command("&Reset defaults");
        reset.AccessibleDescription = "Restore defaults in this dialog, except Launch on sign-in. Save changes to keep them.";
        // Sign-in registration is a system change, not a display preference; keep it as is.
        reset.Click += (_, _) => LoadOptions(new Options() with { Startup = startup.Checked });
        var cancel = Command("Cancel");
        cancel.Click += (_, _) => Close();
        cancel.CausesValidation = false;
        var save = Command("&Save changes");
        save.Click += (_, _) =>
        {
            // Save only what was edited here, over any change made while the dialog was open.
            if (apply(Options.Merge(baseline, ReadOptions(), live()))) Close();
        };
        AcceptButton = save;
        CancelButton = cancel;

        var footer = Grid(4, 1);
        footer.AutoSize = true;
        footer.Dock = DockStyle.Fill;
        footer.Padding = new Padding(14, 9, 14, 9);
        footer.BackColor = SystemColors.Control;
        footer.TabIndex = 2;
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(reset, 0, 0);
        footer.Controls.Add(cancel, 2, 0);
        footer.Controls.Add(save, 3, 0);
        shell.Controls.Add(footer, 0, 1);
        shell.SetColumnSpan(footer, 2);

        foreach (var combo in new[] { theme, layout, palette, adapter, units, history, scaleMode })
            combo.SelectedIndexChanged += (_, _) => RefreshPreview();
        foreach (var check in new[] { graphs, filled, gpu, disks, usage, compact, nonzeroBaseline, locked, hideFullscreen, startup })
            check.CheckedChanged += (_, _) => RefreshPreview();
        drives.TextChanged += (_, _) => RefreshPreview();
        down.TextChanged += (_, _) => RefreshPreview();
        up.TextChanged += (_, _) => RefreshPreview();
        previewTimer.Tick += (_, _) => preview.Invalidate();
        VisibleChanged += SetPreviewTimerEnabled;
        LoadOptions(current);
        ActiveControl = navigation;
    }

    private Panel AppearancePage()
    {
        var form = Fields();
        AddField(form, "&Theme", theme);
        AddField(form, "Str&ip layout", layout);
        AddField(form, "Graph &palette", palette);
        AddWide(form, graphs);
        AddWide(form, filled);
        AddWide(form, gpu);
        AddWide(form, disks);
        AddField(form, "Drive letters", drives);
        AddWide(form, usage);
        AddWide(form, compact);
        return ScrollPage(form);
    }

    private Panel NetworkPage()
    {
        var form = Fields();
        AddField(form, "&Adapter", adapter);
        AddWide(form, adapterNote);
        AddField(form, "Traffic &units", units);
        AddField(form, "Graph &history", history);
        AddField(form, "Graph &scale", scaleMode);
        AddWide(form, nonzeroBaseline);
        AddField(form, "&Download (Mbps)", down);
        AddField(form, "&Upload (Mbps)", up);
        AddWide(form, Caption("Manual limits always use decimal Mbps.", new Padding(0, 6, 0, 2)));
        AddWide(form, Caption("Adapter changes take effect when you save.", new Padding(0, 0, 0, 8)));
        return ScrollPage(form);
    }

    private Panel BehaviorPage()
    {
        var form = Fields();
        AddWide(form, locked);
        AddWide(form, hideFullscreen);
        AddWide(form, startup);
        return ScrollPage(form);
    }

    /// <summary>Apply a change made outside the dialog to every field the user has not edited.</summary>
    public void Rebase(Options live)
    {
        LoadOptions(Options.Merge(baseline, ReadOptions(editing: true), live));
        baseline = live;
    }

    private void PopulateAdapters(string currentId)
    {
        adapter.Items.Add(new AdapterChoice("", "Automatic (physical adapters)"));
        adapter.Items.Add(new AdapterChoice(NetworkAdapters.All, "All adapters (includes virtual traffic)"));
        try
        {
            // Same rules as sampling: no loopback, tunnels, filter layers or removed devices.
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                .Select(sampler.Adapters.Describe)
                .Where(nic => nic.Id == currentId || NetworkAdapters.Listed(nic))
                .OrderBy(nic => !nic.Up).ThenBy(nic => nic.Name, StringComparer.CurrentCultureIgnoreCase))
                adapter.Items.Add(new AdapterChoice(nic.Id, nic.Up ? nic.Name : nic.Name + " (disconnected)"));
        }
        catch (NetworkInformationException)
        {
            adapter.AccessibleDescription = "Windows could not list individual network adapters.";
        }
        if (sampler.Adapters.ClassificationFailed)
            adapter.AccessibleDescription = adapterNote.Text =
                "Windows did not report which adapters are physical. Automatic is counting one adapter.";

        if (currentId.Length != 0 && !adapter.Items.Cast<AdapterChoice>().Any(choice => choice.Id == currentId))
            adapter.Items.Add(new AdapterChoice(currentId, $"Unavailable adapter ({currentId})"));
    }

    private void LoadOptions(Options options)
    {
        loading = true;
        theme.SelectedIndex = options.Theme;
        layout.SelectedIndex = options.Layout;
        palette.SelectedIndex = options.Palette;
        graphs.Checked = options.Graphs;
        filled.Checked = options.Filled;
        gpu.Checked = options.ShowGpu;
        disks.Checked = options.ShowDisks;
        drives.Text = options.DriveLetters;
        usage.Checked = options.ShowUsage;
        compact.Checked = options.CompactMeters;
        units.SelectedIndex = options.Bits ? 1 : 0;
        history.SelectedIndex = Array.IndexOf(HistorySeconds, options.Seconds);
        scaleMode.SelectedIndex = options.ScaleMode;
        nonzeroBaseline.Checked = options.AllowNonzeroBaseline;
        down.Value = (decimal)options.DownMbps;
        up.Value = (decimal)options.UpMbps;
        for (int i = 0; i < adapter.Items.Count; i++)
        {
            if (adapter.Items[i] is not AdapterChoice choice || choice.Id != options.Adapter)
                continue;
            adapter.SelectedIndex = i;
            break;
        }
        locked.Checked = options.Locked;
        hideFullscreen.Checked = options.HideFullscreen;
        startup.Checked = options.Startup;
        loading = false;
        RefreshPreview();
    }

    private Options ReadOptions(bool editing = false) => new()
    {
        Theme = theme.SelectedIndex,
        Layout = layout.SelectedIndex,
        Palette = palette.SelectedIndex,
        Graphs = graphs.Checked,
        Filled = filled.Checked,
        ShowGpu = gpu.Checked,
        ShowDisks = disks.Checked,
        DriveLetters = Options.NormalizeDrives(drives.Text),
        ShowUsage = usage.Checked,
        CompactMeters = compact.Checked,
        Bits = units.SelectedIndex == 1,
        Seconds = HistorySeconds[history.SelectedIndex],
        ScaleMode = scaleMode.SelectedIndex,
        AllowNonzeroBaseline = nonzeroBaseline.Checked,
        DownMbps = editing ? PreviewLimit(down, previewPlot.Settings.DownMbps) : (double)down.Value,
        UpMbps = editing ? PreviewLimit(up, previewPlot.Settings.UpMbps) : (double)up.Value,
        Adapter = ((AdapterChoice)adapter.SelectedItem!).Id,
        Locked = locked.Checked,
        HideFullscreen = hideFullscreen.Checked,
        Startup = startup.Checked
    };

    private void RefreshPreview()
    {
        if (loading)
            return;
        filled.Enabled = graphs.Checked;
        drives.Enabled = disks.Checked;
        compact.Enabled = disks.Checked || usage.Checked;
        nonzeroBaseline.Enabled = scaleMode.SelectedIndex == 0;
        down.Enabled = up.Enabled = scaleMode.SelectedIndex == 2;
        previewPlot.Settings = ReadOptions(editing: true);
        preview.Invalidate();
    }

    private static double PreviewLimit(NumericUpDown control, double previous) =>
        decimal.TryParse(control.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal value) &&
        value >= control.Minimum && value <= control.Maximum ? (double)value : previous;

    private static TableLayoutPanel Grid(int columns, int rows) => new()
    {
        ColumnCount = columns,
        RowCount = rows,
        Margin = new Padding(0)
    };

    private static TableLayoutPanel Fields()
    {
        var form = Grid(2, 0);
        form.Dock = DockStyle.Top;
        form.AutoSize = true;
        form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        form.Padding = new Padding(0, 2, 12, 4);
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63));
        return form;
    }

    private static int AddRow(TableLayoutPanel form)
    {
        int row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return row;
    }

    private static void AddField(TableLayoutPanel form, string title, Control control)
    {
        int row = AddRow(form);
        var label = Caption(title, new Padding(0, 4, 6, 4));
        label.Anchor = AnchorStyles.Left;
        label.TabIndex = row * 2;
        control.AccessibleName = title.Replace("&", "");
        control.TabIndex = label.TabIndex + 1;
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new Padding(0, 4, 0, 4);
        form.Controls.Add(label, 0, row);
        form.Controls.Add(control, 1, row);
    }

    private static void AddWide(TableLayoutPanel form, Control control)
    {
        int row = AddRow(form);
        control.TabIndex = row * 2;
        control.Dock = DockStyle.Top;
        form.Controls.Add(control, 0, row);
        form.SetColumnSpan(control, 2);
    }

    private static Panel ScrollPage(TableLayoutPanel form)
    {
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
        page.Controls.Add(form);
        return page;
    }

    private static Label Caption(string text, Padding margin) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = margin
    };

    private static ComboBox Choices(params string[] labels)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(labels);
        return combo;
    }

    private static CheckBox Check(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(0, 7, 0, 7)
    };

    private static NumericUpDown SpeedLimit() => new()
    {
        DecimalPlaces = 2,
        Minimum = 0.01m,
        Maximum = 1_000_000m,
        Increment = 0.01m,
        ThousandsSeparator = true
    };

    private static Button Command(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(8, 3, 8, 3),
        UseVisualStyleBackColor = true
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            VisibleChanged -= SetPreviewTimerEnabled;
            previewTimer.Dispose();
            previewPlot.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            windowIcon?.Dispose();
            headingFont.Dispose();
            brandFont.Dispose();
        }
    }

    private void SetPreviewTimerEnabled(object? sender, EventArgs e) => previewTimer.Enabled = Visible;

    private sealed record AdapterChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed class StripPreview : Control
    {
        private readonly Plot plot;

        internal StripPreview(Plot plot)
        {
            this.plot = plot;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            TabStop = false;
            DoubleBuffered = true;
            AccessibleName = "Live taskbar strip preview";
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int width = plot.StripWidth;
            const int height = 36;
            float scale = Math.Min(DeviceDpi / 96f, Math.Min(ClientSize.Width / (float)width, ClientSize.Height / (float)height));
            if (scale <= 0)
                return;

            var state = e.Graphics.Save();
            float x = (float)Math.Floor((ClientSize.Width - width * scale) / 2);
            float y = (float)Math.Floor((ClientSize.Height - height * scale) / 2);
            e.Graphics.TranslateTransform(x, y);
            e.Graphics.SetClip(new RectangleF(0, 0, width * scale, height * scale), System.Drawing.Drawing2D.CombineMode.Intersect);
            using var background = new SolidBrush(plot.StripBackground);
            e.Graphics.FillRectangle(background, 0, 0, width * scale, height * scale);
            plot.Draw(e.Graphics, false, scale);
            e.Graphics.Restore(state);
        }
    }
}
