using System.Drawing;
using System.Runtime.InteropServices;

namespace NoxScreenFilter;

enum ColorMode { Sdr, Wcg, Hdr }

sealed class MonitorEntry
{
    public string Key = "";          // stable id used for saved settings
    public string DeviceName = "";   // \\.\DISPLAY1
    public string Model = "";        // e.g. "LG ULTRAGEAR" (may be empty); "A + B" when duplicated
    public Rectangle Bounds;         // physical pixels
    public bool Primary;
    public bool BuiltIn;             // laptop / tablet panel
    public int Screens = 1;          // >1 when Windows duplicates this desktop on several screens
    public ColorMode Mode;
    public int Number;               // 1.. from left to right
    public string Position = "";     // "left of main", "above main", ...
    public bool Single;              // the only monitor

    public bool Hdr => Mode == ColorMode.Hdr;

    // A name for people: the model, or what kind of screen it is.
    public string Name => Model.Length > 0 ? Model : BuiltIn ? "Built-in display" : "";

    public string Title => Name.Length > 0 ? "Monitor " + Number + " \u00B7 " + Name : "Monitor " + Number;

    public string Details
    {
        get
        {
            var parts = new List<string> { Bounds.Width + " \u00D7 " + Bounds.Height };
            if (Position.Length > 0) parts.Add(Position);
            if (Primary && !Single) parts.Add("main display");
            if (Screens > 1) parts.Add("duplicated on " + Screens + " screens");
            if (Hdr) parts.Add("HDR");
            return string.Join(", ", parts);
        }
    }

    public string Signature => Key + "@" + Bounds + "/" + Mode + "/" + Model + "/" + Primary;
}

static class Monitors
{
    public static List<MonitorEntry> GetAll()
    {
#if DEBUG
        // For testing other setups: NOX_FAKE_MONITORS="Name|x,y,w,h|flags;..." (flags: main hdr wcg builtin dup2)
        string fake = Environment.GetEnvironmentVariable("NOX_FAKE_MONITORS");
        if (!string.IsNullOrEmpty(fake)) return Arrange(ParseFake(fake));
#endif
        return Arrange(Read());
    }

    // Sorts left to right (then top to bottom), numbers them, makes keys unique and describes positions.
    public static List<MonitorEntry> Arrange(List<MonitorEntry> list)
    {
        list.Sort((a, b) => a.Bounds.Left != b.Bounds.Left ? a.Bounds.Left.CompareTo(b.Bounds.Left) : a.Bounds.Top.CompareTo(b.Bounds.Top));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            m.Number = i + 1;
            m.Single = list.Count == 1;
            if (m.Key.Length == 0) m.Key = m.DeviceName.Length > 0 ? m.DeviceName : "monitor" + m.Number;
            if (!seen.Add(m.Key))
            {
                string k = m.Key + "#" + m.DeviceName;
                for (int n = 2; !seen.Add(k); n++) k = m.Key + "#" + n;
                m.Key = k;
            }
        }

        var main = list.FirstOrDefault(m => m.Primary);
        if (main == null && list.Count > 0)
        {
            // Windows always has a main display at 0,0; if none is marked, use that one (or the first).
            main = list.FirstOrDefault(m => m.Bounds.Contains(0, 0)) ?? list[0];
            main.Primary = true;
        }
        foreach (var m in list)
            m.Position = m == main ? "" : PositionOf(m.Bounds, main.Bounds);
        return list;
    }

    static string PositionOf(Rectangle m, Rectangle main)
    {
        string h = m.Right <= main.Left ? "left" : m.Left >= main.Right ? "right" : "";
        string v = m.Bottom <= main.Top ? "above" : m.Top >= main.Bottom ? "below" : "";
        if (h.Length > 0 && v.Length > 0) return v + " " + h + " of main";
        if (h.Length > 0) return h + " of main";
        if (v.Length > 0) return v + " main";
        return "";
    }

    static List<MonitorEntry> Read()
    {
        var info = DisplayInfo();
        var list = new List<MonitorEntry>();

        Native.MonitorEnumProc proc = (IntPtr hMon, IntPtr hdc, ref Native.RECT rc, IntPtr data) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(hMon, ref mi))
            {
                string dev = mi.szDevice ?? "";
                info.TryGetValue(dev, out var d);
                var r = mi.rcMonitor;
                list.Add(new MonitorEntry
                {
                    DeviceName = dev,
                    Model = d == null ? "" : string.Join(" + ", d.Names.Where(n => n.Length > 0).Distinct()),
                    Key = d != null && d.Path.Length > 0 ? d.Path : dev,
                    Bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                    Primary = (mi.dwFlags & 1) != 0,
                    BuiltIn = d != null && d.BuiltIn,
                    Screens = d == null ? 1 : Math.Max(1, d.Names.Count),
                    Mode = d?.Mode ?? ColorMode.Sdr,
                });
            }
            return true;
        };
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
        GC.KeepAlive(proc);
        return list;
    }

    sealed class SourceInfo
    {
        public readonly List<string> Names = new();
        public string Path = "";
        public bool BuiltIn;
        public ColorMode Mode;
    }

    // \\.\DISPLAYn -> the screens showing it: model names, stable device path, built-in?, HDR?
    static Dictionary<string, SourceInfo> DisplayInfo()
    {
        var result = new Dictionary<string, SourceInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Native.GetDisplayConfigBufferSizes(Native.QDC_ONLY_ACTIVE_PATHS, out uint np, out uint nm) != 0) return result;
            var paths = new Native.DISPLAYCONFIG_PATH_INFO[np];
            var modes = new Native.DISPLAYCONFIG_MODE_INFO[nm];
            if (Native.QueryDisplayConfig(Native.QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return result;

            for (int i = 0; i < np; i++)
            {
                var p = paths[i];
                var src = new Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                src.header.type = 1; // GET_SOURCE_NAME
                src.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
                src.header.adapterId = p.sourceInfo.adapterId;
                src.header.id = p.sourceInfo.id;
                if (Native.DisplayConfigGetDeviceInfo(ref src) != 0 || string.IsNullOrEmpty(src.viewGdiDeviceName)) continue;

                var tgt = new Native.DISPLAYCONFIG_TARGET_DEVICE_NAME();
                tgt.header.type = 2; // GET_TARGET_NAME
                tgt.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_TARGET_DEVICE_NAME>();
                tgt.header.adapterId = p.targetInfo.adapterId;
                tgt.header.id = p.targetInfo.id;
                bool named = Native.DisplayConfigGetDeviceInfo(ref tgt) == 0;

                if (!result.TryGetValue(src.viewGdiDeviceName, out var s))
                {
                    s = new SourceInfo();
                    result[src.viewGdiDeviceName] = s;
                    if (named) s.Path = tgt.monitorDevicePath ?? "";
                    s.Mode = ColorModeOf(p.targetInfo.adapterId, p.targetInfo.id);
                }
                s.Names.Add(named ? (tgt.monitorFriendlyDeviceName ?? "").Trim() : "");
                uint tech = p.targetInfo.outputTechnology;
                if (tech == Native.OUTPUT_INTERNAL || tech == Native.OUTPUT_DISPLAYPORT_EMBEDDED || tech == Native.OUTPUT_UDI_EMBEDDED)
                    s.BuiltIn = true;
            }
        }
        catch
        {
            // names are only cosmetic; HDR falls back to "not HDR"
        }
        return result;
    }

    static ColorMode ColorModeOf(Native.LUID adapter, uint target)
    {
        var c2 = new Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2();
        c2.header.type = 15; // GET_ADVANCED_COLOR_INFO_2 (Windows 11 24H2+)
        c2.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2>();
        c2.header.adapterId = adapter;
        c2.header.id = target;
        if (Native.DisplayConfigGetDeviceInfo(ref c2) == 0)
        {
            if ((c2.value & 2) == 0) return ColorMode.Sdr;
            return c2.activeColorMode == 2 ? ColorMode.Hdr : c2.activeColorMode == 1 ? ColorMode.Wcg : ColorMode.Sdr;
        }

        var c1 = new Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
        c1.header.type = 9; // GET_ADVANCED_COLOR_INFO (older Windows: advanced colour on = HDR)
        c1.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>();
        c1.header.adapterId = adapter;
        c1.header.id = target;
        if (Native.DisplayConfigGetDeviceInfo(ref c1) == 0 && (c1.value & 2) != 0) return ColorMode.Hdr;
        return ColorMode.Sdr;
    }

#if DEBUG
    public static List<MonitorEntry> ParseFake(string spec)
    {
        var list = new List<MonitorEntry>();
        int i = 0;
        foreach (var part in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split('|');
            var r = f[1].Split(',').Select(int.Parse).ToArray();
            string flags = f.Length > 2 ? f[2] : "";
            i++;
            list.Add(new MonitorEntry
            {
                Model = f[0],
                DeviceName = @"\\.\FAKE" + i,
                Key = "FAKE#" + f[0] + "#" + i,
                Bounds = new Rectangle(r[0], r[1], r[2], r[3]),
                Primary = flags.Contains("main"),
                BuiltIn = flags.Contains("builtin"),
                Screens = flags.Contains("dup2") ? 2 : 1,
                Mode = flags.Contains("hdr") ? ColorMode.Hdr : flags.Contains("wcg") ? ColorMode.Wcg : ColorMode.Sdr,
            });
        }
        return list;
    }
#endif
}
