# XivBackup

XivBackup is a Windows desktop app for backing up your **FINAL FANTASY XIV** mod inventory, Penumbra state, Dalamud settings and latest JustBackup archive. It creates a verified ZIP without copying the mod files themselves, with optional password encryption, a self-contained HTML mod manifest, and built-in compare and restore.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## Get started

### Install XivBackup

1. Open the [Releases page](https://github.com/ltwt226/XivBackup/releases). Expand **Assets** on the latest release and download `XivBackup-Setup-win-x64.exe`.
2. Double-click the downloaded setup file and follow the installer. It installs for your Windows account without requiring administrator access. You can choose a desktop shortcut during setup.
3. Open **XivBackup** from the Start menu, or launch it on the final setup screen.
4. Follow the steps under **Create a backup**.

The installer targets 64-bit Windows and includes the .NET runtime. You do not need to install .NET or build the app yourself.

To remove the app, use **Settings → Apps → Installed apps**. Your settings, logs and backups are kept.

### Create a backup

1. Review the folders in **Backup locations**. Use **Browse** to change any that do not match your setup.
2. Choose what to include in **Backup contents**, then click **Create Backup**.
3. When the run finishes, click **Open Output** to find the ZIP, or open **Recent backups**, select the new backup and choose **View manifest** to read `manifest/mods.html` in your browser. Use **Open Log** for details or warnings.

### Update XivBackup

Versions with the update checker look for a newer GitHub release when the app opens. You can also select **Check updates** at any time. An internet connection is needed for the check.

1. When the update notice appears, finish any running backup.
2. Select **Download and install** and confirm the download. You can cancel while it downloads.
3. Confirm the installer launch. XivBackup closes, and you can finish setup and reopen the app.

If the release has no Windows installer, **View release** opens its page. For older versions without the checker, or to update manually, download and run the newer setup file from the [Releases page](https://github.com/ltwt226/XivBackup/releases). Installing from a portable copy leaves its settings in their current folder.

### Other ways to run XivBackup

If you already have a portable `XivBackup.exe`

1. Install the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already installed. Choose the **x64** version for the published x64 app.
2. Put `XivBackup.exe` in a folder where you can write files, then double-click it.
3. Follow the steps under **Create a backup**.

For source builds and instructions on producing the installer, see the [development guide](docs/development.md).

## Using the app

- **Mods folder** points to your Penumbra mod folder. **XIVLauncher folder** contains your launcher and plugin settings.
- **JustBackup folder** is where the app looks for the newest `.zip` or `.7z`. Use **Archive override (once)** to choose a different archive. Clear the field to resume automatic discovery.
- **Output folder** is where the finished ZIP is saved. The default is the `out` folder in the app's data directory.
- **Orphaned entries** adds uninstalled mods still referenced by Penumbra to the manifest. It is off by default.
- **Encrypt backup** optionally protects a backup with a password entered for that run. The password is never saved; the backup uses AES-256-GCM with PBKDF2-HMAC-SHA256. Keep the password safe: it cannot be recovered.
- The theme button switches between dark and light mode and remembers your choice. Its tooltip shows the mode it will switch to. Until you choose one, XivBackup follows the Windows app theme on each launch.
- **View** changes the whole app zoom (80%, 90%, 100%, 125% or 150%; default 100%). The button shows the current zoom, and the choice is saved immediately.
- The activity log starts collapsed. It opens when a backup starts; use **Show**/**Hide** in its header, and **Open Log** to open the saved log file.
- Switch the lower panel to **Recent backups** to see existing `FFXIV-Backup-*.zip` files in the output folder. Select one to **Verify**, **Open report**, **View manifest**, **Decrypt** (encrypted backups), **Reveal** or **Delete**; set **Keep last** backups (0 keeps all) to remove older backups after a successful run or with **Clean up now**. **View manifest** extracts the selected backup's `manifest/mods.html` to a temporary `.html` file and opens it in your default browser; backups without a mod manifest show a clear message. Encrypted rows show `Encrypted` and ask for the password before verifying, opening the report, viewing the manifest or saving a decrypted copy.
- **Compare / Restore** chooses any backup ZIP and compares it with the current mod folders, collection settings and metadata. Encrypted backups ask for the password. **Restore** writes the backup's Penumbra and Dalamud files over the launcher configuration after confirming, with FFXIV/XIVLauncher closed and a safety snapshot saved under the data folder's `snapshots` folder; failures and cancellation roll back changed files. It keeps current files that are not in the backup and does not restore mod folders or JustBackup archives.

The ZIP includes `RESTORE.md` with restore instructions, `manifest/backup-report.txt` with the run summary and `manifest/checksums.json` with the length and SHA-256 of every other file. When the mod manifest is included, it also contains `manifest/mods.md`, `manifest/mods.json` and a responsive, self-contained `manifest/mods.html` with light and dark styles, print-friendly layout, search, a Warnings only filter and clickable website links. Encrypted backups wrap the same inner ZIP in an authenticated encrypted payload while keeping `RESTORE.md` readable; use **Decrypt** to save a verified unencrypted copy for restoring, or compare/restore directly with the password. **Verify** re-checks a backup later; older backups without checksums can still use a legacy ZIP CRC check. A warning means the backup was created with something to review. A failed or canceled run leaves no partial ZIP.

See the [user guide](docs/user-guide.md) for what each option saves, how to restore a backup and how to interpret warnings.

## Settings location

The installed app stores settings, logs and default backup output under `%LOCALAPPDATA%\XivBackup`. Uninstalling the app leaves these files in place. The portable app stores them beside the executable by default. To use another writable folder, open Command Prompt in the folder containing `XivBackup.exe` and run

```text
XivBackup.exe --data-dir "%USERPROFILE%\Documents\XivBackup"
```

The app keeps explicit paths in an existing `config.json`. The one-time archive override is never saved.
