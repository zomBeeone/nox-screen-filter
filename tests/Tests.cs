using System.Drawing;
using NoxScreenFilter;

int failures = 0, checks = 0;
void Check(bool ok, string what)
{
    checks++;
    if (!ok) { failures++; Console.WriteLine("FAIL: " + what); }
}

MonitorEntry M(string model, int x, int y, int w, int h, bool main = false, string key = null,
               bool builtIn = false, int screens = 1, ColorMode mode = ColorMode.Sdr) =>
    new MonitorEntry
    {
        Model = model, Bounds = new Rectangle(x, y, w, h), Primary = main, BuiltIn = builtIn,
        Screens = screens, Mode = mode, DeviceName = @"\\.\DISPLAY" + (x + 10000) + "_" + y,
        Key = key ?? @"\\?\DISPLAY#" + model.Replace(" ", "") + "#5&1&0&UID" + (x + 10000) + y + "#{e6f07b5f}",
    };

void Show(string name, List<MonitorEntry> list)
{
    Console.WriteLine("-- " + name);
    foreach (var m in list) Console.WriteLine("   " + m.Title + "  |  " + m.Details);
}

// 1. The owner's setup: 4K OLED left (negative, offset up), 1080p LCD main
var a = Monitors.Arrange(new() { M("ASUS VG249Q1A", 0, 0, 1920, 1080, main: true), M("Odyssey G81SF", -3840, -823, 3840, 2160, mode: ColorMode.Hdr) });
Show("two side by side, mixed size", a);
Check(a[0].Model == "Odyssey G81SF" && a[0].Number == 1, "left monitor is number 1");
Check(a[0].Position == "left of main", "left position: " + a[0].Position);
Check(a[1].Details.Contains("main display") && a[1].Position == "", "main monitor says main");
Check(a[0].Details.EndsWith("HDR"), "HDR shown");

// 2. Single laptop with unnamed built-in panel
var b = Monitors.Arrange(new() { M("", 0, 0, 2560, 1600, main: true, builtIn: true) });
Show("single laptop", b);
Check(b[0].Title == "Monitor 1 \u00B7 Built-in display", "built-in title: " + b[0].Title);
Check(!b[0].Details.Contains("main"), "single monitor doesn't say main");
Check(b[0].Single, "single flag");

// 3. Three in a row, main in the middle
var c = Monitors.Arrange(new() { M("Right", 1920, 0, 1920, 1080), M("Main", 0, 0, 1920, 1080, main: true), M("Left", -1920, 0, 1920, 1080) });
Show("three in a row", c);
Check(c.Select(m => m.Model).SequenceEqual(new[] { "Left", "Main", "Right" }), "left-to-right order");
Check(c[0].Position == "left of main" && c[2].Position == "right of main" && c[1].Position == "", "row positions");

// 4. Stacked: TV above the main monitor
var d = Monitors.Arrange(new() { M("Main", 0, 0, 2560, 1440, main: true), M("TV", 0, -2160, 3840, 2160) });
Show("stacked", d);
Check(d[0].Model == "TV" && d[0].Position == "above main", "above: " + d[0].Position);
var d2 = Monitors.Arrange(new() { M("Main", 0, 0, 1920, 1080, main: true), M("Below", 200, 1080, 1920, 1080) });
Check(d2.First(m => m.Model == "Below").Position == "below main", "below");

// 5. Diagonal and portrait
var e = Monitors.Arrange(new() { M("Main", 0, 0, 1920, 1080, main: true), M("Diag", -1920, -1080, 1920, 1080), M("Portrait", 1920, -400, 1080, 1920) });
Show("diagonal + portrait", e);
Check(e.First(m => m.Model == "Diag").Position == "above left of main", "diagonal");
Check(e.First(m => m.Model == "Portrait").Position == "right of main", "portrait right");

// 6. Two identical monitors: different numbers and keys
var f = Monitors.Arrange(new() { M("DELL U2720Q", 0, 0, 3840, 2160, main: true), M("DELL U2720Q", 3840, 0, 3840, 2160) });
Show("identical models", f);
Check(f[0].Title != f[1].Title && f[0].Key != f[1].Key, "identical models are told apart");

// 7. Same key twice (odd drivers) gets made unique
var g = Monitors.Arrange(new() { M("X", 0, 0, 1920, 1080, main: true, key: "same"), M("X", 1920, 0, 1920, 1080, key: "same") });
Check(g[0].Key != g[1].Key, "duplicate keys made unique");

// 8. Nothing marked as main: the one at 0,0 becomes main
var h = Monitors.Arrange(new() { M("A", -1920, 0, 1920, 1080), M("B", 0, 0, 1920, 1080) });
Check(h.Count(m => m.Primary) == 1 && h[1].Primary && h[0].Position == "left of main", "main fallback");

// 9. Duplicated (clone) screens, wide colour mode, no name at all
var i = Monitors.Arrange(new() { M("ASUS + BenQ", 0, 0, 1920, 1080, main: true, screens: 2), M("", 1920, 0, 1920, 1080, mode: ColorMode.Wcg) });
Show("clone + unnamed", i);
Check(i[0].Details.Contains("duplicated on 2 screens"), "clone shown");
Check(i[1].Title == "Monitor 2", "unnamed title");
Check(!i[1].Details.Contains("HDR"), "WCG is not called HDR");

// 10. Empty list doesn't crash
Check(Monitors.Arrange(new()).Count == 0, "no monitors");

#if DEBUG
// 11. Fake monitor parser used for UI tests
var fake = Monitors.Arrange(Monitors.ParseFake("Main|0,0,1920,1080|main;Laptop|-1920,200,1920,1200|builtin hdr"));
Check(fake.Count == 2 && fake[0].BuiltIn && fake[0].Hdr && fake[1].Primary, "fake parser");
#endif

// 12. Settings follow a monitor to another port
var s = new Settings();
string oldPort = @"\\?\DISPLAY#SAM78CF#5&3a0891e5&0&UID24836#{e6f07b5f}";
string newPort = @"\\?\DISPLAY#SAM78CF#5&3a0891e5&0&UID99999#{e6f07b5f}";
s.For(oldPort).Enabled = true; s.For(oldPort).Level = 40; s.For(oldPort).Warmth = 25;
s.AdoptIfNew(newPort, new HashSet<string> { newPort });
Check(s.For(newPort).Enabled && s.For(newPort).Level == 40 && s.For(newPort).Warmth == 25, "settings moved with the monitor");
var s2 = new Settings();
s2.For(oldPort).Level = 40;
string twin = @"\\?\DISPLAY#SAM78CF#5&3a0891e5&0&UID11111#{e6f07b5f}";
s2.AdoptIfNew(twin, new HashSet<string> { oldPort, twin });
Check(s2.For(twin).Level == new MonitorSetting().Level, "a second identical monitor does not take the connected one's settings");
Check(Settings.HardwareId(@"\\.\DISPLAY1") == null && Settings.HardwareId(oldPort) == "SAM78CF", "hardware id");

// 13. Warmth maths
Check(ColorTemp.Kelvin(0) == 6500 && ColorTemp.Kelvin(100) == 2000, "kelvin range");
var neutral = ColorTemp.Multipliers(6500);
Check(Math.Abs(neutral.R - 1) < 1e-9 && Math.Abs(neutral.B - 1) < 1e-9, "6500 K is neutral");
var warm = ColorTemp.Multipliers(3000);
Check(warm.R == 1 && warm.G < 1 && warm.B < warm.G, "3000 K cuts blue most");
var dimOnly = ColorTemp.Layer(0.3, (1.0, 1.0, 1.0));
Check(dimOnly.Color.ToArgb() == Color.Black.ToArgb() && Math.Abs(dimOnly.Alpha - 0.3) < 1e-9, "dim only = black layer");
var amber = ColorTemp.Layer(0.1, ColorTemp.Multipliers(4250));
Check(amber.Color.B == 0 && amber.Color.R > amber.Color.G && amber.Alpha > 0.1, "warm layer is amber");
Check(ColorTemp.Layer(0, (1.0, 1.0, 1.0)).Alpha == 0, "nothing = no layer");
Check(ColorTemp.Layer(0.9, ColorTemp.Multipliers(2000)).Alpha <= 0.95, "layer never opaque");

Console.WriteLine($"\n{checks - failures}/{checks} checks passed");
return failures == 0 ? 0 : 1;
