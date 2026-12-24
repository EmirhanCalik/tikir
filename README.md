# Tıkır

[![CI](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml/badge.svg)](https://github.com/EmirhanCalik/tikir/actions/workflows/ci.yml)

A small, open source auto clicker and key repeater for Windows. Pick a trigger, pick the key to press, set the speed. Or mark places on the screen and let it press each one in turn.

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
- **Points on the screen:** press `Ctrl + F8`, click where the macro should press, and give every point its own key, count and wait.
- **Saved macros:** keep up to 50, each with its own name, keys, speed, mode, limit and points. Switch between them from the list at the top.
- **Emergency off:** `Ctrl + F9` in any window stops the macro at once and keeps the trigger off until you turn it on again.
- **0.1 to 500 presses per second**, with a counter and an optional limit.
- Optional start and stop sounds, and a pin that keeps the window on top.
- English and Turkish, dark and light theme. The first run follows Windows.
- One small exe. No installer, no admin rights, no network access.

## Use

1. Download `Tikir.exe` from [Releases](https://github.com/EmirhanCalik/tikir/releases/latest) and run it. Windows 10 (1903 or later) and 11 already have everything it needs.
2. Click a keycap and press the key you want. After 5 seconds without a press, the old key stays.
3. Set the speed and the mode, then use the trigger in any window.

### Points on the screen

<img src="docs/points-en.png" width="720" alt="The point editor over a program: three numbered points joined by a line, and the settings of point 3">

1. Press `Ctrl + F8` in any window, or choose **At points** in Tıkır. The screen goes dark and the editor opens on top, on all monitors.
2. Click an empty spot to add a point. Drag it to move it, or use the arrow keys for single pixels (10 with Shift). Delete removes it.
3. Set what to press there, how many times, and how long to wait after each press.
4. Press `Ctrl + F8` again, Esc or **Done**. The trigger now runs the points in order and starts over after the last one.

The macro moves your mouse pointer to each point. Points are fixed places on the screen: if the window behind them moves, move the points too. *Stop after* counts the presses of all points together.

Tıkır pauses while its own window is the target, so it cannot click its own buttons.

### Saved macros

The box at the top shows the macro in use. Click it to pick another one, or to add, duplicate, rename or delete one.

There is no save button: every change goes straight into the macro in use. Only that macro listens to its trigger, so several macros can share the same key. Picking another macro stops the running one.

`Ctrl + F7` switches to the next macro in any window. Tıkır can play a sound for it if you turn sounds on with the speaker button.

### Emergency off

Press `Ctrl + F9` in any window, or **Emergency off** in Tıkır. The running macro stops, the point editor closes, and no trigger works any more, whichever macro you pick. The shortcut only turns off, so pressing it twice is safe. To go on, click **Turn macros on** in Tıkır. Macros are also on again the next time you start Tıkır.

If another program already uses one of these shortcuts, Tıkır does not show it. The buttons still work.

### Good to know

- **SmartScreen warning:** the exe is not code signed, so Windows may show "Windows protected your PC". Check the file first (see below), then choose *More info*, *Run anyway*.
- **Antivirus:** auto clickers watch and send input, and some antivirus programs flag that behaviour. If yours does, you can read the code and build the exe yourself.
- **Programs running as administrator** ignore input from normal programs. Run Tıkır as administrator for those.
- **Games:** many online games forbid macros and may ban you for them. Tıkır does not hide from anti-cheat systems.
- **Exclusive full screen games** can hide the point editor. Switch the game to borderless or windowed mode.
- The target program decides how many presses it handles. A game that reads input 60 times per second will not register 500.

### Check your download

Releases are built by GitHub Actions from the tagged source. With the [GitHub CLI](https://cli.github.com):

```
gh attestation verify Tikir.exe --repo EmirhanCalik/tikir
```

`SHA256SUMS.txt` in each release holds the checksum.

## Privacy

To notice the trigger in other windows, Tıkır uses a Windows input hook. It compares each event with your trigger and drops it: nothing is stored or sent. With a mouse trigger the keyboard is only hooked while you assign a key, and the other way round. The code is in [`InputHook.cs`](src/Tikir/Native/InputHook.cs). `Ctrl + F7`, `Ctrl + F8` and `Ctrl + F9` are normal Windows hotkeys and need no hook. Settings are in `%AppData%\Tikir\settings.json`.

## Build

Needs Windows and the .NET SDK 9.

```
dotnet build Tikir.sln -c Release
dotnet test Tikir.sln -c Release
```

The exe is written to `src/Tikir/bin/Release/net48`. The desktop tests open windows and send real F22 to F24 key presses. Two tests take over the mouse or the keyboard and only run with `CI=true`. Leave them all out with `--filter "Category!=Desktop"`.

C#, WPF, .NET Framework 4.8. `Core` holds the logic and has no Windows calls, `Native` holds hooks, input and timing.

## License

[MIT](LICENSE)
