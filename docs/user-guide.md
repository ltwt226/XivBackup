# XivBackup user guide

## What goes into a backup

Select the components you want under **Backup contents**. XivBackup writes a ZIP in the chosen output folder.

| Option | Contents |
| --- | --- |
| Mod manifest | `manifest/mods.md`, `manifest/mods.json` and self-contained `manifest/mods.html` (with search, a Warnings only filter and clickable website links) describe the mod folders and their metadata. Mod files themselves are not copied. |
| Orphaned entries | Adds folder names referenced by Penumbra collections that are missing from the mods folder to the manifest. This option is available when Mod manifest is selected. |
| Penumbra state | Copies `pluginConfigs/Penumbra.json` and files under `pluginConfigs/Penumbra` from the XIVLauncher folder when present. |
| JustBackup archive | Copies the newest `.zip` or `.7z` found in the configured backup folder or a folder listed in `JustBackup.json`. |
| Dalamud settings | Copies `dalamudConfig.json` from the XIVLauncher folder when present. |

**Archive override (once)** selects a specific JustBackup file for the current session. Clear the field to use automatic discovery again. The override is not saved with the other settings and is empty on the next launch.

## Reading the result

Every completed ZIP includes `RESTORE.md`, `manifest/backup-report.txt` and `manifest/checksums.json`. The report lists the included components, warnings, whether the archive is encrypted and the JustBackup file hash when available. The checksum manifest records the length and SHA-256 of every other file in the ZIP (it does not list itself). The activity log starts collapsed, opens when a backup starts, and can be toggled with **Show**/**Hide** in its header. **Open Log** opens the saved log file for details about the run.

To read a backup's mod inventory without extracting the ZIP, switch to **Recent backups**, select the backup and choose **View manifest**. XivBackup extracts `manifest/mods.html` to a temporary `.html` file under `%TEMP%\XivBackup\manifests\` and opens it in your default browser. A backup created without **Mod manifest** (or an older backup without `manifest/mods.html`) shows a clear message instead. Encrypted backups prompt for the password each time; a wrong password shows `Incorrect password, or the encrypted header is damaged.` and lets you try again, while Cancel leaves no temporary file behind. The password is not saved or logged.

XivBackup verifies the ZIP entries against their written lengths and SHA-256 hashes before saving the final archive. This verifies the copied bytes. It does not check the contents of an embedded JustBackup archive.

A warning can indicate a missing optional file, unreadable mod metadata, a JustBackup archive older than 14 days or a running game or launcher whose files may be changing. Review the report and log before relying on the backup. If the run fails or is canceled, no partial ZIP is left as the final backup.

## Encrypted backups

Select **Encrypt backup** under **Backup contents** to protect the backup data with a password. When you click **Create Backup**, XivBackup asks for the password twice and confirms it before starting. The password is used only for that run: it is not saved in `config.json`, the log, the report or anywhere else. Only the **Encrypt backup** checkbox preference is saved with your other settings.

- Encryption uses AES-256-GCM with a key derived from your password using PBKDF2-HMAC-SHA256 (600,000 iterations and a fresh random salt for each archive).
- The password must be 8–1024 characters, is case-sensitive and is not trimmed. Use a password you can remember: there is no password recovery, and a lost password makes the encrypted data unrecoverable.
- An encrypted backup is still a ZIP in the output folder. Its encrypted payload is stored in `payload.enc`; `RESTORE.md` and a small `manifest/encryption.json` header remain readable before decryption. The backup report, checksum manifest, mod manifests, Penumbra/Dalamud files and JustBackup archive are inside the encrypted payload. The outer wrapper reveals the encryption parameters (including salt and iteration count) and the approximate payload size.
- The report inside the archive states `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)` and the run log states that encryption was enabled and the encrypted backup was verified. Unencrypted backups state `Encryption: None`.
- The outer `RESTORE.md` contains the decryption steps and the normal restore guide. To decrypt an encrypted backup, in **Recent backups** select it and choose **Decrypt**. XivBackup verifies the decrypted copy before saving it as a normal unencrypted ZIP (`<original name>-decrypted.zip` by default). Extract that decrypted ZIP and follow its `RESTORE.md`.
- **Verify** and **Open report** on an encrypted backup ask for the password first. A wrong password shows `Incorrect password, or the encrypted header is damaged.` and lets you try again. If the password is correct but the encrypted payload has been damaged or altered, XivBackup reports that the encrypted backup payload is corrupted or tampered with. Corrupt or unsupported encrypted wrappers are reported as invalid and are not verified as legacy archives.
- A decrypted copy is plaintext. Keep it private, and delete it if you do not need it after restoring.

## Recent backups

Switch the lower panel from **Activity log** to **Recent backups** to list `FFXIV-Backup-*.zip` files in the output folder. Each row shows the backup date, size, report status (`OK`, `Warnings (N)`, `Failed`, `Encrypted` or `Unknown`), checksum type (`SHA-256`, `Legacy` or `Encrypted`) and any verification result from this session. Other files in the folder are not listed or touched.

- **Verify** re-checks the selected archive. New backups are compared against `manifest/checksums.json` for missing or extra entries and for length and SHA-256 matches. Older backups without a manifest still get a full-read ZIP CRC check and are labelled **Legacy OK**, which is weaker than SHA-256 verification. Encrypted backups ask for the password and verify the decrypted inner archive plus the encryption authentication; a wrong password can be retried, and corruption is reported as a failure. Failures list each problem.
- **Open report** extracts `manifest/backup-report.txt` to a temporary file and opens it, asking for the password on encrypted backups. **View manifest** extracts `manifest/mods.html` to a temporary `.html` file and opens it in the default browser; encrypted backups prompt for the password with retry on a wrong password, cancel leaves no temporary file, and a missing manifest or corrupt archive reports a clear error. **Decrypt** is available for encrypted backups: enter the password, choose where to save the verified unencrypted ZIP, and follow its `RESTORE.md`. Decrypted copies are plaintext and are not listed as backups or removed by retention. **Reveal** selects the ZIP in Explorer. **Delete** asks for confirmation before removing the ZIP. **Refresh** rescans the output folder; leaving the Output folder field in this view also refreshes.
- **Keep last** sets how many of the newest backups to keep. `0` (the default) keeps all backups. The value is saved immediately without saving other edited paths, and changing it does not change an automatic theme setting. When it is greater than zero, a successful backup removes older matching backups and logs each removal; failed or canceled backups never remove files, and the just-written backup is protected. **Clean up now** confirms and applies the same rule immediately. Only matching backup ZIPs directly inside the output folder are removed.

## Compare and restore a backup

Use **Compare / Restore** in the main action row to compare any backup ZIP with the current mod and Penumbra state. The button is available without opening **Recent backups**; if a backup is selected there, its path is prefilled in the dialog, otherwise use **Browse** or type a path (the file picker starts in the Output folder). Compare and restore use the path fields currently shown in the window and do not save unsaved settings.

- **Encrypted backups:** compare and restore prompt for the password each time. A wrong password shows `Incorrect password, or the encrypted header is damaged.` and lets you try again; canceling the prompt leaves everything unchanged. Invalid encrypted wrappers or corrupted payloads fail without retrying or writing.
- **Comparison:** reads `manifest/mods.json` from the backup and scans the current mods folder and Penumbra collections. It reports added, removed and renamed mod folders; metadata changes (Name, Author, Version, Description, Website); and Penumbra collection changes (collection added/removed, Enabled changed, Priority changed). A folder rename is shown as an exact rename when Name, Author, Version and Website match; if only Name, Author and Website match it is marked **possible rename** and any metadata/collection differences are listed. Renames are only paired when unambiguous and the mod metadata was readable; ambiguous, sparse or warned metadata stays as separate added/removed entries.
- **Warnings and partial backups:** a backup without `manifest/mods.json` still shows its Penumbra/Dalamud restore scope and warnings; it just cannot show a mod diff. Missing current mods or XIVLauncher folders produce warnings and are compared as empty. An archive with an unsafe, duplicate or unknown `penumbra/` entry still shows a readable mod diff when possible, but marks restore unavailable and disables **Restore**.
- **Restore scope:** restore only writes `penumbra/Penumbra.json` to `XIVLauncherDir\pluginConfigs\Penumbra.json`, `penumbra/Penumbra/...` to `XIVLauncherDir\pluginConfigs\Penumbra\...`, and `dalamud/dalamudConfig.json` to `XIVLauncherDir\dalamudConfig.json`. It overwrites matching files and adds missing ones, and leaves current files not present in the backup untouched. It never deletes or renames mod folders or restores `meta.json`; JustBackup archives are not restored and `.7z` files are not extracted here.
- **Safety before restore:** **Restore** first checks that the backup is still valid (SHA-256 checksums, or the legacy ZIP CRC check for older backups) and prompts for explicit confirmation naming the backup, target folder, components and snapshot location. Restore is blocked with a clear message while FFXIV or XIVLauncher is running. Existing symlinks or junctions below the XIVLauncher folder on a target path are rejected.
- **Snapshot and rollback:** before changing files, XivBackup copies the current affected Penumbra and Dalamud files to `<data folder>\snapshots\restore-<yyyy-MM-dd_HHmmss>` (with a `-1`, `-2`, ... suffix if needed). The snapshot mirrors `pluginConfigs/Penumbra.json`, `pluginConfigs/Penumbra/...` and `dalamudConfig.json`, plus `snapshot.json` listing each file's relative path, length and SHA-256. Files are staged as temporary files before being moved into place. If a write fails or is canceled, changed files are rolled back (overwritten files restored from the snapshot, newly added files removed) and temporary files are cleaned up. The snapshot folder is kept and its path shown whenever at least one target file changed; if rollback was incomplete, the dialog also lists the errors and the snapshot path so you can recover files manually. If all backup files already match the current files, restore reports nothing to do and creates no snapshot.

## Restore a backup manually

1. If you copied or moved the ZIP, check it first with **Verify** in **Recent backups**. For Penumbra and Dalamud, use **Compare / Restore** directly (encrypted backups can be restored with the password without decrypting a copy first). For manual restoration, extract the ZIP (or a decrypted copy) and open its `RESTORE.md` for the component-specific instructions.
2. Close FFXIV and XIVLauncher before replacing their configuration files. Keep a copy of existing settings if you may need them later; guided restore's snapshot under the data folder's `snapshots` folder is also available for manual recovery.
3. For a JustBackup archive, follow the linked JustBackup restore instructions. Restore Penumbra and Dalamud files to the locations described in `RESTORE.md`.
4. If rebuilding the mod folder, use **Recent backups → View manifest** or extract `manifest/mods.html`, then use `manifest/mods.md` or `manifest/mods.json` to find the mods and their exact folder names. `manifest/mods.html` opens offline in a browser with search, a Warnings only filter and safe clickable website links. Penumbra collection settings refer to those names.

## Common questions

### Why is a component missing?

Check that its option was selected and that its source folder exists. For JustBackup, check the selected folder and any override. Automatic discovery looks at files directly inside the candidate folders and chooses the most recently modified archive.

### Why did the backup fail?

Read the status and log. Check that the output folder is writable and has enough free space. Select at least one component and ensure its source data is available. If live files are changing, close the game and launcher and try again.

### I forgot my backup password

XivBackup does not save or recover backup passwords. Encrypted backups cannot be decrypted without the password you entered when creating them. Create a new backup if you still have access to the source files.

### How are settings and themes saved?

The installed app uses `%LOCALAPPDATA%\XivBackup`. Portable copies use the executable folder unless launched with `--data-dir`. With no saved preference, XivBackup follows the Windows app theme on each launch and falls back to light mode if Windows' setting cannot be read. The icon-only theme button's tooltip shows which mode it will switch to; it saves an explicit light or dark choice for the next launch.

Use the **View** menu to change the zoom of the whole app live: 80%, 90%, 100% (default), 125% or 150%. The button shows the current zoom, and selecting a value saves only the zoom preference immediately without saving unsaved path or option edits. The choice is stored as `ZoomPercent` in `config.json`.

Other path and content selections are saved when you start a backup.
