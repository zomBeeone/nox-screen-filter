using System.Drawing;
using System.Drawing.Drawing2D;

namespace NoxScreenFilter;

// A small picture of how the monitors are arranged, like Windows' display settings.
// Each monitor is drawn with its number and shaded by its current dim and warmth. Click one to identify it.
sealed class MonitorMap : Control
{
    IReadOnlyList<MonitorEntry> monitors = Array.Empty<MonitorEntry>();
    Func<string, MonitorSetting> settingFor = _ => new MonitorSetting();
    readonly List<(MonitorEntry Monitor, RectangleF Box)> boxes = new();
    MonitorEntry hover;

    public event Action<MonitorEntry> MonitorClicked;

    public MonitorMap()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Cursor = Cursors.Hand;
    }

    public void SetMonitors(IReadOnlyList<MonitorEntry> list, Func<string, MonitorSetting> settings)
    {
        monitors = list;
        settingFor = settings;
        Invalidate();
    }

    void Layout_()
    {
        boxes.Clear();
        if (monitors.Count == 0) return;
        var all = monitors.Select(m => m.Bounds).Aggregate(Rectangle.Union);
        float pad = LogicalToDeviceUnits(6);
        float scale = Math.Min((Width - 2 * pad) / all.Width, (Height - 2 * pad) / all.Height);
        float ox = (Width - all.Width * scale) / 2, oy = (Height - all.Height * scale) / 2;
        float gap = Math.Max(1, LogicalToDeviceUnits(2));
        foreach (var m in monitors)
        {
            var r = new RectangleF(ox + (m.Bounds.X - all.X) * scale, oy + (m.Bounds.Y - all.Y) * scale,
                m.Bounds.Width * scale, m.Bounds.Height * scale);
            r.Inflate(-gap, -gap);
            boxes.Add((m, r));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Layout_();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        foreach (var (m, r) in boxes)
        {
            // Show how the screen looks with its filter: darker with dim, warmer with warmth.
            var s = settingFor(m.Key);
            double keep = s.Enabled ? 1 - s.Level / 100.0 : 1;
            var w = s.Enabled && s.Warmth > 0 ? ColorTemp.Multipliers(ColorTemp.Kelvin(s.Warmth)) : (1.0, 1.0, 1.0);
            Color face = Color.FromArgb((int)(96 * keep * w.Item1) + 20, (int)(112 * keep * w.Item2) + 20, (int)(150 * keep * w.Item3) + 20);

            using (var b = new SolidBrush(face)) g.FillRectangle(b, r);
            Color edge = m == hover ? Color.FromArgb(255, 204, 92) : Color.FromArgb(150, 160, 180);
            using (var p = new Pen(edge, m == hover ? LogicalToDeviceUnits(2) : 1)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);

            float big = Math.Max(8, Math.Min(r.Height * 0.42f, r.Width * 0.42f));
            using var numFont = new Font("Segoe UI", big, FontStyle.Bold, GraphicsUnit.Pixel);
            string num = m.Number.ToString();
            var size = g.MeasureString(num, numFont);
            float small = Math.Max(8, Math.Min(LogicalToDeviceUnits(11), r.Height * 0.16f));
            using var nameFont = new Font("Segoe UI", small, GraphicsUnit.Pixel);
            string label = m.Primary && !m.Single ? "main" : "";
            bool showLabel = label.Length > 0 && r.Height > size.Height + small * 1.6f;
            float top = r.Y + (r.Height - size.Height - (showLabel ? small * 1.3f : 0)) / 2;
            g.DrawString(num, numFont, Brushes.White, r.X + (r.Width - size.Width) / 2, top);
            if (showLabel)
            {
                var ls = g.MeasureString(label, nameFont);
                using var lb = new SolidBrush(Color.FromArgb(220, 225, 235));
                g.DrawString(label, nameFont, lb, r.X + (r.Width - ls.Width) / 2, top + size.Height - small * 0.2f);
            }
        }
    }

    MonitorEntry Hit(Point p) => boxes.FirstOrDefault(b => b.Box.Contains(p)).Monitor;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = Hit(e.Location);
        if (h != hover) { hover = h; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != null) { hover = null; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var m = Hit(e.Location);
        if (m != null) MonitorClicked?.Invoke(m);
    }
}

// A big number shown in the middle of a monitor for a few seconds, so you know which screen is which.
sealed class IdentifyWindow : Form
{
    readonly Rectangle target;
    readonly string number, name;
    readonly System.Windows.Forms.Timer life;
    readonly int numberPx, namePx;

    public IdentifyWindow(MonitorEntry m, int milliseconds)
    {
        number = m.Number.ToString();
        name = m.Name;
        int h = Math.Clamp(m.Bounds.Height / 4, 120, 600);
        numberPx = (int)(h * 0.52);
        namePx = Math.Max(12, (int)(h * 0.1));
        int w = h;
        if (name.Length > 0)
        {
            using var f = new Font("Segoe UI", namePx, GraphicsUnit.Pixel);
            w = Math.Max(w, TextRenderer.MeasureText(name, f).Width + namePx * 3);
        }
        w = Math.Min(w, m.Bounds.Width - 20);
        target = new Rectangle(m.Bounds.X + (m.Bounds.Width - w) / 2, m.Bounds.Y + (m.Bounds.Height - h) / 2, w, h);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(24, 26, 34);
        Text = "Nox Screen Filter: monitor " + number;
        Bounds = target;
        DoubleBuffered = true;

        life = new System.Windows.Forms.Timer { Interval = milliseconds };
        life.Tick += (_, _) => Close();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW
                        | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, 240, Native.LWA_ALPHA);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        KeepOnTop();
        life.Start();
    }

    public void KeepOnTop()
    {
        if (!IsHandleCreated) return;
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, target.X, target.Y, target.Width, target.Height,
            Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int border = Math.Max(3, Height / 60);
        using (var p = new Pen(Color.FromArgb(255, 204, 92), border))
            g.DrawRectangle(p, border / 2f, border / 2f, Width - border, Height - border);

        using var numFont = new Font("Segoe UI", numberPx, FontStyle.Bold, GraphicsUnit.Pixel);
        using var nameFont = new Font("Segoe UI", namePx, GraphicsUnit.Pixel);
        var ns = g.MeasureString(number, numFont);
        float total = ns.Height + (name.Length > 0 ? namePx * 1.4f : 0);
        float top = (Height - total) / 2;
        g.DrawString(number, numFont, Brushes.White, (Width - ns.Width) / 2, top);
        if (name.Length > 0)
        {
            var ms = g.MeasureString(name, nameFont);
            using var b = new SolidBrush(Color.FromArgb(200, 205, 215));
            g.DrawString(name, nameFont, b, (Width - ms.Width) / 2, top + ns.Height - namePx * 0.1f);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_DPICHANGED) { KeepOnTop(); m.Result = IntPtr.Zero; return; }
        if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        life.Dispose();
        base.OnFormClosed(e);
    }
}
