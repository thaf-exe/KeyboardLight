# Keyboard Light

Animated per-key lighting for the Lenovo Legion 7i Gen 9, without Lenovo Vantage.

![Keyboard Light showing the Silk theme](docs/screenshot.png)

- **21 themes**, from shooting stars, constellations and aurora to calm ones like Silk, Pearl and Sunset
- **Color presets** for each theme, or pick your own colors, speed and brightness
- **Your own designs:** set the color and blink or pulse timing of every key
- Runs quietly in the tray and can start with Windows

## Will it work on my laptop?

It is made for and tested on the **Legion 7 16IRX9** (Legion 7i Gen 9) with per-key RGB and a **US keyboard**.
On other keyboard layouts most keys should work, but a few may stay dark.

Other Legion models use a different keyboard controller and are not supported. To check yours, run this in
PowerShell. If it prints nothing, the app will not find your keyboard:

```powershell
Get-PnpDevice -PresentOnly | Where-Object InstanceId -match 'VID_048D&PID_C997' | Select-Object -First 1
```

You need 64-bit Windows 11.

## Install

1. Download **KeyboardLight.zip** from the [latest release](../../releases/latest).
2. Right-click it, choose **Extract All**, and open the extracted folder.
3. Double-click **Install.cmd** and approve the admin prompt.

Windows may warn that the publisher is unknown, because the app is not code-signed. Choose **More info**, then
**Run anyway** if you trust it, or build it from source as described below.

To update, do the same with the newer zip. To uninstall, use **Settings > Apps** in Windows. Your settings and designs
stay in `%AppData%\KeyboardLight`; delete that folder too if you don't want them.

## Good to know

- **Vantage:** both programs control the same lights, so the app closes Vantage when it starts and opens it again when
  you exit. This is why it needs admin rights. You can turn it off in Settings. Fn keys keep working, but features that
  Vantage runs in the background, such as custom fan profiles, may pause while it is closed.
- **Closing the window** keeps the lights running. To quit, right-click the tray icon and choose **Exit**.
- **Lights frozen?** That can happen if the app is ended in Task Manager. Open it again to fix it.
- The lighting profiles stored on your keyboard are never changed.

## Building from source

With the [.NET 10 SDK](https://dotnet.microsoft.com/download), run `Install.cmd` to build and install, or
`dotnet run --project src/KeyboardLight.App` to try it.

| Path | What it does |
|---|---|
| `src/KeyboardLight.Core` | Keyboard protocol, key layout, effects, engine, settings, Vantage control |
| `src/KeyboardLight.App` | Window, tray icon, startup |
| `src/KeyboardLight.Probe` | Command-line checks |
| `tools` | Installer, packaging and the window test |

### Adding a theme

1. In `Effects.cs`, add a class that extends `Effect`. `Render` gets the time in seconds and a palette, and fills one
   color (0 to 1 per channel) per key. `Keys[i].CX` and `CY` are key positions in key widths.
2. Add an entry to `EffectCatalog.All` with its default colors and at least five presets. The list, thumbnail, color
   controls, presets and tray menu follow from it.
3. Run the first check below.

### Checks

```
dotnet run --project src/KeyboardLight.Probe -- --selftest   # themes, timing, settings; no keyboard needed
dotnet run --project src/KeyboardLight.Probe -- --engine     # real keyboard; exit the app first
powershell -ExecutionPolicy Bypass -File tools/Test-App.ps1  # real window; exit the app first
```

### Releasing

Update `Version` in `KeyboardLight.App.csproj`, then push a tag such as `v1.2.0`. GitHub Actions tests the code, builds
the zip and publishes the release.

## Credits

The keyboard protocol was worked out by the [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) and
[Lenovo Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit) projects.

This is an independent project, not affiliated with or endorsed by Lenovo.

## License

[MIT](LICENSE)
