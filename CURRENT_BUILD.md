# RogueLauncher

This is the sole documented RogueLauncher build. It is an auto-attaching Windows companion with the IGT overlay and configurable level restart.

- Auto-detects `Rogue Squadron.EXE`.
- Shows IGT in a selectable corner with a selectable background color.
- Allows a configurable level restart hotkey; default §.
- Restores lives during the level reload.
- Saves display and hotkey preferences beside `RogueLauncher.exe`.
- Builds as one executable with embedded icon and manifest; no installer or sidecar DLLs are needed.

Run `RogueLauncher.exe`. To compile it on Windows, run `.\build.ps1`. See [README.md](README.md) for requirements, supported game version, and process-access details.
