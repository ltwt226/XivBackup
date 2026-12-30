# XivBackup Restore Guide

## 1. Restore FFXIV Game Settings & Plugin Configs (JustBackup)
If this archive includes a file under `justbackup/`, extract it first (usually with 7-Zip) and follow the official JustBackup guide:
https://github.com/NightmareXIV/JustBackup/blob/master/README.md#restoring-a-backup

- **Game config:** copy the backed-up game config folder contents into `Documents\My Games\FINAL FANTASY XIV - A Realm Reborn` and overwrite.
- **Plugin configs:** clear or back up `%appdata%\XIVLauncher\pluginConfigs`, then copy the backed-up `plugins` folder contents into `%appdata%\XIVLauncher\pluginConfigs`.

## 2. Restore Dalamud Config
1. Close FFXIV and XIVLauncher completely.
2. Copy `dalamud/dalamudConfig.json` into `%appdata%\XIVLauncher\dalamudConfig.json` and overwrite.

## 3. Restore Penumbra State
1. Close FFXIV and XIVLauncher completely.
2. Copy `penumbra/Penumbra.json` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra.json`.
3. Copy `penumbra/Penumbra/` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra/`.

## 4. Re-download Mods (if rebuilding from scratch)
Open `manifest/mods.md` (or `manifest/mods.json`) to see each mod's real name, author, version, source link, and Penumbra collection/priority state.

**Important:** Penumbra links saved priorities and selected options to each mod's **exact folder name** in `C:\FFXIV Mods`. Restore or rename re-downloaded mod folders to match the `Exact Folder` column in `manifest/mods.md`.

## 5. Verify a backup
Every new XivBackup archive includes `manifest/checksums.json`, which lists the length and SHA-256 of every other file in the ZIP (it does not list itself). Use the **Verify** action in XivBackup's **Recent backups** view to re-check the archive after copying, syncing or moving it, or compare each file against the manifest manually. Older backups without a manifest can be checked with the legacy ZIP CRC check, which is weaker than SHA-256 verification.