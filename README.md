# XivBackup

XivBackup is a Windows desktop app for backing up your **FINAL FANTASY XIV** mod inventory, Penumbra state, Dalamud settings and latest JustBackup archive. It creates a verified ZIP without copying the mod files themselves.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## Get started

### Install XivBackup

1. Open the [Releases page](https://github.com/ltwt226/XivBackup/releases). Expand **Assets** on the latest release and download `XivBackup-Setup-win-x64.exe`.
2. Double-click the downloaded setup file and follow the installer. It installs for your Windows account without requiring administrator access. You can choose a desktop shortcut during setup.
3. Open **XivBackup** from the Start menu, or launch it on the final setup screen.
4. Follow the steps under **Create a backup**.

The installer targets 64-bit Windows and includes the .NET runtime. You do not need to install .NET or build the app yourself. If no installer is listed yet, a release with the setup file has not been published.

XivBackup checks for newer releases when it opens. Select **Check updates** to check again. When an update is available, choose **Download and install**, then confirm when prompted. XivBackup closes after launching setup. Finish the installer and reopen the app.

Updates wait until any backup is finished. If a release has no Windows installer, **View release** opens its page. You can also update manually by running a newer setup file. Portable settings stay in their current folder when setup installs the per-user app.

To remove the app, use **Settings → Apps → Installed apps**. Your settings, logs and backups are kept.

### Create a backup

1. Review the folders in **Backup locations**. Use **Browse** to change any that do not match your setup.
2. Choose what to include in **Backup contents**, then click **Create Backup**.
3. When the run finishes, click **Open Output** to find the ZIP. Use **Open Log** for details or warnings.

### Other ways to run XivBackup

If you already have a portable `XivBackup.exe`

1. Install the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already installed. Choose the **x64** version for the published x64 app.
2. Put `XivBackup.exe` in a folder where you can write files, then double-click it.
3. Follow the steps under **Create a backup**.

For source builds and instructions on producing the installer, see the [development guide](docs/development.md).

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
