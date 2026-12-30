# XivBackup user guide

## What goes into a backup

Select the components you want under **Backup contents**. XivBackup writes a ZIP in the chosen output folder.

| Option | Contents |
| --- | --- |
| Mod manifest | `manifest/mods.md` and `manifest/mods.json` describe the mod folders and their metadata. Mod files themselves are not copied. |
| Orphaned entries | Adds folder names referenced by Penumbra collections that are missing from the mods folder to the manifest. This option is available when Mod manifest is selected. |
| Penumbra state | Copies `pluginConfigs/Penumbra.json` and files under `pluginConfigs/Penumbra` from the XIVLauncher folder when present. |
| JustBackup archive | Copies the newest `.zip` or `.7z` found in the configured backup folder or a folder listed in `JustBackup.json`. |
| Dalamud settings | Copies `dalamudConfig.json` from the XIVLauncher folder when present. |

**Archive override (once)** selects a specific JustBackup file for the current session. Clear the field to use automatic discovery again. The override is not saved with the other settings and is empty on the next launch.

## Reading the result

Every completed ZIP includes `RESTORE.md` and `manifest/backup-report.txt`. The report lists the included components, warnings and the JustBackup file hash when available. The activity log starts collapsed, opens when a backup starts, and can be toggled with **Show**/**Hide** in its header. **Open Log** opens the saved log file for details about the run.

XivBackup verifies the ZIP entries against their written lengths and SHA-256 hashes before saving the final archive. This verifies the copied bytes. It does not check the contents of an embedded JustBackup archive.

A warning can indicate a missing optional file, unreadable mod metadata, a JustBackup archive older than 14 days or a running game or launcher whose files may be changing. Review the report and log before relying on the backup. If the run fails or is canceled, no partial ZIP is left as the final backup.

## Restore a backup

1. Extract the ZIP and open its `RESTORE.md` for the component-specific instructions.
2. Close FFXIV and XIVLauncher before replacing their configuration files. Keep a copy of existing settings if you may need them later.
3. For a JustBackup archive, follow the linked JustBackup restore instructions. Restore Penumbra and Dalamud files to the locations described in `RESTORE.md`.
4. If rebuilding the mod folder, use `manifest/mods.md` or `manifest/mods.json` to find the mods and their exact folder names. Penumbra collection settings refer to those names.

## Common questions

### Why is a component missing?

Check that its option was selected and that its source folder exists. For JustBackup, check the selected folder and any override. Automatic discovery looks at files directly inside the candidate folders and chooses the most recently modified archive.

### Why did the backup fail?

Read the status and log. Check that the output folder is writable and has enough free space. Select at least one component and ensure its source data is available. If live files are changing, close the game and launcher and try again.

### How are settings and themes saved?

The installed app uses `%LOCALAPPDATA%\XivBackup`. Portable copies use the executable folder unless launched with `--data-dir`. With no saved preference, XivBackup follows the Windows app theme on each launch and falls back to light mode if Windows' setting cannot be read. The icon-only theme button's tooltip shows which mode it will switch to; it saves an explicit light or dark choice for the next launch.

Use the **View** menu to change the zoom of the whole app live: 80%, 90%, 100% (default), 125% or 150%. The button shows the current zoom, and selecting a value saves only the zoom preference immediately without saving unsaved path or option edits. The choice is stored as `ZoomPercent` in `config.json`.

Other path and content selections are saved when you start a backup.
