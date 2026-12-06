using Microsoft.Win32;

namespace NoxScreenFilter;

sealed class MonitorSetting
{
    public bool Enabled;
    public int Level = 30;  // dim, percent of darkening (0..90)
    public int Warmth;      // 0 = normal colours, 100 = 2000 K
}

sealed class Settings
{
    public const int MaxLevel = 90; // never fully black, so you can always see the screen

    readonly Dictionary<string, MonitorSetting> map = new(StringComparer.OrdinalIgnoreCase);

    // True while a colour curve is applied. If the app was killed, the next start
    // knows the current curve is ours and not the monitor's own.
    public bool CurveApplied;

    static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
#if DEBUG
    static string FilePath => Path.Combine(AppData, "NoxScreenFilter-dev", "settings.txt");
    static string OldFilePath => FilePath;
#else
    static string FilePath => Path.Combine(AppData, "NoxScreenFilter", "settings.txt");
    static string OldFilePath => Path.Combine(AppData, "ScreenDimmer", "settings.txt"); // name before 1.0
#endif

    public MonitorSetting For(string key)
    {
        if (!map.TryGetValue(key, out var s)) { s = new MonitorSetting(); map[key] = s; }
        return s;
    }

    // A monitor plugged into another port gets a new id. If we have nothing for it yet,
    // take the settings of the same model that isn't connected now.
    public void AdoptIfNew(string key, ICollection<string> connected)
    {
        if (map.ContainsKey(key)) return;
        string hw = HardwareId(key);
        if (hw == null) return;
        foreach (var kv in map)
        {
            if (!connected.Contains(kv.Key) && HardwareId(kv.Key) == hw)
            {
                map[key] = new MonitorSetting { Enabled = kv.Value.Enabled, Level = kv.Value.Level, Warmth = kv.Value.Warmth };
                return;
            }
        }
    }

    // \\?\DISPLAY#SAM78CF#5&3a0891e5&0&UID24836#{...} -> "SAM78CF" (maker + model code from the monitor)
    public static string HardwareId(string key)
    {
        if (!key.StartsWith(@"\\?\DISPLAY#", StringComparison.OrdinalIgnoreCase)) return null;
        var parts = key.Split('#');
        return parts.Length > 2 && parts[1].Length > 0 ? parts[1].ToUpperInvariant() : null;
    }

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            string path = File.Exists(FilePath) ? FilePath : File.Exists(OldFilePath) ? OldFilePath : null;
            if (path == null) return s;
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split('\t');
                if (p.Length >= 2 && p[0] == "#curve") { s.CurveApplied = p[1] == "1"; continue; }
                if (p.Length < 3 || !int.TryParse(p[2], out int level)) continue;
                int warmth = p.Length >= 4 && int.TryParse(p[3], out int w) ? w : 0;
                s.map[p[0]] = new MonitorSetting
                {
                    Enabled = p[1] == "1",
                    Level = Math.Clamp(level, 0, MaxLevel),
                    Warmth = Math.Clamp(warmth, 0, 100),
                };
            }
        }
        catch { }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var lines = new List<string> { "#curve\t" + (CurveApplied ? "1" : "0") };
            lines.AddRange(map.Select(kv => kv.Key + "\t" + (kv.Value.Enabled ? "1" : "0") + "\t" + kv.Value.Level + "\t" + kv.Value.Warmth));
            File.WriteAllLines(FilePath, lines);
        }
        catch { }
    }
}

static class StartWithWindows
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
#if DEBUG
    const string Name = "NoxScreenFilter-dev";
    const string OldName = "NoxScreenFilter-dev-old";
#else
    const string Name = "NoxScreenFilter";
    const string OldName = "ScreenDimmer";
#endif

    static string Command => "\"" + Environment.ProcessPath + "\" /tray";

    public static bool IsOn
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string;
        }
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(Name, Command);
        else k.DeleteValue(Name, false);
    }

    // Point the startup entry at this exe (it may have moved) and take over the old name's entry.
    public static void FixPath()
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k.GetValue(OldName) is string) { k.DeleteValue(OldName, false); k.SetValue(Name, Command); }
            }
            if (IsOn) Set(true);
        }
        catch { }
    }
}
