using System.Drawing;

namespace NoxScreenFilter;

// Colour temperature: warmth 0 = 6500 K (normal), 100 = 2000 K (very warm, little blue).
static class ColorTemp
{
    public const int Neutral = 6500;

    public static int Kelvin(int warmth) => Neutral - Math.Clamp(warmth, 0, 100) * 45;

    // Red/green/blue multipliers (0..1) for a colour temperature, relative to 6500 K.
    public static (double R, double G, double B) Multipliers(int kelvin)
    {
        var c = Blackbody(kelvin);
        var w = Blackbody(Neutral);
        return (Math.Min(1, c.R / w.R), Math.Min(1, c.G / w.G), Math.Min(1, c.B / w.B));
    }

    // Approximation of black-body colour (Tanner Helland).
    static (double R, double G, double B) Blackbody(int kelvin)
    {
        double t = kelvin / 100.0, r, g, b;
        if (t <= 66)
        {
            r = 255;
            g = 99.4708025861 * Math.Log(t) - 161.1195681661;
        }
        else
        {
            r = 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            g = 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        }
        if (t >= 66) b = 255;
        else if (t <= 19) b = 0;
        else b = 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        return (Math.Clamp(r, 1, 255), Math.Clamp(g, 1, 255), Math.Clamp(b, 1, 255));
    }

    // Colour layer for monitors where the colour curve can't be used (HDR).
    // A layer can only mix a colour in, so to make white look warm it adds some amber,
    // which also lifts black a little.
    public static (Color Color, double Alpha) Layer(double dim, (double R, double G, double B) m)
    {
        double keep = 1 - dim;
        double tr = keep * m.R, tg = keep * m.G, tb = keep * m.B; // what white should become
        double a = Math.Clamp(1 - Math.Min(tb, Math.Min(tg, tr)), 0, 0.95);
        if (a < 0.004) return (Color.Black, 0);
        int Ch(double target) => (int)Math.Round(Math.Clamp((target - (1 - a)) / a, 0, 1) * 255);
        return (Color.FromArgb(Ch(tr), Ch(tg), Ch(tb)), a);
    }
}

// Changes one monitor's colour curve (gamma ramp). Black stays black, but Windows ignores it in HDR
// and limits how far it may go, so we back off until Windows accepts the curve.
sealed class GammaControl
{
    readonly string device;
    readonly ushort[] baseline;
    ushort[] applied;

    public bool Limited { get; private set; }   // Windows refused the full strength
    public bool Active => applied != null;

    public GammaControl(string device, bool startFromIdentity)
    {
        this.device = device;
        baseline = Identity();
        if (!startFromIdentity)
        {
            var current = new ushort[768];
            if (WithDc(dc => Native.GetDeviceGammaRamp(dc, current))) baseline = current;
        }
    }

    public string Device => device;

    // Returns false if the monitor doesn't take colour curves at all.
    public bool Set((double R, double G, double B) m)
    {
        if (m.R >= 0.999 && m.G >= 0.999 && m.B >= 0.999) { Restore(); return true; }

        var full = Build(m, 1);
        if (WithDc(dc => Native.SetDeviceGammaRamp(dc, full))) { applied = full; Limited = false; return true; }

        // Too strong for Windows: find the strongest curve it accepts.
        double lo = 0, hi = 1;
        ushort[] best = null;
        for (int i = 0; i < 8; i++)
        {
            double t = (lo + hi) / 2;
            var r = Build(m, t);
            if (WithDc(dc => Native.SetDeviceGammaRamp(dc, r))) { best = r; lo = t; } else hi = t;
        }
        if (best == null) { Restore(); return false; }
        WithDc(dc => Native.SetDeviceGammaRamp(dc, best));
        applied = best;
        Limited = true;
        return true;
    }

    public void Restore()
    {
        if (applied == null) return;
        WithDc(dc => Native.SetDeviceGammaRamp(dc, baseline));
        applied = null;
        Limited = false;
    }

    // Windows resets curves after sleep, display changes, some games... put ours back.
    public void KeepApplied()
    {
        if (applied == null) return;
        var current = new ushort[768];
        if (!WithDc(dc => Native.GetDeviceGammaRamp(dc, current))) return;
        for (int i = 0; i < 768; i++)
        {
            if (Math.Abs(current[i] - applied[i]) > 300)
            {
                WithDc(dc => Native.SetDeviceGammaRamp(dc, applied));
                return;
            }
        }
    }

    ushort[] Build((double R, double G, double B) m, double strength)
    {
        double[] k = { 1 - strength * (1 - m.R), 1 - strength * (1 - m.G), 1 - strength * (1 - m.B) };
        var r = new ushort[768];
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < 256; i++)
                r[c * 256 + i] = (ushort)Math.Round(baseline[c * 256 + i] * k[c]);
        return r;
    }

    static ushort[] Identity()
    {
        var r = new ushort[768];
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < 256; i++)
                r[c * 256 + i] = (ushort)(i * 257);
        return r;
    }

    bool WithDc(Func<IntPtr, bool> action)
    {
        IntPtr dc = Native.CreateDC(null, device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return action(dc); }
        finally { Native.DeleteDC(dc); }
    }
}
