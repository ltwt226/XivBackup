# View manifest action design

## Intent

Let a user open a backup's self-contained `manifest/mods.html` directly from XivBackup instead of extracting the ZIP and browsing to the file manually. The action lives in the **Recent backups** toolbar among the other selection-based backup actions: the user selects a backup row from the list, then clicks **View manifest** to open that backup's mod inventory in the default browser.

The action also covers older backups selected from history, including encrypted backups, while keeping the just-created backup reachable through the same list. The user chose the Recent backups toolbar after reviewing alternative placements.

## Goals

- Add a **View manifest** button to the Recent backups toolbar, after **Open report**, built on the existing `ThemeButton` control so theme palettes, hover/press/focus transitions, disabled styling and reduced-motion snapping stay consistent.
- Enable **View manifest** when a history row is selected and no incompatible operation is running (history scan/verify/decrypt/cleanup, backup run, install flow, close flow or another manifest view). It is disabled with no selection and updates immediately with selection and action-state changes.
- On click, validate and extract `manifest/mods.html` from the selected backup to a safe temp file with an `.html` extension, then open it through the existing `OpenPath` default-browser pattern.
- Reuse `BackupArchiveReader.OpenAsync` and the `BackupPasswordDialog` / `PromptArchivePassword` flow for encrypted backups: prompt for the password, show the inline wrong-password error and allow retry, cancel cleanly with no temp file, and never persist or log the password.
- Report missing `manifest/mods.html` (for example a backup created with **Mod manifest** unchecked or a legacy archive), corrupt/truncated archives, missing files, and IO failures with clear messages rather than crashing or opening a browser.
- Extract atomically with temporary-file cleanup on failure and cancellation, using culture-invariant, collision-safe naming under `%TEMP%\XivBackup\manifests\<backup-stem>\mods.html`.
- Generalize the existing report extraction into a UI-free Core helper and reuse it for both `manifest/backup-report.txt` and `manifest/mods.html` instead of duplicating ZIP/decryption or temp-cleanup logic.
- Keep the toolbar layout unclipped at minimum window size and every zoom preset (80–150%) in both themes, with correct tab order, accessible name, tooltip and motion consistent with existing toolbar buttons.
- Update user-facing docs, development notes and the UI smoke checklist, and add a UI smoke scenario for manual inspection.

## Non-goals

- No changes to the HTML manifest format, backup archive contents, `manifest/backup-report.txt`, `manifest/checksums.json`, `RESTORE.md`, encryption format, retention, history scanning/verification, compare/restore or configuration schema.
- No Activity log, destination-row or action-row View manifest button; no automatic browser launch when a backup finishes.
- No toolbar action operating on `lastZip` alone; the action follows the selected Recent backups row, like **Open report**.
- No browser embedding, web view control, browser selection setting or new packages.
- No automatic extraction of other manifest files (`mods.md`, `mods.json`) and no manifest viewer/editor inside the app.
- No unrelated backlog work, README screenshots, ZIP fixture changes or new theme/motion tokens.

## Anti-goals

- Opening the browser before the archive has been opened, validated and extracted successfully.
- Temporarily storing decrypted plaintext, extracted HTML or part of a file in the output folder or backup data folder, or leaving `.tmp` files behind after success, cancel or failure.
- Logging, displaying in status/messages, persisting or including the password in temp names.
- Blocking the UI thread during decryption/extraction, duplicating AES-GCM/decryption code in the app, or deleting a previously extracted valid file when a later extraction fails.
- Enabling the button while a backup or update install is active, while closing, or while the selected file is being processed.
- Clipping toolbar labels at minimum size/80% zoom or hard-coding unscaled geometry.

## Constraints

- WinForms on Windows, .NET 10, existing Per-Monitor V2 DPI awareness and zoom scaling; no new packages.
- Reuse `ThemeButton`, `ThemeApplier`, `PromptArchivePassword` / `BackupPasswordDialog` and `OpenPath`.
- Extraction logic lives in `XivBackup.Core` and is UI-free; UI-only prompting/opening stays in the app.
- Passwords are never stored, logged, reported or included in paths. `BackupArchiveReader.OpenAsync` continues to own encrypted-wrapper validation and decrypted temp cleanup.
- Tests use temporary data and synthetic inputs only; never live FFXIV/mod folders or a real browser.
- Register every new console test in `tests/XivBackup.Tests/Program.cs`; follow the existing UI smoke scenario convention and AGENTS.md scenario list.
- Existing fixture expectations must stay unchanged because archive contents and `RESTORE.md` do not change.

## Approaches

- **Chosen: selection-driven Recent backups toolbar button backed by a shared Core extraction helper.** Matches the user's preferred placement and the existing **Open report** interaction model: select a row, click the action. Works for the newly created backup (when viewing Recent backups) and older/encrypted backups. Reusing the existing password dialog, `ThemeButton` and archive reader gives consistent accessibility, motion and cleanup behavior with minimal new surface.
- **Rejected: post-backup button tied to `lastZip` in the Activity header, destination row or action row.** Clearly discoverable immediately after a run, but the user preferred selecting a backup row in the history list; it would also leave old backups without the action and duplicate the file-action model.
- **Rejected: manifest-specific ZIP/decryption code in `MainForm`.** Would duplicate encrypted-wrapper, password-check, inner-temp cleanup and temp-write logic already handled by the report extraction path and `BackupArchiveReader`.
- **Rejected: extracting into the output folder, app data folder or a fixed temp filename.** Clutters user folders or risks partial/stale files being opened. A per-backup temp folder with unique temp-file write and atomic replace keeps failures isolated.
- **Rejected: auto-opening the manifest after a backup finishes.** Launches an external browser without the user selecting a backup and conflicts with the chosen select-then-click flow.

## Design

### Core entry extraction helper

Add a UI-free Core helper (for example `BackupArchiveExtractor` in `src/XivBackup.Core/`) used by both report and manifest extraction.

- Inputs: archive path, exact entry name, optional password, a temp subfolder, output file name, a clear missing-entry message, and a `CancellationToken`.
- Temp root is `%TEMP%\XivBackup`. Report extraction keeps the existing `reports\<backup-stem>-backup-report.txt` destination. Manifest extraction uses `manifests\<sanitized-backup-stem>\mods.html`, so the opened file always has an `.html` extension and a readable, invariant backup-derived name.
- If the stem is empty or contains invalid filename characters, replace invalid characters with `_` using ordinal comparison and fall back to `backup`; never allow path separators or `..` from the stem to escape the temp root.
- Open the archive with `BackupArchiveReader.OpenAsync(archivePath, password, token)` for both unencrypted and encrypted archives. Look up the exact entry name with ordinal comparison; if absent, throw `InvalidDataException` with the caller-provided message (manifest message explains that the backup has no `manifest/mods.html` and may have been created without **Mod manifest** selected).
- Stream the entry bytes to a unique temporary file in the destination directory (`.<guid>.tmp`, invariant naming), flush, then atomically replace the destination with `File.Move(temp, destination, overwrite: true)`.
- In `finally`, delete the temporary file if it still exists. On failure or cancellation, leave any previously extracted destination file intact (unless the atomic move already succeeded) and clean up empty newly created directories where practical. Wrap unreadable/corrupt archive failures as friendly `InvalidDataException` messages; propagate `BackupPasswordRequiredException`, `BackupPasswordException`, `BackupEncryptedDataException`, `OperationCanceledException` and IO/access exceptions with readable messages so the UI can distinguish retryable password failures from fatal errors.
- `MainForm.ExtractReportToTempAsync` and the existing sync `ExtractReportToTemp` delegate to the Core helpers with the existing report entry, report temp path and existing missing-entry message. Existing report tests keep passing.

### Recent backups toolbar

- Add `viewManifest` as a `ThemeButton` in `InitializeHistoryPanel`'s toolbar, placed directly after **Open report**.
- Presentation:
  - Text: `View manifest`
  - Accessible name: `View manifest for selected backup`
  - Tooltip: `Open manifest/mods.html from the selected backup in your browser`
  - Default secondary styling (no primary accent), using `ThemeButton`'s existing hover/press/focus/disabled motion and `ThemeApplier` palette application.
- Update the toolbar's fixed column widths and tab indices intentionally so Verify, Open report, View manifest, Decrypt, Reveal, Delete and the retention/cleanup controls fit at 80–150% zoom and minimum window size without clipped labels or overlap. Keep tab order in visual order and verify the new button is reachable with Tab.

### Button state and busy interaction

- `UpdateHistoryActions` computes `viewManifest.Enabled`: a row is selected, the file action is not busy, no history operation is active (scan, verify, decrypt or cleanup), no backup run is active, no update install flow is active, and the form is not closing. The new view-manifest busy flag also disables it during its own prompt/extraction.
- While a manifest view is prompting or extracting (`manifestBusy`), disable all conflicting actions to keep one file operation at a time: **Verify**, **Open report**, **View manifest**, **Decrypt**, **Reveal**, **Delete**, **Clean up now**, **Refresh**, **Create Backup**, **Compare / Restore**, and starting an update install. The mode switch remains available and cancels the in-flight manifest operation through the same history-slot cancellation path used by other history operations. The retention field may remain usable because it does not start a file operation immediately.
- `RefreshUpdateActions` and closing transitions also refresh this state so starting an install/close or backup immediately disables the button, and ending the operation re-enables it when a row is still selected.
- Selection changes, history refresh/selection rebuilds, scan completion and cancellations all flow through `UpdateHistoryActions`, like **Open report**. A selected legacy, corrupt, unencrypted or encrypted row remains selectable; clicking validates the archive and shows the appropriate message rather than disabling based on row metadata.

### Open manifest flow and lifecycle

- Clicking while eligible selects the current `backupList.SelectedRow`, captures its path, filename and encrypted flag, and runs `OpenSelectedManifestAsync`.
- If the selected file no longer exists, set a Failed status, show `The backup file no longer exists.`, and refresh history as **Open report** does.
- Use the existing `HistoryOperationSlot` (`historySlot.Begin()` / `Complete`) for the manifest view, with a `manifestBusy` flag and tracked `manifestWork` task. Reusing the slot means the existing cancellation paths — switching between Recent backups and Activity log, refreshing/starting a history scan, starting a backup run, replacing the slot with another history operation, and form close/dispose — cancel the manifest extraction token. Track `manifestWork` so `OnClosing` cancels any in-flight manifest view and waits for its temporary-file cleanup before allowing the window to close (no extra close prompt).
- Capture the selected row and its encrypted flag before awaiting. Suppress `OpenPath` and any success/error UI when the token was canceled, the slot epoch is stale, or the form is closing/disposed. Merely minimizing or deactivating the window does not cancel the operation.
- For an encrypted row, loop with `PromptArchivePassword("View encrypted manifest", $"Enter the password to view the mod manifest for {fileName}.", "View manifest", passwordError)`:
  - The prompt uses the existing themed, zoom-scaled, masked `BackupPasswordDialog` in Prompt mode.
  - `BackupPasswordRequiredException` and `BackupPasswordException` set `passwordError` from the exception message and re-prompt, showing the inline error on the dialog. Cancel returns immediately without extracting, opening a browser or changing status.
  - Missing entries, corrupt/truncated payloads, invalid wrappers, IO failures and other non-password errors are not retried as password errors; they stop the loop with a clear message.
- Run extraction off the UI thread via the Core helper with `BackupFormat.ModsHtmlEntry` and the active history-slot token. Check the token, slot epoch and form state after the await; on success, call `OpenPath(extractedPath)` so the default browser opens the `.html` file. Do not display or log the password; never include it in status, message boxes, logs or temp names.
- On a missing manifest, corrupt archive or IO/access failure, set a Failed status and show a warning dialog titled `Cannot view manifest` with the friendly message (for example, the backup does not include `manifest/mods.html`). Cancellation and prompt cancel are silent clean exits; a canceled or superseded extraction never launches the browser and leaves no temp file.
- Provide an internal test seam (optional prompt, opener and error reporter delegates) so MainForm tests can exercise retry/cancel/missing/corrupt/cancellation paths with fake delegates without modal dialogs or a real browser. Production behavior uses the real dialog, `OpenPath` and `MessageBox`.

### Accessibility, motion and layout

- Reuse `ThemeButton` without custom drawing or animation code, so hover/press/focus durations, reduced-motion snapping, disabled clearing and palette contrast remain identical to the other toolbar buttons.
- Accessible name and tooltip describe both the action and selected backup scope. Selection changes announce through existing history list behavior; failure messages use the existing status label and modal warning.
- Update `History` layout column budget and tests for full labels at minimum window size and 80/90/100/125/150% zoom in both themes. No new hard-coded unscaled pixels.

### Tests

- Add Core entry-extraction tests (registered in `tests/XivBackup.Tests/Program.cs`):
  - unencrypted archive extracts `manifest/mods.html` bytes exactly to the expected `.html` temp path;
  - encrypted archive with correct password extracts; wrong password throws `BackupPasswordException` and leaves no output/temp; missing password throws `BackupPasswordRequiredException`;
  - missing entry throws the clear `InvalidDataException` message and leaves no file;
  - corrupt/truncated archive throws a friendly failure and leaves no temp;
  - repeated extraction safely replaces the destination without leaving `.tmp` files; failed/canceled extraction cleans partial temp files and preserves any prior valid destination; cancellation is honored and leaves no temp files.
- Add MainForm tests for the View manifest button:
  - label, accessible name, tooltip, secondary styling and placement/tab order in the toolbar;
  - disabled with no selection, enabled for a selected row, disabled during history operations, active backup, install flow, closing and its own busy state, and updated after selection changes;
  - busy manifest view disables conflicting toolbar actions and main actions, and switching modes or closing cancels the in-flight extraction, suppresses the browser launch and cleans up temp files;
  - selected backup without `manifest/mods.html` reports a clear error, does not call the opener and leaves no temp;
  - encrypted selected backup prompt flow: wrong password re-prompts with the inline error, correct password extracts and opens the `.html` path, cancel exits without opener/temp, and password never appears in logs/status;
  - corrupt/missing-file selected backup gives friendly errors; success opens the extracted path via injected opener;
  - layout fit at minimum size and every zoom preset in both themes, including full toolbar button labels and the new button.
- Keep existing report extraction, encryption and UI motion tests passing; no fixture expectation changes.
- Add UI smoke scenario `manifest` (listed in `tests/XivBackup.UiSmoke`, AGENTS.md and docs) with temporary synthetic backups: one plain backup containing `manifest/mods.html`, one encrypted backup with a password and manifest, and one without a manifest, opening **Recent backups** so the button can be inspected and clicked manually. Automated console tests use fake open delegates and never launch a browser.
- Update `docs/ui-smoke-checklist.md` with manual checks for selection enablement, plain/encrypted/cancel/wrong-password/missing-manifest/corrupt cases, temp cleanup, themes, minimum size, zoom presets, tab order, accessible names and reduced motion.
- Update `README.md`, `docs/user-guide.md`, `docs/development.md` and AGENTS.md smoke/development notes. Do not modify `RESTORE.md` or archive fixtures.

## Verification

- `dotnet build XivBackup.slnx -c Release` (0 warnings/errors).
- `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all tests pass, including new extraction and MainForm tests).
- Inspect the `manifest` UI smoke scenario manually in both themes/minimum size/zoom presets as practical, confirming the toolbar button, selection states, encrypted retry/cancel, missing-manifest message and browser opening behavior.
- Confirm no `.tmp` files remain after failed/canceled extraction and no generated archive or fixture output changed.
