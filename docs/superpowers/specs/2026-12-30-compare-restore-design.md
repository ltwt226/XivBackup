# Compare backup to current state and guided restore design

## Intent

Let a user choose any existing XivBackup ZIP and compare it with the current mods and Penumbra state: mod folders added, removed or renamed, collection enabled/priority changes, and mod metadata changes. From the same dialog, let the user restore Penumbra state and Dalamud configuration from that backup, with an explicit confirmation, a running-game/launcher guard, a safety snapshot before any overwrite, clear error reporting, and rollback if a restore fails or is canceled.

The user chose:

- **Restore semantics:** overwrite/add only the files present in the backup and leave current files that are not in the backup untouched. No deletions, no mirroring of the backup.
- **Safety snapshot:** a timestamped folder under the data directory plus a small `snapshot.json` manifest, mirroring the current files before they are changed.
- **Rename detection:** pair removed and added folders only when the match is unambiguous; exact metadata matches are labelled as renames, looser Name/Author/Website matches as possible renames, and ambiguous or incomplete metadata is left as separate added/removed entries.
- **Entry point:** one secondary **Compare / Restore** button in the existing main action row, opening a themed modal dialog with a ZIP path field, **Browse**, **Compare**, diff output and **Restore**. The Recent backups toolbar is not changed.

Backlog item 3 (optional encryption) and item 1 (history/verification) are already implemented. Compare/restore uses the existing password-aware `BackupArchiveReader` and `BackupPasswordDialog`; encrypted archives are supported directly.

## Goals

- Compare any backup ZIP (plain or encrypted) with the current mods folder and XIVLauncher folder using the backup's `manifest/mods.json` and current `PenumbraReader`/`ModInventory` data.
- Report added, removed and renamed mod folders; metadata changes (Name, Author, Version, Description, Website); and Penumbra collection changes (collection added/removed, Enabled changed, Priority changed) with clear grouping and counts.
- Prompt for the password when the chosen backup is encrypted, retry on a wrong password, and report invalid wrappers/corruption non-retryably.
- Handle incomplete backups gracefully: a backup may lack `manifest/mods.json` (compare unavailable but restore still possible), or lack Penumbra/Dalamud entries (restore unavailable for that component / entirely).
- Restore only Penumbra state (`penumbra/Penumbra.json`, `penumbra/Penumbra/**`) and Dalamud config (`dalamud/dalamudConfig.json`) to the configured XIVLauncher folder. JustBackup archives, `.7z` extraction and mod folders stay outside this feature.
- Guard restore against a running FFXIV/XIVLauncher before confirmation and again before writing; block with a clear message.
- Verify the selected archive before writing, create a complete safety snapshot of the current files in the affected components, stage writes, and roll back overwritten/added files if a write fails or is canceled.
- Report restore outcome clearly: files added/overwritten/unchanged, snapshot location, errors, and whether rollback succeeded or was partial.
- Keep the UI consistent with existing palette roles, fonts, custom controls, Per-Monitor V2 DPI and zoom; no redesign.
- Update `RESTORE.md`, user/development/README/smoke docs and tests (using synthetic temporary data only).

## Non-goals

- No restore of mod folders, mod files or `meta.json`; no deleting or renaming mod folders.
- No restore of JustBackup archives, no `.7z` extraction, no automatic JustBackup restore workflow.
- No delete/mirror restore: current Penumbra/Dalamud files not present in the backup remain untouched.
- No restore of `manifest/*`, `RESTORE.md` or other non-restorable entries into the launcher folder.
- No new packages, palette tokens, font families, installer changes or command-line mode.
- No changes to backup creation format, `manifest/mods.json`, `manifest/checksums.json`, reports, encryption format, retention, history toolbar, themes or zoom behavior.
- No backup history/checksum or HTML manifest work beyond what already exists.
- No standalone snapshot-restore UI; snapshots are for manual recovery and for automatic rollback.
- No claim that metadata-based rename detection is certain; it is a labelled heuristic.

## Anti-goals

- Writing any file outside the mapped Penumbra/Dalamud targets (path traversal, absolute paths, drive/ADS segments, duplicate targets).
- Overwriting or deleting current files before the safety snapshot is complete and verified as written.
- Leaving partial changes, staged temp files, or a half-written snapshot when a restore fails or is canceled.
- Restoring while FFXIV/XIVLauncher is running without a clear guard.
- Reporting rollback as successful when any restore-back step failed, or hiding the snapshot path on failure.
- Blocking the UI thread during archive decryption, comparison, snapshotting or restore I/O, or letting stale/canceled work update the dialog.
- Saving unsaved path/option edits or changing `config.json` as a side effect of compare/restore.
- Claiming that restoring config restores installed mods, or that rename detection is definitive.

## Constraints

- Follow `AGENTS.md`: Core stays UI-free; Windows app stays Per-Monitor V2 DPI aware; generated names/manifests/timestamps are culture-invariant; custom drawing scales through `UiDrawing.Scale`/`DeviceDpi`/zoom and fonts use `UiFonts` roles.
- Tests use the custom console runner (`tests/XivBackup.Tests`, every test registered in `Program.cs`), temporary directories and synthetic inputs only; never live FFXIV/mod folders, `%APPDATA%\XIVLauncher`, `%LOCALAPPDATA%\JustBackup`, Documents/My Games, real `config.json`, or any real user paths. Every new test and smoke scenario explicitly points all config paths (`ModsDir`, `XIVLauncherDir`, `JustBackupDir`, `OutputDir`, `LogDir`, data/snapshot dir) at a fresh temp directory; never rely on environment-derived defaults for paths touched by compare/restore. UI smoke uses synthetic temp data.
- Use only existing palette tokens and existing `ThemeButton`/`RoundedSurface`/`FieldFrame`/`OptionCheckBox`/`BackupPasswordDialog`/theme patterns; keep WCAG 2.2 AA contrast, keyboard operation, visible focus cues and accessible names.
- Main action row must fit at minimum window size and every zoom preset. New custom-drawn geometry, if any, scales through `UiDrawing`.
- Verify with `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
- Only intentional fixture updates: `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md` (and any guide-text assertions) for the updated embedded `RestoreGuide.md`. `mods.md`, `mods.json` and `backup-report.txt` fixtures stay unchanged.

## Approaches

- **Chosen: Core comparer + restore service + one modal dialog from the main action row.**
  - `BackupComparer` reads the backup through `BackupArchiveReader`, parses `manifest/mods.json`, scans current state via `PenumbraReader`/`ModInventory`, and returns structured diff results. `RestoreService` owns preflight, verification, snapshot, staging, apply, rollback and result reporting. Both are UI-free and testable with temp folders.
  - A single modal dialog reuses `BackupPasswordDialog` and the existing theme/font/zoom plumbing, keeps the open archive for the comparison, shows the diff, gets confirmation, and restores. One secondary button fits the existing main action row.
- **Rejected: restore implemented directly in the dialog/App.** Hard to test rollback/cancellation thoroughly without live UI; mixes UI-free logic into the app.
- **Rejected: mirror restore (delete extra current Penumbra files).** Riskier: a stale or partial snapshot could delete user data, and a backup made with a subset of components could wipe current files. Overwrite/add only matches the chosen semantics.
- **Rejected: ZIP safety snapshot.** One artifact is tidy, but a folder mirrors the launcher layout directly for manual recovery and rollback, and is easier to inspect; a `snapshot.json` manifest records file metadata.
- **Rejected: rename detection by file content or folder-name similarity.** Content hashing of mod folders is out of scope (mods are not backed up); name similarity is noisy. Metadata fingerprinting with unambiguous pairing is simple and explainable.
- **Rejected: separate Compare dialog + separate Restore wizard.** Two flows duplicate archive opening/password handling and delay feedback; one dialog can compare then confirm restore.
- **Rejected: Compare button in Recent backups toolbar.** The toolbar is already crowded at 150% zoom/minimum width and only lists matching filenames in the output folder; the dialog accepts any ZIP. The main action row remains the single direct entry point.
- **Rejected: hard-coded manual restore only.** Already exists in `RESTORE.md`; guided restore adds safety checks, snapshot and rollback.

## Design

### Restore scope and archive mapping

Only these archive entries are restorable:

| Archive entry | Target path |
| --- | --- |
| `penumbra/Penumbra.json` | `<XIVLauncherDir>\pluginConfigs\Penumbra.json` |
| `penumbra/Penumbra/<relative>` | `<XIVLauncherDir>\pluginConfigs\Penumbra\<relative>` |
| `dalamud/dalamudConfig.json` | `<XIVLauncherDir>\dalamudConfig.json` |

- `<relative>` uses forward-slash ZIP path segments. It must contain at least one segment; every segment must be a safe file name (no `.`/`..`, no empty segment, no `\`, no `:`, not rooted). Resolve the full destination under the target directory and reject anything escaping it.
- Reject duplicate target paths (case-insensitive) and any `penumbra/` entry that does not match the two penumbra patterns (unsupported layout) as an invalid restore source, before any changes. Non-restorable top-level entries (`manifest/*`, `RESTORE.md`, `justbackup/*`) are simply ignored for restore.
- Validation is all-or-nothing for restore but does not block comparison: mapping validation runs while building the comparison result and again in restore preflight/service. If mapping validation fails, compare still shows the mod diff when the manifest is readable, adds a clear blocking warning naming the problem, reports restore as unavailable (`RestoreAvailable = false` / validation errors in the comparison model), and the UI disables **Restore**. Preflight/service revalidate and fail before snapshot or writes if called anyway. Unsupported/invalid `penumbra/` entries are never silently skipped for restore.
- Target path checks are filesystem-aware in preflight and again immediately before staging/apply: for every existing path component below `XIVLauncherDir` along a mapped destination (including `pluginConfigs`, `Penumbra`, intermediate directories and the destination file itself), reject restore with a clear error naming the path if any component has `FileAttributes.ReparsePoint` (symlink/junction). This prevents writes escaping the mapped tree and guarantees snapshot/rollback coverage. Snapshot traversal also skips reparse-point directories and files, matching `PenumbraReader`; a targeted reparse-point destination is rejected rather than followed.
- Components: **Penumbra** = all matched `penumbra/` entries (config + data files); **Dalamud** = `dalamud/dalamudConfig.json`. A backup may contain one or both. Missing component entries are allowed; if neither exists there is nothing to restore.
- Current mods folders are never written, renamed or deleted. Mod comparison is informational; restore rewrites only the launcher Penumbra/Dalamud paths above.
- Define a shared Core path-mapping/validation helper used by compare/restore and tests so mapping rules live in one place.

### Backup opening, encryption and archive access

- Open with `BackupArchiveReader.OpenAsync(path, password, token)`. It already supports plain ZIPs and encrypted wrappers, decrypts to a cleaned-up temp inner ZIP, and validates wrapper/header before password checks.
- Comparison and restore both use the open `BackupArchive` entry streams (`FindEntry`/`OpenEntry`/`EntryNames`); `RestoreService` verifies that same open archive before writing. The dialog holds one open archive for the current comparison, disposes it when re-comparing or closing, and never re-prompts during restore.
- Password prompt loop for a chosen ZIP:
  1. Try opening with no password.
  2. `BackupPasswordRequiredException` → show existing `BackupPasswordDialog` prompt mode (masked, themed, zoomed) with a message naming the ZIP.
  3. `BackupPasswordException` (wrong password or damaged header) → re-prompt with the exception message in the inline error and an empty field.
  4. Cancel/close the password dialog aborts the compare quietly (no error dialog, Restore disabled).
  5. `BackupEncryptedDataException`, `InvalidDataException`, `IOException`, `UnauthorizedAccessException` or unsupported errors → show a clear failure message, no retry prompt; invalid encrypted wrappers/corrupt payload are never treated as legacy.
- Password is never stored, logged or written to snapshot metadata; it exists only for the open operation.

### Comparison model and rules

Core parses the inner `manifest/mods.json` (UTF-8 JSON, schemaVersion 1) into existing `ModEntry`/`CollectionEntry` shapes via a tolerant reader:

- Missing entry: comparison is unavailable with a clear warning; restore may still proceed from Penumbra/Dalamud entries.
- Malformed JSON or missing/invalid required fields (`mods` array, non-empty string `FolderName`, collection name string, bool `Enabled`, integer `Priority`): comparison unavailable with a clear warning naming the problem; restore may still proceed.
- Unknown extra fields are ignored; missing optional metadata strings default to empty. `schemaVersion` must be 1 if present; unsupported versions warn and skip mod comparison.

Current state is built using existing `PenumbraReader.Read(xivLauncherDir, warn, token)` and `ModInventory.Scan(modsDir, state, warn, token)`:

- If the current mods folder does not exist, warn and treat current mods as empty (backup mods appear removed, with the warning explaining why).
- Missing current XIVLauncher folder/Penumbra collections produce the existing reader warnings; current collection data is empty. Collector warnings from scans flow into the comparison warnings.
- Current state scanning uses the path field values currently shown in the app, not saved config; compare/restore never saves settings.

Comparison output (`BackupComparison`-style model):

- `Added`: current mods whose folder name is not in the backup mods.
- `Removed`: backup mods whose folder name is not in the current mods.
- `Renamed`: paired removed/added folders. Rename pairing (unambiguous only, one-to-one):
  1. Eligibility: a mod is eligible only when its metadata was read without a warning (`Warning` empty) and `Name` is non-empty. Mods with missing/invalid `meta.json` (including the folder-name fallback) never pair. Empty individual optional fields are allowed to match empty as long as the non-empty requirement below is met.
  2. Exact match first: removed and added mods with identical `Name`, `Author`, `Version`, `Website`, `Name` non-empty, and at least one of `Author`, `Version`, `Website` non-empty. A fingerprint bucket with exactly one removed and one added folder pairs as a rename (`Possible = false`).
  3. Looser match on the remaining unpaired folders: identical `Name`, `Author`, `Website` with `Name` non-empty and at least one of `Author`, `Website` non-empty (a version-only or other difference remains); a bucket with exactly one remaining removed and one remaining added pairs as a possible rename (`Possible = true`), with any metadata/collection differences listed on that rename entry. Pairs that would qualify only by `Name` alone (all of Author, Version and Website empty) are not paired.
  4. Buckets with zero or multiple candidates on either side are not guessed; those folders stay in `Removed`/`Added`.
  5. Matching is ordinal/case-sensitive like existing inventory keys; sort all lists ordinal by folder name.
- `Changed`: folders present in both backup and current with at least one:
  - Metadata field change for `Name`, `Author`, `Version`, `Description`, `Website` (before → after, fixed field order; only differing fields included).
  - Collection change per collection name (ordinal):
    - Added membership (not in backup, in current): carry current Enabled/Priority.
    - Removed membership (in backup, not in current): carry backup Enabled/Priority.
    - Updated membership (in both, Enabled and/or Priority differs): carry before/after Enabled and Priority.
  - Sort changed mods by folder name, collections by collection name.
- For exact renames, `Renamed` entries carry backup/current entries (differences normally empty). For possible renames, include metadata/collection differences between the old backup folder's state and the new current folder's state on the rename entry.
- Comparison result also includes warnings (missing manifest, scan warnings, missing folders, blocking restore-mapping errors) and restore-scope availability (`RestoreAvailable`, count of mapped Penumbra entries, whether Dalamud config is present, mapping validation errors). UI needs counts/components without re-parsing.
- Optional differences not shown (e.g. backup `orphans` list) are ignored; folders vanishing from disk but still referenced in Penumbra appear as removed mods via current scan/orphans behavior without separate reporting.

### Restore service, preflight, snapshot and rollback

Core `RestoreService` (UI-free) takes an open `BackupArchive`, backup path/name for metadata, `xivLauncherDir`, `dataDir` (snapshot root parent) and `IPreflightProbe` (default `WindowsPreflightProbe`) and exposes:

- Preflight check (also used before showing confirmation): mapping validation passes; restorable entries exist; `xivLauncherDir` is non-empty and exists; target is writable via `probe`; no existing target path components below `xivLauncherDir` on mapped destinations are reparse points; snapshots folder under `dataDir` is creatable/writable; no running `ffxiv_dx11` or `XIVLauncher` process (same case-insensitive names as backup preflight). Fatal reasons are clear strings; e.g. running: `Close FINAL FANTASY XIV and XIVLauncher before restoring.` (may name detected process). No changes or snapshot happen on failed preflight.
- Restore operation (async, cancellable, progress messages):
  1. Validate mapping (no traversal/duplicates/unsupported `penumbra/` layout) and target paths (no reparse-point components below `xivLauncherDir`). Validate preflight again.
  2. Verify the open archive with existing `BackupVerifier.VerifyOpenArchiveAsync(archive, token)`. Require `Verified` or `LegacyVerified`; on `Failed`, return failure with all problems and change nothing (no snapshot). Legacy archives remain restorable after legacy CRC passes.
  3. Build the file plan by mapping each restorable entry to its target and classifying against the current target: `Add` (missing), `Overwrite` (exists and content differs), `Unchanged` (exists and content identical). Content comparison streams bytes/hash with cancellation. Errors reading targets fail before changes.
  4. If nothing is `Add`/`Overwrite`: return success with `FilesWritten = 0`, unchanged count and summary saying files already match; no snapshot and no writes.
  5. Create the snapshot of current files for the components present in the backup, under `<dataDir>\snapshots\restore-<yyyy-MM-dd_HHmmss>` (invariant timestamp; collision suffix `-1`, `-2`, ... when the folder exists):
     - Penumbra snapshot: current `pluginConfigs\Penumbra.json` and all regular files under `pluginConfigs\Penumbra` (skip reparse-point directories and files like `PenumbraReader`), copied byte-for-byte preserving relative layout (`pluginConfigs/Penumbra.json`, `pluginConfigs/Penumbra/...`).
     - Dalamud snapshot: current `dalamudConfig.json` if present.
     - Write `snapshot.json` at the snapshot root (UTF-8 JSON, indented, culture-invariant, `schemaVersion: 1`, `createdAt` invariant timestamp, `sourceBackup`, `targetXIVLauncherDir`, ordinal-sorted `files` with `{ path, length, sha256 }` relative paths using `/`; manifest does not list itself). Snapshot every current file in the affected components even if the backup does not overwrite it (the snapshot is a full safety copy of that current state).
     - Any snapshot read/write failure: delete the partial snapshot folder best-effort, return failure, change no target files.
  6. Re-check running processes immediately before staging; if running, remove the snapshot (nothing changed) and return failure.
  7. Stage every `Add`/`Overwrite` file: stream its entry to a unique hidden temp file in the destination's directory (create missing target directories as needed), honoring cancellation. On staging failure/cancellation: delete all staged temps, remove the snapshot (no target file changed), return Failed/Canceled.
  8. Apply staged files in deterministic ordinal order: check cancellation before each move; move temp over target (`overwrite: true`, same directory so atomic-style replace). Track each applied target and whether it existed before (overwritten vs newly added).
  9. Failure or cancellation during apply: immediately roll back with `CancellationToken.None`: for each applied target, overwrite it from the corresponding snapshot copy if it existed before, or delete it if it was newly added; delete remaining staged temp files. Collect rollback errors. Result is `Failed`/`Canceled`, includes original error/cancel summary, rollback attempted/succeeded flags, any rollback errors, and `SnapshotPath`. The snapshot folder stays whenever at least one target file was changed (success, failure or cancellation after apply began); on success it stays for manual recovery. If nothing was changed (failure/cancel before apply) the snapshot is removed and `SnapshotPath` is null.
  10. Success: return outcome with counts (`FilesAdded`, `FilesOverwritten`, `FilesUnchanged`), snapshot path, summary, and any warnings. No exceptions escape for expected I/O/validation/cancellation outcomes (cancellation is represented in the result so the dialog can show rollback status; unexpected programming errors may still throw).
- Temp files are always cleaned in `finally`; rollback never uses the canceled token; original file attributes are not required to be preserved beyond bytes, but snapshot copies are byte-identical.
- Result model includes `Outcome` (e.g. Success/Failed/Canceled), added/overwritten/unchanged counts, `SnapshotPath`, rollback attempted/succeeded, errors, warnings and a human-readable summary. Progress messages describe verifying, snapshotting, staging and applying for the dialog status line.

### Main form and Compare / Restore dialog UI

**Main form:**

- Add a secondary `ThemeButton` labelled `Compare / Restore` in the actions row next to `Create Backup`, using the existing `ThemeButton` style/outline, `BodyStrong` font role, accessible name `Compare and restore from a backup`, tooltip describing compare/restore.
- Actions row becomes three columns: expanding feedback/status, Compare / Restore button (fixed width similar to Create Backup), Create Backup. Keep the row fitting at minimum window size and each zoom preset; status text keeps ellipsis.
- Button is disabled while a backup is running, while an update install flow is active, and while closing (same rules as Create Backup). Compare/restore does not save config and does not modify `lastZip`/path fields.
- Clicking opens the modal `CompareRestoreDialog` owned by the form, passing: current `mods`, `launcher`, `output`, `dataDir`, palette, fonts and `ZoomFactor`; if Recent backups mode has a selected backup row, prefill its path (optional convenience), otherwise leave blank. Default browse directory is the current output field / backups folder. After the dialog closes, update the main status label from a brief dialog result if useful, but do not alter history rows or trigger a rescan.

**CompareRestoreDialog:**

- Themed modal `Form` using `ThemePalette`, `ThemeApplier`, existing control patterns, `AutoScaleMode.Dpi`, `AutoScaleDimensions` from zoom and `IZoomFactorProvider` so custom-drawn controls scale with owner zoom. Resizable, StartPosition CenterParent, icon/title consistent with app, Escape closes/cancels when idle, Enter in path field triggers Compare.
- Layout:
  - Backup ZIP row: label, read-only style `TextBox` inside existing `FieldFrame` with accessible name, **Browse** button opening `OpenFileDialog` filtered to ZIP archives/All files starting in the configured folder; path editable.
  - Action/status row: **Compare** primary/secondary `ThemeButton`, busy status label (polite live region) and **Close/Cancel** handling.
  - Comparison result area: themed read-only scrollable text/log view (`ThemedLogTextBox` or equivalent using `Log`/`LogText` roles and monospace `Log` font) with accessible name, showing warnings first, then counts and grouped sections: Added, Removed, Renamed (with Possible vs exact label), Changed metadata and Collection changes, restore-scope info (Penumbra file count, Dalamud included/not), and empty-state text before a comparison. Text is culture-invariant for numbers/timestamps.
  - Footer: **Restore** button (disabled until comparison success with restorable entries and not busy) and **Close** button; Restore/Confirm actions follow existing primary/secondary styling.
- Accessibility/theme: all fields/buttons/list have accessible names and descriptions; keyboard tab order logical; live status for compare/restore progress; palette contrast uses existing tokens; no new custom drawing unless scaled through `UiDrawing`.
- Compare flow:
  - Disable conflicting controls, show "Comparing...", open archive/password prompt loop off the UI thread (archive decryption and scanning), then build comparison, keep archive open, render result, enable Restore when restorable entries exist.
  - Cancel or stale compare must not update the UI; replacing the path and comparing disposes the previous archive/result (or otherwise guarantees one open archive and no stale display).
  - Show clear error on unreadable/corrupt/invalid archives or scan failures, keep Restore disabled.
- Restore flow:
  - On **Restore**, run preflight (including running-process guard) first; failures show a clear warning message and do not prompt confirmation.
  - Show explicit Yes/No confirmation (warning icon, default No) naming the backup, target XIVLauncher folder, components/file counts, that matching backup files will overwrite current files and other current files are kept, the snapshot location (`snapshots` under data dir), that mod folders and JustBackup are not restored, and to close FFXIV/XIVLauncher. Only Yes proceeds.
  - Run restore off the UI thread with progress text; disable path/Browse/Compare/Restore. While restoring, closing the dialog requests cancellation and closes only after rollback/finish; canceling restore is available and reports the canceled/rolled-back result.
  - On success show outcome and snapshot path clearly (status + result text/message), disable repeat Restore for that comparison. On failure/cancel show errors and rollback status; if rollback failed or was partial, prominently show the snapshot path for manual recovery. Keep dialog open so details can be read.
  - Dialog dispose always cancels pending work, waits for the service call to finish/clean up, and disposes the open `BackupArchive` (deleting any decrypted temp inner ZIP).

### Definition of done for behavior

- Comparing a backup shows changes even if the user never opened Recent backups; any ZIP path can be chosen.
- Encrypted backups compare/restore after password prompt with retries; canceling the prompt is side-effect free.
- Restore never writes while FFXIV/XIVLauncher is running, never modifies mods folders, never deletes extra launcher files, snapshots current affected files before writing, verifies the archive first, rolls back on failure/cancel, and reports snapshot/rollback status clearly.
- Missing manifest/mod components produce explanatory messages rather than crashes or misleading diffs.

### Documentation, fixtures and smoke coverage

- `src/XivBackup.Core/RestoreGuide.md`: add a guided restore section explaining **Compare / Restore** (select ZIP, password if encrypted, review differences, explicit confirmation, close FFXIV/XIVLauncher, overwrite/add-only semantics, Penumbra/Dalamud scope, mods/JustBackup manual, snapshot location and manual rollback from snapshot); keep existing manual JustBackup/Penumbra/Dalamud/re-download/verify instructions and renumber sections coherently.
- Update `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md` intentionally; keep other expected fixtures unchanged. Update any tests asserting guide content.
- `docs/user-guide.md`: add a **Compare and restore** section (entry point, diff categories, rename heuristic exact vs possible, warnings for missing manifest, encrypted prompt, restore scope/mapping, overwrite/add-only, running-process guard, confirmation, snapshot folder layout/manifest, rollback and failure/cancel behavior, how to manually recover snapshot files). Update the existing restore section to point at guided restore while keeping manual/JustBackup steps.
- `README.md`: mention **Compare / Restore** and snapshots in the app usage and restore/ZIP summary.
- `docs/development.md`: document comparer/restore service models, path mapping/validation, manifest parsing, rename rules, snapshot layout and manifest, verification/staging/rollback/cancel behavior, test seams, dialog/theme/DPI wiring, tests and smoke scenario.
- `docs/ui-smoke-checklist.md`: add Compare / restore section (direct button, picking ZIP, encrypted prompt, diff display, minimum/150% zoom, both themes, restore confirmation, process block simulation/manual, snapshot creation, success and failure/cancel behavior).
- `docs/backlog.md`: mark item 2 as implemented with a link to this spec (consistent with item 3).
- `tests/XivBackup.UiSmoke`: add a synthetic `restore` (or `compare`) scenario with temporary mods/launcher/collection files, a synthetic backup ZIP containing Penumbra/Dalamud and `manifest/mods.json`, and open the Compare / Restore dialog prefilled for visual/interactive checks; never live data. Document the scenario in usage/chooser/docs/AGENTS if updated.

### Tests

All tests use temp directories and synthetic fixtures; register every test in `tests/XivBackup.Tests/Program.cs`. Test setup must never touch real user locations (verify no test constructs compare/restore or dialog paths from `BackupConfig.Defaults` without overriding every path to the temp directory, and no test opens `%APPDATA%`, `%LOCALAPPDATA%`, `C:\FFXIV Mods`, Documents/My Games or the repo's real `config.json`).

- **Compare core:** added/removed folders; exact rename; possible rename (version differs) with metadata/collection differences; ambiguous duplicates not paired; missing/empty/sparse metadata and metadata-warning mods not paired; metadata changes (all fields); collection enabled/priority changes, added/removed collection membership; no differences; missing `manifest/mods.json` warning; malformed/unsupported manifest warning; missing current mods folder/launcher warnings and empty current state; current scan warnings propagated; cancellation; opening encrypted backups with correct/wrong/missing password via comparer; restore-scope counts/components mapping; mapping validation failure still shows mod diff while marking restore unavailable.
- **Restore core:** path mapping for Penumbra config/data and Dalamud; ignore manifests/RESTORE/justbackup; reject traversal/unsafe/duplicate/unsupported `penumbra/` entries with no writes; existing reparse-point components below the launcher folder (directory or destination file) rejected with no writes; overwrite/add only and preserve extra current files; create missing directories; skip unchanged files and report nothing-to-do; snapshot folder naming/collision, contents byte-identical, `snapshot.json` fields/sorted entries/hashes/culture-invariant timestamps, snapshot only affected components and skips reparse-point files/dirs; snapshot failure leaves target untouched; preflight failures (missing launcher, unwritable target/snapshot root, no restorable entries); running `ffxiv_dx11`/`XIVLauncher` blocks preflight/restore with clear message and no changes; archive verification failure blocks restore before snapshot/writes; legacy verified archive restores; encrypted archive restores with correct password (and corrupt/wrong-password failure paths); success result counts/summary/snapshot path; failure mid-apply rolls back overwritten and newly added files, preserves other files, removes temps, reports rollback; rollback failure path reported with snapshot path (via injectable seam/locked file as practical); cancellation before/during staging/during apply cleans temps and rolls back, snapshot kept only when a target changed or removed otherwise; no temp files left; expected I/O failures return result instead of escaping; culture independence of snapshot folder/manifest (e.g. non-invariant culture).
- **UI/presentation:** main form has Compare / Restore button with text/accessible name/tooltip, stays enabled only when allowed, fits at minimum size and zoom presets; dialog constructs themed/DPI-scaled controls with accessible names and expected zoom provider; diff text formatter sections/counts/empty states; password retry/cancel flow can be exercised via internal helper or dialog methods without showing a window where practical; dialog dispose cleans open archive/temp; updated main action row layout tests; existing palette/contrast tests pass (no palette change expected).
- **RESTORE fixture/guide:** archive fixture matches updated `RESTORE.md`; encrypted guide still contains encryption preamble + updated guide; other fixtures unchanged.

## Verification

- `dotnet build XivBackup.slnx -c Release`
- `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all pass)
- Run `dotnet run --project tests/XivBackup.UiSmoke -- restore` (or named scenario) with synthetic data to visually check the dialog in both themes, minimum size/zoom and restore flow; run a normal setup scenario to check the main action row at minimum/zoom.
- Manually confirm docs (`README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`, `docs/backlog.md`) and `RestoreGuide.md` fixture are consistent and no partial/temp files remain after failure/cancel tests.

## Left to the builder

Choose exact class/file/method names (`BackupComparer`, `RestoreService`, result/plan records, path mapper, manifest reader), snapshot manifest field naming details consistent with the stated fields, exact diff text layout and dialog dimensions/row metrics that fit at zoom presets, how test seams are provided for deterministic rollback-failure/cancellation tests, exact async/password-prompt helper placement inside the dialog or app, exact wording beyond required safety/guard/confirmation content, and the precise smoke scenario name/registration updates.
