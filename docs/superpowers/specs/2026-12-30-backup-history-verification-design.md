# Backup history and re-verification design

## Intent

Let users see and manage the backup ZIPs already in their output folder, and let them re-check an existing backup later after copying, cloud syncing or moving drives. Every new backup carries its own machine-readable SHA-256 manifest, so verification does not depend on the in-memory state of the run that created it.

The user chose a **Recent backups mode in the existing lower panel** (not a separate dialog), a checksum manifest embedded in each new ZIP, legacy backups remaining usable with a clearly labelled CRC check, and retention that is **off by default** (`0` = keep all).

## Goals

- Embed `manifest/checksums.json` in every backup written by `VerifiedZipWriter`: schema version, algorithm and sorted `{name, length, sha256}` entries for every other ZIP entry, including `manifest/backup-report.txt`.
- List existing `FFXIV-Backup-*.zip` backups in the output folder with date, size, report status, checksum availability and session verification state.
- Provide actions on a selected backup: **Verify**, **Open report**, **Reveal**, **Delete**; plus **Refresh**.
- Verify new backups against their manifest (missing/extra entries, length and SHA-256 mismatches) and verify legacy backups without a manifest with a full-read ZIP CRC check, labelled as legacy.
- Add **Keep last N backups** retention, persisted in config, off by default, auto-applied after successful backups when enabled, with a confirmed manual **Clean up now**.
- Show the history in a second mode of the existing lower panel, sharing its header, theme, DPI scaling and zoom behavior.
- Keep existing backup behavior, failure cleanup, log naming, update flow, theme and zoom persistence intact.

## Non-goals

- No restore/compare, encryption, scheduled backups or headless CLI.
- No new packages, palette tokens, font families or top-level windows.
- No authenticated/signed checksums: the manifest detects corruption and accidental changes after copying or syncing, not deliberate tampering by someone who can rewrite both files and manifest.
- No history database or persisted verification results. The list is derived from the output folder on demand; verification state is session-only.
- No changes to `manifest/mods.md` or `manifest/mods.json` output.
- No changes to logs, log naming or the embedded JustBackup internal contents (only the stored archive bytes are hashed).

## Anti-goals

- Listing or deleting unrelated `.zip` files, logs, temp files or folders in the output folder.
- Claiming a legacy backup passed SHA-256 verification when it has no manifest.
- Deleting backups by default or on a failed/canceled backup.
- Running scans, verification, report extraction or pruning on the UI thread in a way that freezes the window.
- Blocking the activity log's collapsed idle state or its height budget at minimum size, zoom or DPI scaling.
- Saving unsaved path/option edits or turning `Theme: System` into an explicit theme when changing retention.

## Constraints

- Keep culture-invariant generated names, reports, manifests and fixtures; only intentional fixture changes are allowed.
- Use only existing `ThemePalette` roles; new custom drawing uses `UiDrawing.Scale`/`DeviceDpi`/zoom and fonts come from `UiFonts` role bindings so zoom updates them.
- Preserve WCAG 2.2 AA contrast, keyboard operation, visible focus cues, accessible names/roles and the polite live status label.
- Never test with live FFXIV/mod folders; use temporary data dirs and synthetic inputs.
- Tests are the custom console runner in `tests/XivBackup.Tests` (register new tests in `Program.cs`); UI smoke uses `tests/XivBackup.UiSmoke` with synthetic temp data.

## Approaches

- **Chosen: manifest inside the archive + lower-panel mode + opt-in retention.** `manifest/checksums.json` travels with the ZIP automatically. The lower panel already owns collapsible layout, palette, zoom and DPI behavior, so a second mode needs no new window. Retention defaults to keep-all and only touches app-generated backup names.
- **Rejected: sidecar `.sha256`/checksum file next to the ZIP.** Lost or separated when a user copies only the ZIP; clutters the output folder.
- **Rejected: separate Recent backups dialog.** Roomier list, but adds window theming/DPI/zoom plumbing and no at-a-glance history beside the activity log.
- **Rejected: inline history section in the settings workspace.** Crowds the fixed settings surface, especially at 150% zoom and minimum window size.
- **Rejected: disable Verify for legacy backups.** Listing but refusing to check old backups leaves users without any quick corruption check. A clearly labelled full-read CRC check is useful and honest.
- **Rejected: automatic nonzero retention default.** Deleting user backups without an explicit choice is too surprising; default `0` keeps all.

## Design

### Checksum manifest format

`manifest/checksums.json` is UTF-8 JSON with fixed lower-case field names:

```json
{
  "schemaVersion": 1,
  "algorithm": "SHA-256",
  "entries": [
    { "name": "RESTORE.md", "length": 1954, "sha256": "<64 lower-case hex>" },
    { "name": "manifest/backup-report.txt", "length": 1234, "sha256": "<64 lower-case hex>" }
  ]
}
```

- `entries` covers **every ZIP entry except `manifest/checksums.json` itself**, including `manifest/backup-report.txt`.
- Entries are sorted ordinal by `name`; hex digests are lower-case; formatting is indented and culture-invariant. No timestamp or archive name is stored, so the manifest depends only on entries.
- The manifest does not cover itself (a file cannot contain its own digest). This limitation is stated in docs.

### Writer, report and restore guide

- Add shared constants for `manifest/backup-report.txt` and `manifest/checksums.json`; reserve both against duplicate item names like the report is reserved today.
- In `VerifiedZipWriter.WriteAttemptAsync`: write payload items, build the summary, call `reportFactory`, write `manifest/backup-report.txt`, then build and write `manifest/checksums.json` from all digests written so far. Collect its digest and run the existing `ZipVerifier` over the complete expected set (payload + report + checksums) before moving the temp file. The collision retry path regenerates both generated metadata files with the final output filename.
- The final `ZipWriteResult.Summary` returned to `BackupService` keeps exposing payload entries/digests only (excludes report and checksums); `reportFactory` keeps receiving the payload summary as today.
- `backup-report.txt` adds `Checksum manifest: manifest/checksums.json (SHA-256)` after the output archive line and changes its final note to mention re-verifying against the manifest.
- `RestoreGuide.md` adds a short **Verify this backup** section explaining that `manifest/checksums.json` lists length and SHA-256 for every other file, excludes itself, and can be re-checked with **Verify backup** in XivBackup.
- Intentional fixture updates: `Fixtures/Expected/backup-report.txt`, `Fixtures/Expected/RESTORE.md`, and the expected ZIP entry list in `ArchiveFixtureTests` (adds `manifest/checksums.json`); `mods.md` and `mods.json` fixtures stay unchanged.

### Verification

- Extract the SHA-256 streaming helper currently inside `ZipVerifier` so write-time verification and history verification share it. Keep `ZipVerifier.VerifyAsync(path, expected, token)` as the write-time exact-list verifier; add a separate `BackupVerifier` for existing archives because it must tolerate the manifest's own excluded entry and report problems instead of throwing on the first mismatch.
- `BackupVerifier.VerifyAsync(path, token)` result:
  - `Verified` (used SHA-256 manifest, N entries checked),
  - `LegacyVerified` (no manifest; full-read CRC check passed),
  - `Failed`, with a list of human-readable problems (missing/extra entry, duplicate ZIP/manifest name, length mismatch, SHA-256 mismatch, invalid/unsupported manifest, archive unreadable, no entries).
- With a manifest: validate `schemaVersion == 1`, `algorithm == "SHA-256"`, valid unique entry names, non-negative lengths and 64-hex digests; reject a manifest that lists itself. Compare the manifest name set against ZIP entry names excluding `manifest/checksums.json` (so missing payload/report entries and unexpected extra ZIP entries are both failures). Stream each entry and compare length and SHA-256; collect all problems rather than stopping at the first. Malformed JSON is a failure, not a crash.
- Legacy (no `manifest/checksums.json`): enumerate all entries and stream each to completion, verifying uncompressed length and CRC-32 against the ZIP entry header (`ZipArchiveEntry.Crc32`); an unreadable/truncated/corrupt archive fails. Result is labelled **Legacy OK** and never presented as SHA-256 verification.
- Cancellation throws `OperationCanceledException`; per-file IO/ZIP errors become `Failed` problems.

### History discovery and status

- Recognized backup filenames match `FFXIV-Backup-<yyyy-MM-dd_HHmmss>[-<n>].zip` (case-sensitive generated prefix; optional collision suffix), directly inside the output folder only. Nothing else is listed, retained or deleted.
- History scanner (`BackupHistoryScanner`, background-safe and cancellable) returns entries sorted newest first by parsed filename timestamp, then collision suffix descending, then ordinal filename. Missing output folder returns an empty list; no folder is created.
- For each backup, read `manifest/backup-report.txt` from the ZIP (not by extracting to disk) to derive:
  - date/time: report `Generated:` when parseable, else filename timestamp, else file last-write time;
  - status: `OK` when `Errors (0):` and `Warnings (0):`; `Warnings (N)` when warnings > 0 and errors = 0; `Failed` when errors > 0; `Unknown` with detail when the report is missing/unrecognized or the ZIP/file cannot be read;
  - checksum availability: a three-state value — `SHA-256` when `manifest/checksums.json` is present, `Legacy` when the ZIP opened and has no manifest entry, and `Unknown` when the ZIP cannot be opened/read (so presence is unknowable; never mislabel a corrupt new-format ZIP as `Legacy`).
- Per-file errors never abort the scan. File size comes from `FileInfo.Length`. Unreadable/corrupt files still appear with status `Unknown` and checksum `Unknown` so users can delete them.

### Retention and configuration

- Add `BackupConfig.KeepLastBackups` (int, default `0` = keep all). Normalize negative values to `0` on load and save. `MainForm.ReadConfig` copies the current value so backup-time saves preserve it.
- Core `BackupRetention` owns filename matching, ordering, planning and deletion. `Plan(outputDir, keepLast, protectedPaths)` returns matching backups beyond the newest N using the same filename ordering as history, **excluding any protected path**; `Prune` deletes those paths and returns deleted paths plus per-file failure messages. `keepLast <= 0` is a no-op. It never deletes unrelated files, folders or anything outside the output folder; failures are reported, not thrown.
- Auto-prune passes the just-written ZIP as a protected path, so the verified backup from the current run is never deleted even if clock skew, a future-dated copy or a restored file makes another ZIP sort newer. In that unusual case retention may keep more than N files; deleting the current run's output is never acceptable. Manual **Clean up now** passes no protected path and simply keeps the newest N by filename order (after user confirmation).
- `BackupService`, after a successful verified write and before returning, runs pruning when `KeepLastBackups > 0`. Deleted backups are logged at INFO (`Retention: removed old backup: <path>`); deletion failures log WARN and count as backup warnings (status `Warnings`), but never fail the completed backup or remove its ZIP. Failed/canceled runs do no pruning. The embedded report is already written before pruning, so retention results live in the run log only.
- In the history UI, changing the retention value commits on Enter or focus leave, rejects/reverts empty or invalid input, and saves only `KeepLastBackups` through the existing load-modify-save pattern (preserves `Theme: System` and unsaved path/options; failure logs `[WARN] Cannot save retention: ...`).

### Recent backups UI

The lower panel gains two session-only modes: **Activity log** (default) and **Recent backups**.

```text
┌──────────────────────────────────────────────────────────────────────────┐
│ Recent backups  3 backups      Refresh  Activity log              Hide   │
├──────────────────────────────────────────────────────────────────────────┤
│ [Verify] [Open report] [Reveal] [Delete]    Keep last [0] backups (0 = all) [Clean up now] │
│ Date              Size      Report         Checks   Verify               │
│ 2026-12-30 14:02  18.4 MB   Warnings (1)   SHA-256  —                    │
│ 2026-12-29 09:10  18.2 MB   OK             Legacy   Legacy OK            │
│ 2026-12-28 20:31  17.9 MB   Unknown        Unknown  —                    │
└──────────────────────────────────────────────────────────────────────────┘
```

- **Header:** heading label changes between `Activity log` and `Recent backups`; hint shows the mode summary. Activity mode keeps **Open Log**, adds a ghost **Recent backups** mode button and Show/Hide. Recent backups mode shows **Refresh**, a ghost **Activity log** mode button and Show/Hide. Accessible names: `Open recent backups` / `Back to activity log`, `Refresh recent backups`, and toggle `Show`/`Hide activity log` or `Show`/`Hide recent backups` according to mode. Activity mode hint behavior stays as today; in Recent backups mode the hint is visible collapsed and expanded, showing `Scanning backups...`, `N backups`, `No backups found.`, `Choose an output folder.` or a scan error.
- Switching to Recent backups expands the panel if collapsed and starts a scan of the current Output folder field. Switching back keeps expansion state. Collapsing/hiding works in either mode. Starting a backup switches to Activity mode and expands it as today; during a run the user may still switch modes or collapse.
- **History body:** flat panel (`Surface`) containing a single compact toolbar row and a filling list area. Toolbar left: ghost **Verify**, **Open report**, **Reveal**, **Delete**, enabled only with a selection and disabled while a backup is running or a verification is in progress (destructive/verify actions). Toolbar right: `Keep last [text field] backups (0 = all)` (compact input in the existing `FieldFrame` style, accessible name `Keep last backups, 0 keeps all`) and ghost **Clean up now**, enabled when the committed value is > 0 and `Plan` finds backups to remove. Tooltips explain retention. On narrow/minimum widths the row still fits at 150% zoom; labels use Caption/body fonts and compact 28px logical control heights.
- **List:** single-select flat list with a compact header row and columns `Date`, `Size`, `Report`, `Checks`, `Verify`, scrolling vertically when needed. `Date` uses `yyyy-MM-dd HH:mm`; `Size` uses friendly KB/MB; `Report` is colored with `SuccessText`/`WarningText`/`FailedText`/`Muted`; `Checks` shows `SHA-256`, `Legacy` or `Unknown`; `Verify` starts `—` and becomes `Verified`, `Legacy OK` or `Failed`. Row tooltip and accessible description include the full filename and any status/verification detail. First row is selected after load; keyboard Up/Down/Home/End/Page keys move selection; visible focus cue. Empty list area shows a muted centered `No backups found in this output folder.`
- **Actions:**
  - **Verify** runs `BackupVerifier` on a background task. While running, status reads `Verifying <filename>...`; row-specific actions are disabled. Success updates the row to `Verified`/`Legacy OK` and status to `Backup verified: N entries match SHA-256.` or `Legacy check passed: N entries readable (no SHA-256 manifest).` Failure marks the row `Failed`, status shows the failure summary, and a message box lists the problems. Results are remembered for the session while the path, size and last-write time are unchanged, and cleared if missing/changed on refresh.
  - **Open report** extracts `manifest/backup-report.txt` from the selected ZIP to `%TEMP%\XivBackup\reports\<zip stem>-backup-report.txt` (overwrite) off the UI thread and shell-opens it like **Open Log**. Missing/unreadable report shows a warning.
  - **Reveal** runs `explorer.exe /select,<path>` like **Open Output**.
  - **Delete** confirms with the filename (`Delete <filename>? This cannot be undone.`), deletes the selected ZIP, refreshes and reports failure without removing it from the list if deletion fails.
  - **Clean up now** computes `Plan` for the current output folder and committed retention value; if non-empty, confirms with the count (e.g. `Delete 3 old backups, keeping the newest 5?`), prunes via Core, refreshes and sets status (`Removed N old backups.` / warning on partial failure).
- Refresh triggers: entering Recent backups mode, after a backup run, after delete/cleanup, via **Refresh**, and when the Output folder field loses focus while in Recent backups mode. Scans cancel any earlier scan; stale callbacks are ignored.
- Mode, expansion, selection, scans and verification results are not persisted.

### Background task and status rules

- There is at most one history background operation (scan or verification) at a time in the form, guarded by a cancellation source and a generation counter; stale/ignored completions never touch the UI, result cache or status label. Closing the form cancels and disposes it without blocking close.
- Starting a new scan — entering Recent backups mode, **Refresh**, Output folder focus leave in that mode, after backup/delete/cleanup — cancels any in-flight scan or verification and discards its result. Switching back to Activity log cancels any in-flight history operation. Canceled verification leaves no row result and does not change status.
- **Verify** is only enabled in Recent backups mode with a selection, no active backup and no history operation running. While verification runs: Verify, Delete and Clean up now are disabled; Refresh, mode switching, selection movement, Open report and Reveal remain usable (selection changes do not retarget the running verification; it updates the row identified by its captured path/fingerprint if still present). Its result updates the status label and row only when not canceled and still in the history generation that started it.
- Starting **Create Backup** (allowed unless another backup/update flow blocks it) cancels any in-flight history scan or verification first, switches to Activity mode and owns the status label for the run. If the user switches back to Recent backups during the run, the list may scan (read-only) but Verify, Delete and Clean up now stay disabled while the backup is active. After the run finishes, rescan if Recent backups is visible, otherwise mark history stale for the next entry; the backup's result status is not overwritten by background history work.
- **Clean up now** and **Delete** cannot overlap verification or an active backup. Retention inside `BackupService` still runs as part of the backup run; UI actions return to enabled state after the run/refresh completes.
- Verification result cache entries are keyed by normalized path, file length and last-write time; a scan keeps them only while those values match on disk and drops them when files change or disappear.

### Layout budget for history mode

- Activity mode keeps the existing budget and tests unchanged: collapsed shows only the 44px header; expanded body is 72–144px base (up to 320px tall on large windows).
- Recent backups mode uses the slack above the workspace minimum so the list has room:
  - `available = clientHeight − scaled(196 + (notice ? 60 : 0)) − scaled(WorkspaceMinimumHeight=312)`
  - `body = clamp(scaled(72), available, scaled(LogBodyTallMaxHeight=320))`
  - workspace row = `min(clientHeight − scaled(184 + (notice ? 60 : 0)) − body, maxRow)` (never forcing the workspace above its normal cap).
- Expected logical values: at 760px client without notice, body 252 and workspace 324; at 760 with notice, body 192 and workspace 324; at the 681px minimum client with notice, body 113 and workspace 324; at 1408px client, body 320 and workspace 576. Values scale by DPI × zoom.
- Workspace still holds its 312px surface minimum; header, toolbar and list rows never overlap. At the 113px minimum history body the 32px toolbar leaves about 81px for the list header and at least two rows, with scrolling for the rest.
- `UiLayout` exposes the history calculation (new method or parameter) without altering existing `CalculateHeights` results for activity mode.

### Theme, zoom, DPI and accessibility

- Use only existing palette roles and existing `ThemeButton` ghost/secondary variants: list on `Surface`, hairline row separators `Border`, header text `Muted`, normal text `Ink`, selected/hover row `Hover` with a 2px `Accent` left marker and `Accent` focus outline, report/verify statuses via semantic text colors. Extend contrast tests if any new foreground/background pair is introduced (e.g. status text on `Hover`). No new palette keys.
- Bind all new labels/buttons/field to `UiFonts` roles; custom list drawing, focus outlines, markers and row geometry scale through `UiDrawing.Scale`; body heights and header columns scale with zoom/DPI through existing WinForms layout and `UiLayout.ScaleFactor`. Verify at minimum window size, 150% zoom and both themes.
- Accessible names/descriptions on mode button, Refresh, toggle, selected-row actions, retention field, Clean up now and history list; status updates use the existing polite live status label; keyboard can reach and operate every action. Header tab order follows visual order; history body tab order follows toolbar → list → retention controls (or list first if visual order places toolbar above; keep visual order).
- Disable Verify/Delete/Clean up while a backup is running (retention inside the service may change the folder); allow Open report/Reveal when files exist. Cancel scans/verification on form close and dispose tokens; never touch disposed controls.
- Open report/Reveal/Delete handle missing, locked or invalid files with warning messages and refresh when appropriate; scan/verify failures never crash the form.

## Implementation map

- `src/XivBackup.Core/VerifiedZipWriter.cs`: shared hashing helper, checksum manifest write, reserved name, full-set verification, payload-only returned summary.
- `src/XivBackup.Core/ArchiveModels.cs` (or new `BackupFormat.cs` / `ChecksumManifest.cs`): entry constants, manifest serialize/parse/validate, shared digest type if needed.
- `src/XivBackup.Core/BackupVerifier.cs` (new): SHA-256 manifest verification and legacy CRC verification with result/problems.
- `src/XivBackup.Core/BackupHistory.cs` (new): filename pattern/order helper, history scan/status/checksum-availability records, retention plan/prune with protected-path support.
- `src/XivBackup.Core/BackupService.cs`: auto-prune and log retention after success.
- `src/XivBackup.Core/BackupConfig.cs`, `ConfigStore.cs`: `KeepLastBackups` default/normalization.
- `src/XivBackup.Core/ReportRenderer.cs`, `RestoreGuide.md`: report line/note and verify section (fixtures updated intentionally).
- `src/XivBackup.App/ModernControls.cs` or new control file: themed history list/field support; `ThemeApplier.cs` only if a new role is needed (prefer existing roles).
- `src/XivBackup.App/MainForm.cs` (possibly partial `MainForm.History.cs`): lower-panel mode switch, history UI wiring, scans/verify/report/delete/cleanup actions, retention persistence, background task cancellation, refresh triggers.
- `src/XivBackup.App/UiLayout.cs`: history-mode body/workspace budget helper.
- `tests/XivBackup.Tests`: new checksum/manifest/verifier/history/retention/config/UI-presentation tests; update `ArchiveFixtureTests`, `RenderingTests` if needed and register all tests in `Program.cs`.
- `tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt`, `RESTORE.md`: intentional updates; `mods.md`/`mods.json` unchanged.
- `tests/XivBackup.UiSmoke/Program.cs`: add `history` scenario with synthetic output folder containing new, warning, legacy and unrelated/corrupt files; list in usage and chooser; starting in Recent backups mode for inspection.
- `README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`: document checksum manifest, Verify backup, Recent backups actions, retention behavior, legacy limitation and `history` smoke checks. Refresh `docs/images/workspace-light.png` and `workspace-dark.png` if the header/history change is visible.

## Verification

- Core checksum tests: manifest present in written ZIP with expected schema/algorithm/sorted entries; covers all entries except itself (including report); each length/hash matches actual entry bytes; checksum manifest itself verified during creation; duplicate reserved names rejected; fixture archive updated intentionally and mods fixtures unchanged.
- Verifier tests: valid new backup `Verified`; tampered bytes same length, length mismatch, missing entry, unexpected extra entry, manifest listing itself, duplicate names, malformed/unsupported manifest, unreadable/truncated ZIP all `Failed` with useful problems; legacy ZIP without manifest verifies via CRC (`LegacyVerified`), corrupted legacy data fails; cancellation honored.
- History tests: filename matcher/order including collision suffixes; unrelated ZIPs, temp files, logs, folders and subfolders ignored; statuses OK/Warnings(N)/Failed/Unknown with missing or malformed report/corrupt ZIP; checksum availability SHA-256/Legacy/Unknown (unreadable archive is Unknown, not Legacy); missing output folder returns empty without creating it; date fallback; culture invariance.
- Retention tests: keep 0/no pruning; keep N keeps newest N using timestamp+suffix ordering; only matching files in output folder deleted; delete failures reported; a protected current-run path is never deleted even when a future-dated file sorts ahead (with keep 1), while other expired files are still pruned; manual cleanup without protection keeps the newest N by filename order; auto-prune after successful backup logs removals and does not prune on failed/canceled runs; config default 0, negative normalization, round-trip, `ReadConfig` preservation.
- Presentation tests: config load/save and retention-change isolation (preserves `Theme: System` and unsaved edits); `UiLayout` history heights at 760/681/1408 and scaled 1.5× while activity heights unchanged; history list formatting/selection/action enablement/accessible names where testable (including `Unknown` checks column for unreadable archives); cancellation/stale-generation behavior where testable; palette contrast for any new pair; existing palette/theme/zoom/layout tests pass.
- Build Release and run full test runner.
- UI smoke with synthetic temp data only: new `history` scenario in both themes at normal size, minimum size and 150% zoom; verify list columns, selection, enabled states, toolbar/retention fit, scrolling, empty state; verify a new and legacy backup; open report; reveal; delete (confirmation); retention change persistence (only `KeepLastBackups`, unsaved path edits kept, `Theme: System` preserved) and Clean up now with confirmation; start a backup while in history mode (switches to Activity log, auto-prune when enabled) and while verification is in flight (cancels verification without stale status/result); refresh/mode switch during verification; cancel/close during scan/verify; check keyboard tab/focus, accessible names, polite status messages and contrast.
- Update docs and refresh screenshots if visuals changed.

## Left to the builder

Choose exact control implementation for the themed list (owner-drawn ListBox vs ListView/custom control) as long as row columns, keyboard selection, focus cues, accessibility and zoom/DPI scaling meet the behavior above; choose how header mode buttons share space with Open Log/Refresh; choose exact `UiLayout` method shape/tests; choose background task helpers and cancellation plumbing in `MainForm`; implement CRC-32 for the legacy check without adding dependencies; pick exact human-readable strings for status/problem messages while keeping the required labels and prefixes clear.
