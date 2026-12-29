# XivBackup

XivBackup is a Windows desktop app for backing up your **FINAL FANTASY XIV** mod inventory, Penumbra state, Dalamud settings and latest JustBackup archive. It creates a verified ZIP without copying the mod files themselves.

## Get started

### Install XivBackup

1. Open the [Releases page](https://github.com/ltwt226/XivBackup/releases) and download `XivBackup-Setup-win-x64.exe` from the latest release.
2. Run the setup file. It installs for your Windows account and adds a Start menu shortcut. You can also choose a desktop shortcut.
3. Open **XivBackup** from the Start menu and follow the steps below.

The installer includes the .NET runtime. No separate .NET installation is needed. It targets 64-bit Windows.

### Create a backup

1. Review the folders in **Backup locations**. Use **Browse** to change any that do not match your setup.
2. Choose what to include in **Backup contents**, then click **Create Backup**.
3. When the run finishes, click **Open Output** to find the ZIP. Use **Open Log** for details or warnings.

### If you already have a portable XivBackup.exe

1. Install the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already installed. Choose the **x64** version for the published x64 app.
2. Put `XivBackup.exe` in a folder where you can write files, then double-click it.
3. Follow the steps under **Create a backup**.

### If you downloaded the source code

Building from source is optional. See the [development guide](docs/development.md) for build and installer instructions.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## Using the app

- **Mods folder** points to your Penumbra mod folder. **XIVLauncher folder** contains your launcher and plugin settings.
- **JustBackup folder** is where the app looks for the newest `.zip` or `.7z`. Use **Archive override (once)** to choose a different archive for one run.
- **Output folder** is where the finished ZIP is saved. The default is the `out` folder in the app's data directory.
- **Orphaned entries** adds uninstalled mods still referenced by Penumbra to the manifest. It is off by default.
- **Dark mode** and **Light mode** switch the theme and remember your choice.

The ZIP includes `RESTORE.md` with restore instructions and `manifest/backup-report.txt` with the run summary. A warning means the backup was created with something to review. A failed or canceled run leaves no partial ZIP.

## Settings location

The installed app stores settings, logs and default backup output under `%LOCALAPPDATA%\XivBackup`. Uninstalling the app leaves these files in place. The portable app stores them beside the executable by default. To use another writable folder, open Command Prompt in the folder containing `XivBackup.exe` and run

```text
XivBackup.exe --data-dir "%USERPROFILE%\Documents\XivBackup"
```

The app keeps explicit paths in an existing `config.json`. The one-time archive override is never saved.
