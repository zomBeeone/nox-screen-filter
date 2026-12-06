# Nox Screen Filter

A small Windows tray app that dims and warms each monitor separately.
Works with any number of monitors in any arrangement: OLED or LCD, SDR or HDR, mixed resolutions and scaling, laptops and desktops.

![Nox Screen Filter window](docs/screenshot.png)

## Features

- **Per monitor:** an on/off switch, a **Dim** slider (0–90 %) and a **Warmth** slider (6500 K down to 2000 K) for every monitor.
- **Monitor map:** a small picture of your monitor layout, like Windows' display settings. Each monitor shows its number and is shaded by its current filter. Click one to see which screen it is.
- **Identify monitors:** shows a big number and the model name in the middle of every screen for a few seconds.
- **Clear names:** monitors are listed by model name (e.g. "Odyssey G81SF"), resolution and position ("left of main", "above main"...). Laptop screens show as "Built-in display"; duplicated screens and HDR are marked.
- **Tray icon:** closing the window keeps the filter running. Left-click the moon icon to open the window; right-click to switch monitors on or off, identify them, or quit.
- **Start with Windows:** optional; it then starts hidden in the tray.
- **Remembers your settings** for each monitor, also when you unplug it or move it to another port.
- **Never fully black:** dimming stops at 90 % so you can always see the screen.

Monitors are numbered from left to right. These numbers can differ from the ones in Windows' display settings; use **Identify monitors** to see which is which.

## How it works

**Dim** puts a black, see-through layer over the monitor. Clicks go straight through it. It works on any screen, in SDR and HDR.

**Warmth** cuts blue light. The app picks the method for each monitor:

| Monitor | Method | Result |
|---|---|---|
| SDR (normal) | Changes the monitor's colour curve | Clean: black stays black. Windows lets programs go down to about 3200 K; below that the warmest settings look alike. |
| HDR on, or Windows' automatic colour management on | Amber see-through layer | Works, but dark areas get a faint amber glow. Windows Night Light warms HDR screens without the glow. |

The app puts the colour curve back to normal when you turn warmth off or quit. If it is closed by force, the next start fixes the curve.

The app checks the monitors every second, so plugging in, unplugging, rearranging, rotating or switching HDR on or off is picked up without restarting it.

## Download and requirements

Windows 10 or 11, 64-bit. Two builds:

- `NoxScreenFilter.exe` (small): needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). If it's missing, Windows offers to download it the first time you start the app.
- `standalone\NoxScreenFilter.exe` (about 50 MB): runs on any PC, nothing to install.

No installer: put the exe anywhere and run it.

## Limits

- The mouse pointer, the lock screen and admin (UAC) prompts are not filtered.
- Games in true exclusive fullscreen may draw over the layer. Most games today use borderless fullscreen, which is filtered.
- Screenshots include the dimming.
- On LCDs the backlight stays as it is: the picture is darker, but power use doesn't change. For that, lower the monitor's own brightness.
- Don't use the warmth slider together with Windows Night Light on the same SDR monitor; they change the same thing.

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
.\build.ps1               # tests, then dist\NoxScreenFilter.exe
.\build.ps1 -Standalone   # also dist\standalone\NoxScreenFilter.exe
```

`tests\` checks how monitors are ordered, named and placed for many setups (single laptop, three in a row, stacked, diagonal, portrait, identical models, duplicated screens, HDR...), and the warmth maths. Run it alone with `dotnet run --project tests\Nox.Tests.csproj`.

Debug builds can pretend to have other monitors, to try the window with setups you don't own:

```powershell
$env:NOX_FAKE_MONITORS = "Main|0,0,2560,1440|main;Side|-1920,180,1920,1080;TV|0,-2160,3840,2160|hdr"
dotnet run -c Debug
```

Each monitor is `name|x,y,width,height|flags` with flags `main`, `hdr`, `wcg`, `builtin`, `dup2`. Debug builds use their own settings and can run beside the normal app.

`make-icon.ps1` redraws the icon (`nox.ico`).

## Settings

Stored in `%APPDATA%\NoxScreenFilter\settings.txt`. The startup entry is `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\NoxScreenFilter`.

## License

MIT, see [LICENSE](LICENSE).
