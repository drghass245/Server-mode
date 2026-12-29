# Server Mode

Keeps a Windows laptop awake with the lid closed and the screen locked, so VMs and services on it stay reachable.
Turn it off and your power settings go back to what they were.

One exe, no installer, no admin rights, no network. Windows 10 22H2 or 11, x64.

## Use
1. Download the zip from **Releases** and unzip it into its own folder, for example `%LOCALAPPDATA%\Programs\ServerMode`.
   Don't run it from Downloads: a DLL dropped next to the exe could get loaded.
2. Run `ServerMode.exe` and flip the switch. The tray icon turns green.
3. You can close the window, it stays in the tray. **Ctrl+Alt+Shift+S** opens it again.

The exe is not signed, so SmartScreen may warn: More info > Run anyway.

## What it changes
While on, for the active power plan when plugged in:

- closing the lid: do nothing
- sleep and hibernate: never
- Wi-Fi power saving: off

Without the charger it pauses and the laptop can sleep. If you want it to keep going, turn on **Work on battery**. The
icon turns red, and it stops by itself at 15%. The laptop gets warm like this, so don't put it in a bag.

## Notes
- Turn it off before you delete the exe, otherwise the settings stay changed.
- If you cancel a Windows shutdown, start Server Mode again.
- Use it from one Windows account at a time.
- Some laptops sleep with the lid closed no matter what. Leave the lid slightly open or plug in a monitor.
- Problem? Settings and activity > **Copy details** makes a report you can paste into an issue.

Command line: `--on`, `--off`, `--toggle`, `--show`, `--background`.
Data is in `%LOCALAPPDATA%\Server Mode`.

## Build
.NET SDK 10, on Windows or Linux:

```
dotnet build ServerMode.sln -c Release
```

The exe ends up in `src/ServerMode/bin/Release/net48`.

## License
GPL 3.0, see `LICENSE`.
