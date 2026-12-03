# RogueLauncher

RogueLauncher listens for `Rogue Squadron.EXE`. When detected, it displays the in-game timer in a selectable screen corner and provides a level-reset button that restores lives to three.

Use the two selectors to choose the IGT corner and background color. Preferences are saved in `display.ini` beside `RogueLauncher.exe`.

## Build

On Windows, run `.\build.ps1`. It creates `RogueLauncher.exe` with the .NET Framework C# compiler. The .NET Framework 4 runtime is required to run it. The game itself is not included.

## Process access

The listener looks for the standard `Rogue Squadron.EXE` process and retries every half second. It identifies the process by its Windows process name, without requiring a module query, then opens it for the memory access needed by IGT and level reset. If Windows denies memory access, the status line reports that separately.

The timer reads the game's float at `0x00704CDC`. Level reset is supported for the 32-bit 1.01.00 executable layout and writes mission-state and life-count data only. It does not inject a DLL or patch executable instructions.

