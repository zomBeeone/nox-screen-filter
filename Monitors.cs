using System.Drawing;
using System.Runtime.InteropServices;

namespace NoxScreenFilter;

sealed class MonitorEntry
{
    public string Key = "";          // stable id used for saved settings
    public string DeviceName = "";   // \\.\DISPLAY1
    public string Model = "";        // e.g. "LG ULTRAGEAR" (may be empty)
    public Rectangle Bounds;         // physical pixels
    public bool Primary;
    public int Number;
    public string Side = "";         // "left" / "right" when there are two
    public bool Hdr;                 // Windows HDR is on for this monitor

    public string Title
    {
        get
        {
            string t = "Monitor " + Number;
            if (Model.Length > 0) t += " \u00B7 " + Model;
            return t;
        }
    }

    public string Details
    {
        get
        {
            var parts = new List<string> { Bounds.Width + " \u00D7 " + Bounds.Height };
            if (Side.Length > 0) parts.Add(Side);
            if (Primary) parts.Add("main display");
            if (Hdr) parts.Add("HDR");
            return string.Join(", ", parts);
        }
    }

    public string Signature => Key + "@" + Bounds + (Hdr ? "/hdr" : "");
}

static class Monitors
{
    public static List<MonitorEntry> GetAll()
    {
        var names = ModelNames();
        var list = new List<MonitorEntry>();

        Native.MonitorEnumProc proc = (IntPtr hMon, IntPtr hdc, ref Native.RECT rc, IntPtr data) =>
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfo(hMon, ref mi))
            {
                names.TryGetValue(mi.szDevice ?? "", out var n);
                var r = mi.rcMonitor;
                list.Add(new MonitorEntry
                {
                    DeviceName = mi.szDevice ?? "",
                    Model = (n.Model ?? "").Trim(),
                    Key = string.IsNullOrEmpty(n.Path) ? (mi.szDevice ?? "") : n.Path,
                    Bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom),
                    Primary = (mi.dwFlags & 1) != 0,
                    Hdr = n.Hdr,
                });
            }
            return true;
        };
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
        GC.KeepAlive(proc);

        list.Sort((a, b) => a.Bounds.X != b.Bounds.X ? a.Bounds.X.CompareTo(b.Bounds.X) : a.Bounds.Y.CompareTo(b.Bounds.Y));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.Count; i++)
        {
            list[i].Number = i + 1;
            if (!seen.Add(list[i].Key)) { list[i].Key += "#" + list[i].DeviceName; seen.Add(list[i].Key); }
        }
        if (list.Count == 2 && list[0].Bounds.Right <= list[1].Bounds.Left)
        {
            list[0].Side = "left";
            list[1].Side = "right";
        }
        return list;
    }

    // \\.\DISPLAYn -> (monitor model name, stable device path, HDR on)
    static Dictionary<string, (string Model, string Path, bool Hdr)> ModelNames()
    {
        var result = new Dictionary<string, (string, string, bool)>(StringComparer.OrdinalIgnoreCase);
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
                if (Native.DisplayConfigGetDeviceInfo(ref src) != 0) continue;

                var tgt = new Native.DISPLAYCONFIG_TARGET_DEVICE_NAME();
                tgt.header.type = 2; // GET_TARGET_NAME
                tgt.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_TARGET_DEVICE_NAME>();
                tgt.header.adapterId = p.targetInfo.adapterId;
                tgt.header.id = p.targetInfo.id;
                if (Native.DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;

                var color = new Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
                color.header.type = 9; // GET_ADVANCED_COLOR_INFO
                color.header.size = (uint)Marshal.SizeOf<Native.DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>();
                color.header.adapterId = p.targetInfo.adapterId;
                color.header.id = p.targetInfo.id;
                bool hdr = Native.DisplayConfigGetDeviceInfo(ref color) == 0 && (color.value & 2) != 0;

                if (!result.ContainsKey(src.viewGdiDeviceName))
                    result[src.viewGdiDeviceName] = (tgt.monitorFriendlyDeviceName, tgt.monitorDevicePath, hdr);
            }
        }
        catch
        {
            // names are only cosmetic
        }
        return result;
    }
}
