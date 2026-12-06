using System.Drawing;

namespace NoxScreenFilter;

// A see-through, click-through layer covering one monitor (black to dim, amber to warm in HDR).
sealed class Overlay : Form
{
    Rectangle target;
    byte alpha;

    public Overlay(Rectangle bounds)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Text = "Nox Screen Filter layer";
        target = bounds;
        Bounds = bounds;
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

    public void MoveTo(Rectangle bounds)
    {
        target = bounds;
        if (IsHandleCreated && Visible) KeepOnTop();
    }

    // color: black to dim, amber-ish to warm; opacity 0..0.95
    public void SetLayer(Color color, double opacity)
    {
        if (BackColor != color) BackColor = color;
        alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 0.95) * 255);
        if (IsHandleCreated) Native.SetLayeredWindowAttributes(Handle, 0, alpha, Native.LWA_ALPHA);
    }

    public bool HasEffect => alpha > 0;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, alpha, Native.LWA_ALPHA);
    }

    // Put it back on top of other always-on-top windows (taskbar etc.) and on the exact monitor area.
    public void KeepOnTop()
    {
        if (!IsHandleCreated) return;
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, target.X, target.Y, target.Width, target.Height,
            Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_DPICHANGED:
                // The overlay is sized in physical pixels; ignore Windows' scaling suggestion.
                KeepOnTop();
                m.Result = IntPtr.Zero;
                return;
            case Native.WM_MOUSEACTIVATE:
                m.Result = (IntPtr)Native.MA_NOACTIVATE;
                return;
            case Native.WM_NCHITTEST:
                m.Result = (IntPtr)Native.HTTRANSPARENT;
                return;
        }
        base.WndProc(ref m);
    }
}
