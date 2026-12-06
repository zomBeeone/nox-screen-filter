using System.Drawing;

namespace NoxScreenFilter;

// The settings window: per monitor an on/off switch, a dim slider and a warmth slider.
sealed class ControlForm : Form
{
    sealed class Row
    {
        public string Key;
        public CheckBox On;
        public TrackBar DimBar;
        public Label DimValue;
        public TrackBar WarmBar;
        public Label WarmValue;
        public Label Note;
    }

    readonly FilterApp app;
    readonly MonitorMap map;
    readonly Label mapHint;
    readonly Panel scroller;
    readonly FlowLayoutPanel monitorPanel;
    readonly CheckBox startup;
    readonly Button identify;
    readonly List<Row> rows = new();
    bool syncing;

    static readonly Color Grey = Color.FromArgb(150, 150, 160);
    static readonly Color Amber = Color.FromArgb(230, 170, 90);

    public ControlForm(FilterApp app)
    {
        this.app = app;
        Text = "Nox Screen Filter";
        Icon = app.AppIcon;
        Font = new Font("Segoe UI", 10f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var root = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 12, 16, 12),
            Location = Point.Empty,
        };

        map = new MonitorMap
        {
            Size = new Size(LogicalToDeviceUnits(420), LogicalToDeviceUnits(110)),
            Margin = new Padding(0, 0, 0, 2),
        };
        map.MonitorClicked += m => app.Identify(m);
        root.Controls.Add(map);

        mapHint = new Label
        {
            Text = "Click a monitor to see which screen it is.",
            AutoSize = true,
            ForeColor = Grey,
            Margin = new Padding(3, 0, 3, 8),
        };
        root.Controls.Add(mapHint);

        monitorPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
            Location = Point.Empty,
        };
        // With many monitors the list scrolls instead of growing past the screen.
        scroller = new Panel { AutoScroll = true, Margin = Padding.Empty };
        scroller.Controls.Add(monitorPanel);
        root.Controls.Add(scroller);

        startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(3, 10, 3, 3) };
        try { startup.Checked = StartWithWindows.IsOn; } catch { }
        startup.CheckedChanged += (_, _) =>
        {
            try { StartWithWindows.Set(startup.Checked); }
            catch (Exception ex) { MessageBox.Show(this, "Could not change the startup setting:\n" + ex.Message, Text); }
        };
        root.Controls.Add(startup);

        var hint = new Label
        {
            Text = "Closing this window keeps the filter on. Click the moon icon in the taskbar tray to open it again.",
            AutoSize = true,
            ForeColor = Grey,
            MaximumSize = new Size(LogicalToDeviceUnits(400), 0),
            Margin = new Padding(3, 6, 3, 6),
        };
        root.Controls.Add(hint);

        var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
        var allOff = new Button { Text = "All off", AutoSize = true };
        allOff.Click += (_, _) => app.SetAll(false);
        identify = new Button { Text = "Identify monitors", AutoSize = true };
        identify.Click += (_, _) => app.Identify();
        var quit = new Button { Text = "Quit", AutoSize = true };
        quit.Click += (_, _) => app.Quit();
        buttons.Controls.Add(allOff);
        buttons.Controls.Add(identify);
        buttons.Controls.Add(quit);
        root.Controls.Add(buttons);

        Controls.Add(root);
    }

    TrackBar Slider(int max) => new TrackBar
    {
        Minimum = 0,
        Maximum = max,
        TickFrequency = 10,
        SmallChange = 1,
        LargeChange = 10,
        Width = LogicalToDeviceUnits(280),
        Anchor = AnchorStyles.Left,
    };

    Label ValueLabel() => new Label { AutoSize = true, Anchor = AnchorStyles.Left, MinimumSize = new Size(LogicalToDeviceUnits(60), 0) };

    static Label RowLabel(string text) => new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 0, 6, 0) };

    public void Rebuild(IReadOnlyList<MonitorEntry> monitors)
    {
        SuspendLayout();
        foreach (Control c in monitorPanel.Controls.Cast<Control>().ToList()) c.Dispose();
        monitorPanel.Controls.Clear();
        rows.Clear();

        foreach (var m in monitors)
        {
            var block = new TableLayoutPanel
            {
                ColumnCount = 3,
                RowCount = 5,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 4, 0, 10),
            };
            for (int i = 0; i < 3; i++) block.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var title = new Label { Text = m.Title, AutoSize = true, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold), Margin = new Padding(3, 3, 3, 0) };
            var details = new Label { Text = m.Details, AutoSize = true, ForeColor = Grey, Margin = new Padding(3, 0, 3, 4) };
            var titleBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            titleBox.Controls.Add(title);
            titleBox.Controls.Add(details);
            block.Controls.Add(titleBox, 0, 0);
            block.SetColumnSpan(titleBox, 3);

            var row = new Row { Key = m.Key };
            row.On = new CheckBox { Text = "Filter on", AutoSize = true, Margin = new Padding(3, 2, 3, 2) };
            block.Controls.Add(row.On, 0, 1);
            block.SetColumnSpan(row.On, 3);

            row.DimBar = Slider(Settings.MaxLevel);
            row.DimValue = ValueLabel();
            block.Controls.Add(RowLabel("Dim"), 0, 2);
            block.Controls.Add(row.DimBar, 1, 2);
            block.Controls.Add(row.DimValue, 2, 2);

            row.WarmBar = Slider(100);
            row.WarmValue = ValueLabel();
            block.Controls.Add(RowLabel("Warmth"), 0, 3);
            block.Controls.Add(row.WarmBar, 1, 3);
            block.Controls.Add(row.WarmValue, 2, 3);

            row.Note = new Label
            {
                AutoSize = true,
                ForeColor = Amber,
                MaximumSize = new Size(LogicalToDeviceUnits(400), 0),
                Margin = new Padding(3, 0, 3, 2),
                Visible = false,
            };
            block.Controls.Add(row.Note, 0, 4);
            block.SetColumnSpan(row.Note, 3);

            string key = m.Key;
            row.On.CheckedChanged += (_, _) => { if (!syncing) app.SetEnabled(key, row.On.Checked); };
            row.DimBar.ValueChanged += (_, _) =>
            {
                row.DimValue.Text = DimText(row.DimBar.Value);
                if (syncing) return;
                app.SetLevel(key, row.DimBar.Value);
                if (!row.On.Checked) row.On.Checked = true; // moving a slider turns the filter on
            };
            row.WarmBar.ValueChanged += (_, _) =>
            {
                row.WarmValue.Text = WarmText(row.WarmBar.Value);
                if (syncing) return;
                app.SetWarmth(key, row.WarmBar.Value);
                if (!row.On.Checked) row.On.Checked = true;
            };

            rows.Add(row);
            monitorPanel.Controls.Add(block);
        }

        if (monitors.Count == 0)
            monitorPanel.Controls.Add(new Label { Text = "No monitors found.", AutoSize = true });

        map.SetMonitors(monitors, app.SettingFor);
        map.Visible = mapHint.Visible = monitors.Count > 1; // one monitor needs no map
        identify.Visible = monitors.Count > 1;
        SyncValues();
        ResumeLayout(true);
        FitScroller();
    }

    // The screen the window is on, or (before it opens) the one it will open on: Windows centres it
    // on the screen with the mouse.
    Screen HomeScreen() => Visible ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position);

    // Make the whole window fit the screen: the monitor list scrolls if there are too many monitors.
    void FitScroller()
    {
        var want = monitorPanel.GetPreferredSize(Size.Empty);
        map.Width = Math.Max(want.Width, LogicalToDeviceUnits(300));
        scroller.Size = want;
        PerformLayout();

        var area = HomeScreen().WorkingArea;
        int over = Height - (area.Height - LogicalToDeviceUnits(16));
        if (over > 0)
        {
            int h = Math.Max(LogicalToDeviceUnits(200), want.Height - over);
            scroller.Size = new Size(want.Width + SystemInformation.VerticalScrollBarWidth, h);
            PerformLayout();
        }
        KeepOnScreen();
    }

    void KeepOnScreen()
    {
        if (!Visible) return;
        var area = Screen.FromControl(this).WorkingArea;
        int x = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
        int y = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
        if (x != Left || y != Top) Location = new Point(x, y);
    }

    string lastScreen = "";

    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        if (!Visible) return;
        string now = Screen.FromControl(this).DeviceName;
        if (now != lastScreen) { lastScreen = now; BeginInvoke(FitScroller); }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        BeginInvoke(FitScroller);
    }

    static string DimText(int v) => v + "%";

    static string WarmText(int v) => v == 0 ? "off" : ColorTemp.Kelvin(v) + " K";

    public void SyncValues()
    {
        syncing = true;
        foreach (var r in rows)
        {
            var s = app.SettingFor(r.Key);
            r.On.Checked = s.Enabled;
            r.DimBar.Value = Math.Clamp(s.Level, r.DimBar.Minimum, r.DimBar.Maximum);
            r.DimValue.Text = DimText(r.DimBar.Value);
            r.WarmBar.Value = Math.Clamp(s.Warmth, r.WarmBar.Minimum, r.WarmBar.Maximum);
            r.WarmValue.Text = WarmText(r.WarmBar.Value);
            string note = app.NoteFor(r.Key);
            r.Note.Text = note;
            r.Note.Visible = note.Length > 0;
        }
        syncing = false;
        map.Invalidate();
    }

    public void ShowAndFocus()
    {
        if (!Visible)
        {
            FitScroller();
            Show();
            FitScroller();
        }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; // keep running in the tray
            Hide();
        }
        base.OnFormClosing(e);
    }
}
