# RogueLauncher

RogueLauncher is a portable Windows companion for Star Wars: Rogue Squadron. This repository documents and builds the current RogueLauncher application.

## What it does

- Detects a running `Rogue Squadron.EXE` process and attaches automatically.
- Displays the game's in-level timer as `IGT: MM:SS.fff` in a click-through overlay while the game is foregrounded.
- Lets you choose the IGT overlay corner and background color in the launcher.
- Restarts the current level with a configurable hotkey. The default is §; on many German keyboard layouts this is Shift+3. During the restart, the companion restores the life count to three.

The IGT corner, color, and restart key are saved beside `RogueLauncher.exe` in `display.ini` and `hotkeys.ini`. Keep the application folder writable to retain preference changes.

## Run and build

Start `RogueLauncher.exe` before or after the game. It scans for the game every 500 ms and reports when it attaches. The overlay hides when the game is minimized or another app has focus.

To build from source on Windows, run `.\build.ps1` in this folder. The output is `RogueLauncher.exe`. The build uses the Windows .NET Framework C# compiler and embeds the application manifest and 48×48 navy-and-gold icon. No additional libraries or sidecar DLLs are required. The Windows .NET Framework 4 runtime must be available to run the application.

## Supported game and process access

Restart support is limited to the supported 32-bit Rogue Squadron 1.01.00 executable layout. The timer reads the game's float value at `0x00704CDC`. Restart writes only the mission-state and life-count data values in the running process; it does not write executable instructions, alter the game executable, inject a DLL, or change memory-page protections.

The game executable, game assets, and save data are not included. Rogue Squadron must be installed and running separately. Rogue Squadron and its content remain the property of their respective rights holders. RogueLauncher source is MIT licensed; see [LICENSE](LICENSE).
