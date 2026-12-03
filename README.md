# RogueLauncher

RogueLauncher listens for the standard `Rogue Squadron.EXE` process. When it detects the game, it displays the in-game timer in a selectable corner and provides a level reset that restores lives to three.

## Use

- Start `RogueLauncher.exe` before or after the game. The process monitor reports when the game attaches.
- Click **RESET LEVEL** or press the displayed hotkey while Rogue Squadron is the foreground application. The default hotkey is § (Shift+3).
- Click the hotkey field to assign another key, optionally with Ctrl, Alt, or Shift. Press Escape to cancel. The selected key, IGT corner, and background color are saved in `display.ini` beside the launcher.
- Choose the IGT position and background color from the selectors.

## Build

On Windows, run `.\build.ps1`. It creates `RogueLauncher.exe` using the .NET Framework C# compiler. The .NET Framework 4 runtime is required to run it. The game itself is not included.

## Process access and game integrity

The timer reads the game's float at `0x00704CDC`. Level reset is supported for the 32-bit 1.01.00 executable layout and writes mission-state and life-count data in the running process. RogueLauncher does not modify the game executable, patch executable instructions, or inject a DLL.
