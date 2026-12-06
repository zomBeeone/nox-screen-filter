using System.Drawing;
using System.Reflection;

namespace NoxScreenFilter;

sealed class FilterApp : ApplicationContext
{
    public readonly Icon AppIcon;

    readonly Settings settings = Settings.Load();
    readonly Dictionary<string, Overlay> overlays = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, GammaControl> curves = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> notes = new(StringComparer.OrdinalIgnoreCase);
    readonly List<IdentifyWindow> identifying = new();
    readonly ControlForm form;
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer;
    readonly EventWaitHandle showSignal;
    readonly bool curveLeftOver; // last run was killed while warming: current curves are ours
    List<MonitorEntry> monitors = new();
    string layout = "";
    bool quitting;

    public FilterApp(bool startInTray)
    {
        curveLeftOver = settings.CurveApplied;
        AppIcon = LoadIcon(SystemInformation.IconSize);
        form = new ControlForm(this);
        _ = form.Handle; // so other threads can BeginInvoke on it

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open"); // placeholder, rebuilt each time it opens
        menu.Opening += (_, _) => FillMenu(menu);
        tray = new NotifyIcon
        {
            Icon = LoadIcon(SystemInformation.SmallIconSize),
            Text = "Nox Screen Filter",
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) form.ShowAndFocus(); };

        StartWithWindows.FixPath();
        RefreshMonitors();

        // Every second: notice monitors being plugged in, rearranged or switched to HDR,
        // keep the layers above other always-on-top windows like the taskbar,
        // and put colour curves back if Windows reset them.
        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            RefreshMonitors();
            foreach (var o in overlays.Values) if (o.Visible) o.KeepOnTop();
            foreach (var w in identifying) w.KeepOnTop();
            foreach (var c in curves.Values) c.KeepApplied();
        };
        timer.Start();

        Application.ApplicationExit += (_, _) => RestoreCurves();

        // Starting the exe again just opens this window.
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        ThreadPool.RegisterWaitForSingleObject(showSignal,
            (_, _) => { try { form.BeginInvoke(form.ShowAndFocus); } catch { } }, null, -1, false);

        if (!startInTray) form.ShowAndFocus();
    }

    public MonitorSetting SettingFor(string key) => settings.For(key);

    // Show each monitor's number on the monitor itself (or just one monitor's).
    public void Identify(MonitorEntry only = null)
    {
        foreach (var w in identifying.ToList()) w.Close();
        identifying.Clear();
        foreach (var m in monitors)
        {
            if (only != null && !string.Equals(m.Key, only.Key, StringComparison.OrdinalIgnoreCase)) continue;
            var w = new IdentifyWindow(m, 2500);
            w.FormClosed += (_, _) => identifying.Remove(w);
            identifying.Add(w);
            w.Show();
        }
    }

    public string NoteFor(string key) => notes.TryGetValue(key, out var n) ? n : "";

    public void SetEnabled(string key, bool on)
    {
        var s = settings.For(key);
        s.Enabled = on;
        if (on && s.Level == 0 && s.Warmth == 0) s.Level = 30;
        Changed(key);
    }

    public void SetLevel(string key, int level)
    {
        settings.For(key).Level = Math.Clamp(level, 0, Settings.MaxLevel);
        Changed(key);
    }

    public void SetWarmth(string key, int warmth)
    {
        settings.For(key).Warmth = Math.Clamp(warmth, 0, 100);
        Changed(key);
    }

    public void SetAll(bool on)
    {
        foreach (var m in monitors) settings.For(m.Key).Enabled = on;
        foreach (var m in monitors) Apply(m);
        settings.Save();
        form.SyncValues();
        UpdateTooltip();
    }

    void Changed(string key)
    {
        var m = monitors.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        if (m != null) Apply(m);
        settings.Save();
        form.SyncValues();
        UpdateTooltip();
    }

    void RefreshMonitors()
    {
        var now = Monitors.GetAll();
        string sig = string.Join("|", now.Select(m => m.Signature));
        if (sig == layout) return;
        layout = sig;
        monitors = now;

        bool Present(string key) => now.Any(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
        foreach (var key in overlays.Keys.Where(k => !Present(k)).ToList())
        {
            overlays[key].Dispose();
            overlays.Remove(key);
        }
        foreach (var key in curves.Keys.Where(k => !Present(k)).ToList())
        {
            curves[key].Restore();
            curves.Remove(key);
        }
        var connected = new HashSet<string>(now.Select(m => m.Key), StringComparer.OrdinalIgnoreCase);
        foreach (var m in now) settings.AdoptIfNew(m.Key, connected);
        foreach (var m in now) Apply(m);
        settings.Save();
        form.Rebuild(now);
        UpdateTooltip();
    }

    void Apply(MonitorEntry m)
    {
        var s = settings.For(m.Key);
        double dim = s.Enabled ? s.Level / 100.0 : 0;
        var warmth = s.Enabled && s.Warmth > 0 ? ColorTemp.Multipliers(ColorTemp.Kelvin(s.Warmth)) : (1.0, 1.0, 1.0);
        bool warm = warmth.Item2 < 0.999 || warmth.Item3 < 0.999;

        // Warmth: colour curve where possible (black stays black), otherwise an amber layer.
        var curve = CurveFor(m);
        bool byCurve = false;
        if (warm && m.Mode == ColorMode.Sdr) byCurve = curve.Set(warmth);
        else curve.Restore();

        Color color = Color.Black;
        double opacity = dim;
        if (warm && !byCurve) (color, opacity) = ColorTemp.Layer(dim, warmth);

        notes[m.Key] =
            !warm ? "" :
            m.Mode == ColorMode.Hdr ? "HDR is on, so warmth here uses an amber layer and dark areas get a faint amber glow. Windows Night Light can warm HDR screens without the glow." :
            m.Mode == ColorMode.Wcg ? "Windows' automatic colour management is on for this monitor, so warmth uses an amber layer and dark areas get a faint amber glow." :
            !byCurve ? "This monitor doesn't accept colour changes, so warmth uses an amber layer and dark areas get a faint amber glow." :
            curve.Limited ? "Windows limits how warm a program can make this monitor, so the warmest settings look alike." :
            "";

        // Dimming (and HDR warmth): the see-through layer.
        if (!overlays.TryGetValue(m.Key, out var o))
        {
            o = new Overlay(m.Bounds);
            overlays[m.Key] = o;
        }
        else
        {
            o.MoveTo(m.Bounds);
        }
        o.SetLayer(color, opacity);
        if (o.HasEffect)
        {
            if (!o.Visible) o.Show();
            o.KeepOnTop();
        }
        else if (o.Visible)
        {
            o.Hide();
        }

        settings.CurveApplied = curves.Values.Any(c => c.Active);
    }

    GammaControl CurveFor(MonitorEntry m)
    {
        if (curves.TryGetValue(m.Key, out var c) && c.Device == m.DeviceName) return c;
        c?.Restore();
        c = new GammaControl(m.DeviceName, curveLeftOver);
        curves[m.Key] = c;
        return c;
    }

    static string Status(MonitorSetting s)
    {
        if (!s.Enabled || (s.Level == 0 && s.Warmth == 0)) return "off";
        var parts = new List<string>();
        if (s.Level > 0) parts.Add("dim " + s.Level + "%");
        if (s.Warmth > 0) parts.Add(ColorTemp.Kelvin(s.Warmth) + " K");
        return string.Join(", ", parts);
    }

    void FillMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        var open = new ToolStripMenuItem("Open Nox Screen Filter", null, (_, _) => form.ShowAndFocus());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());
        foreach (var m in monitors)
        {
            var s = settings.For(m.Key);
            string key = m.Key;
            string detail = s.Level > 0 || s.Warmth > 0 ? "  (" + Status(new MonitorSetting { Enabled = true, Level = s.Level, Warmth = s.Warmth }) + ")" : "";
            var item = new ToolStripMenuItem(m.Title + detail) { Checked = s.Enabled };
            item.Click += (_, _) => SetEnabled(key, !settings.For(key).Enabled);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripMenuItem("All off", null, (_, _) => SetAll(false)));
        menu.Items.Add(new ToolStripMenuItem("Identify monitors", null, (_, _) => Identify()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => Quit()));
    }

    void UpdateTooltip()
    {
        var parts = monitors.Select(m => "Monitor " + m.Number + ": " + Status(settings.For(m.Key)));
        string text = "Nox Screen Filter\n" + string.Join("\n", parts);
        tray.Text = text.Length > 127 ? text[..127] : text;
    }

    void RestoreCurves()
    {
        foreach (var c in curves.Values) c.Restore();
        if (settings.CurveApplied)
        {
            settings.CurveApplied = false;
            settings.Save();
        }
    }

    public void Quit()
    {
        if (quitting) return;
        quitting = true;
        timer.Stop();
        foreach (var w in identifying.ToList()) w.Close();
        RestoreCurves();
        tray.Visible = false;
        tray.Dispose();
        foreach (var o in overlays.Values) o.Dispose();
        overlays.Clear();
        form.Dispose();
        ExitThread();
    }

    static Icon LoadIcon(Size size)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("nox.ico");
        return stream != null ? new Icon(stream, size) : SystemIcons.Application;
    }
}
