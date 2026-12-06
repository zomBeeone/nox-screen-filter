# Nox Screen Filter

A small Windows tray app that dims and warms each monitor separately.
Works on OLED and LCD screens, with mixed resolutions and scaling.

![Nox Screen Filter window](docs/screenshot.png)

## Features

- **Per monitor:** an on/off switch, a **Dim** slider (0–90 %) and a **Warmth** slider (6500 K down to 2000 K) for every monitor.
- **Tray icon:** closing the window keeps the filter running. Left-click the moon icon to open the window; right-click to switch monitors on or off, or quit.
- **Start with Windows:** optional; it then starts hidden in the tray.
- **Remembers your settings** for each monitor, even if monitors are unplugged and plugged back in.
- **Never fully black:** dimming stops at 90 % so you can always see the screen.

## How it works

**Dim** puts a black, see-through layer over the monitor. Clicks go straight through it. It works on any screen, in SDR and HDR.

**Warmth** cuts blue light. The app picks the method for each monitor:

| Monitor | Method | Result |
|---|---|---|
| SDR (normal) | Changes the monitor's colour curve | Clean: black stays black. Windows lets programs go down to about 3200 K; below that the warmest settings look alike. |
| HDR on | Amber see-through layer | Works, but dark areas get a faint amber glow. Windows Night Light warms HDR screens without the glow. |

The app puts the colour curve back to normal when you turn warmth off or quit. If it is closed by force, the next start fixes the curve.

## Limits

- The mouse pointer, the lock screen and admin (UAC) prompts are not filtered.
- Games in true exclusive fullscreen may draw over the layer. Most games today use borderless fullscreen, which is filtered.
- Screenshots include the dimming.
- On LCDs the backlight stays as it is: the picture is darker, but power use doesn't change. For that, lower the monitor's own brightness.
- Don't use the warmth slider together with Windows Night Light on the same SDR monitor; they change the same thing.

## Build

Needs Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
.\build.ps1
```

This makes `dist\NoxScreenFilter.exe`, a single file that runs on any PC with the .NET 10 Desktop Runtime.

`make-icon.ps1` redraws the icon (`nox.ico`).

## Settings

Stored in `%APPDATA%\NoxScreenFilter\settings.txt`. The startup entry is `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\NoxScreenFilter`.

## License

MIT, see [LICENSE](LICENSE).
