# Tıkır

[![CI](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml/badge.svg)](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml)

A small, open source auto clicker and key repeater for Windows. Pick a trigger, pick the key to press, set the speed.

[Türkçe](README.tr.md) · [Download](https://github.com/EmirhanCalik/tikir/releases/latest)

<p>
  <img src="docs/en-dark.png" width="300" alt="Tıkır in the dark theme: trigger F6, key to press Left click, 10 presses per second">
  <img src="docs/en-light.png" width="300" alt="The same window in the light theme">
</p>

*Tıkır* is the Turkish word for a steady ticking sound.

## Features

- **Any trigger:** click the left keycap, then press a keyboard key or a mouse button (left, right, middle or side).
- **Any output:** the same goes for the key to press. It can click the mouse, or press Esc, Space, E and so on. Trigger and output can even be the same key.
- **Hold or toggle:** run while the trigger is down, or start and stop with one press each.
- **0.1 to 500 presses per second**, with a counter and an optional limit.
- English and Turkish, dark and light theme. The first run follows Windows.
- One small exe. No installer, no admin rights, no network access.

## Use

1. Download `Tikir.exe` from [Releases](https://github.com/EmirhanCalik/tikir/releases/latest) and run it. Windows 10 (1903 or later) and 11 already have everything it needs.
2. Click a keycap and press the key you want. After 5 seconds without a press, the old key stays.
3. Set the speed and the mode, then use the trigger in any window.

Tıkır pauses while its own window is the target, so it cannot click its own buttons.

### Good to know

- **SmartScreen warning:** the exe is not code signed, so Windows may show "Windows protected your PC". Check the file first (see below), then choose *More info*, *Run anyway*.
- **Antivirus:** auto clickers watch and send input, and some antivirus programs flag that behaviour. If yours does, you can read the code and build the exe yourself.
- **Programs running as administrator** ignore input from normal programs. Run Tıkır as administrator for those.
- **Games:** many online games forbid macros and may ban you for them. Tıkır does not hide from anti-cheat systems.
- The target program decides how many presses it handles. A game that reads input 60 times per second will not register 500.

### Check your download

Releases are built by GitHub Actions from the tagged source. With the [GitHub CLI](https://cli.github.com):

```
gh attestation verify Tikir.exe --repo EmirhanCalik/tikir
```

`SHA256SUMS.txt` in each release holds the checksum.

## Privacy

To notice the trigger in other windows, Tıkır uses a Windows input hook. It compares each event with your trigger and drops it: nothing is stored or sent. With a mouse trigger the keyboard is only hooked while you assign a key, and the other way round. The code is in [`InputHook.cs`](src/Tikir/Native/InputHook.cs). Settings are in `%AppData%\Tikir\settings.json`.

## Build

Needs Windows and the .NET SDK 9.

```
dotnet build Tikir.sln -c Release
dotnet test Tikir.sln -c Release
```

The exe is written to `src/Tikir/bin/Release/net48`. The desktop tests open windows and send real F22 to F24 key presses. Leave them out with `--filter "Category!=Desktop"`.

C#, WPF, .NET Framework 4.8. `Core` holds the logic and has no Windows calls, `Native` holds hooks, input and timing.

## License

[MIT](LICENSE)
