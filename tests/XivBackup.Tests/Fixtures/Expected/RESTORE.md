# XivBackup Restore Guide

## 1. Guided restore (Penumbra and Dalamud)
Use XivBackup's **Compare / Restore** button in the main action row to compare this backup with your current state and restore Penumbra and Dalamud configuration safely:

1. Close FINAL FANTASY XIV and XIVLauncher completely. Restore is blocked while either is running.
2. Select **Compare / Restore**, choose this backup ZIP (enter its path or use **Browse**), and select **Compare**. If the backup is encrypted, enter its password when prompted; XivBackup does not save or recover passwords.
3. Review the comparison: mod folders added, removed or renamed (possible renames are based on matching metadata and are not certain), metadata changes, Penumbra collection enabled/priority changes, warnings, and the Penumbra/Dalamud files this backup can restore. A backup without `manifest/mods.json` can still restore its Penumbra and Dalamud files.
4. Select **Restore** and confirm. XivBackup overwrites matching files and adds missing ones at `%appdata%\XIVLauncher\pluginConfigs\Penumbra.json`, `%appdata%\XIVLauncher\pluginConfigs\Penumbra\`, and `%appdata%\XIVLauncher\dalamudConfig.json`. It does not delete other current files and does not restore mod folders or JustBackup archives.
5. Before changing any file, XivBackup verifies this backup ZIP and saves a safety snapshot of the current affected files under the XivBackup data folder's `snapshots\restore-<timestamp>` folder, with a `snapshot.json` manifest. If a write fails or is canceled, XivBackup rolls back changed files. If rollback is incomplete, the dialog shows the snapshot path so you can copy the files back manually. The manual instructions below remain available.

## 2. Restore FFXIV Game Settings & Plugin Configs (JustBackup)
If this archive includes a file under `justbackup/`, extract it first (usually with 7-Zip) and follow the official JustBackup guide:
https://github.com/NightmareXIV/JustBackup/blob/master/README.md#restoring-a-backup

- **Game config:** copy the backed-up game config folder contents into `Documents\My Games\FINAL FANTASY XIV - A Realm Reborn` and overwrite.
- **Plugin configs:** clear or back up `%appdata%\XIVLauncher\pluginConfigs`, then copy the backed-up `plugins` folder contents into `%appdata%\XIVLauncher\pluginConfigs`.

## 3. Restore Dalamud Config
1. Close FFXIV and XIVLauncher completely.
2. Copy `dalamud/dalamudConfig.json` into `%appdata%\XIVLauncher\dalamudConfig.json` and overwrite.

## 4. Restore Penumbra State
1. Close FFXIV and XIVLauncher completely.
2. Copy `penumbra/Penumbra.json` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra.json`.
3. Copy `penumbra/Penumbra/` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra/`.

## 5. Re-download Mods (if rebuilding from scratch)
Open `manifest/mods.html` in a browser (self-contained, with clickable website links), or use `manifest/mods.md` or `manifest/mods.json`, to see each mod's real name, author, version, description, source link, and Penumbra collection/priority state.

**Important:** Penumbra links saved priorities and selected options to each mod's **exact folder name** in `C:\FFXIV Mods`. Restore or rename re-downloaded mod folders to match the `Exact Folder` column in `manifest/mods.md` or the `Exact Folder` field in `manifest/mods.html`.

## 6. Verify a backup
Every new XivBackup archive includes `manifest/checksums.json`, which lists the length and SHA-256 of every other file in the ZIP (it does not list itself). Use the **Verify** action in XivBackup's **Recent backups** view to re-check the archive after copying, syncing or moving it, or compare each file against the manifest manually. Older backups without a manifest can be checked with the legacy ZIP CRC check, which is weaker than SHA-256 verification.
