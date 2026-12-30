# View manifest Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a selection-driven **View manifest** button to the Recent backups toolbar that extracts `manifest/mods.html` from the selected backup (including encrypted backups with password prompt/retry) and opens it in the default browser.

**Architecture:** A new UI-free `BackupArchiveExtractor` in `XivBackup.Core` owns entry lookup, encrypted/plain archive opening, atomic temp-file writing and cleanup; report extraction delegates to it. `MainForm` adds the `ThemeButton` to the existing history toolbar, drives its enablement from `UpdateHistoryActions`/`RefreshUpdateActions`, reuses `HistoryOperationSlot` for cancellation, and runs a password-retry/open flow through an internal test seam.

**Tech Stack:** .NET 10, WinForms, C# 12, built-in `System.IO.Compression`/crypto, existing custom console test runner and WinForms UI smoke launcher.

**Spec:** `docs/superpowers/specs/2026-12-31-view-manifest-design.md`

## Global Constraints

- No changes to HTML manifest format, backup archive contents, `RESTORE.md`, fixtures, encryption format, retention, compare/restore, config schema or theme/motion tokens.
- `XivBackup.Core` stays UI-free; no new packages.
- Never store, log, report or include passwords in temp names/status/messages.
- Tests use temporary synthetic data only; never launch a real browser or use live FFXIV/mod folders.
- Register every new console test in `tests/XivBackup.Tests/Program.cs`.
- Verify with `dotnet build XivBackup.slnx -c Release` (0 warnings/errors) and `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all pass).
- Branch `feature/view-manifest` already contains the approved spec commit; commit each task separately.

## Review Focus

- Same backup stem from another folder or repeated clicks: extraction must atomically replace only the finished file and never leave `.tmp` files; test repeated extraction and failed-move cleanup.
- Invalid/long/unsafe backup stems in temp paths: sanitize ordinal-invalid characters and keep the result under `%TEMP%\XivBackup`; test `ManifestTempPath` with invalid stem characters.
- Corrupt/truncated archive entry or I/O failure after temp creation: clean the temp file, keep any prior valid destination and report a friendly error; test failure cleanup and corrupt archive.
- Mode switch/refresh/close during extraction: cancel the history-slot token, suppress `OpenPath`, and wait for cleanup before closing; test prompt-time cancellation, mode switch cancellation and `OnClosing` waiting.
- Password prompt cancel/wrong retry and busy action gating: cancel leaves no temp and no second prompt; wrong password re-prompts once with the inline error; conflicting actions stay disabled while prompting/extracting; test encrypted retry/cancel and busy enablement.

---

### Task 1: Core entry extraction helper and report delegation

**Files:**
- Create: `src/XivBackup.Core/BackupArchiveExtractor.cs`
- Modify: `src/XivBackup.App/MainForm.History.cs` (replace `ExtractReportToTempAsync`/`ExtractReportToTemp` bodies with delegation)
- Create: `tests/XivBackup.Tests/BackupExtractionTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs` (register new tests)

**Interfaces:**
- Consumes: `BackupArchiveReader.OpenAsync(string path, string? password, CancellationToken token) -> Task<BackupArchive>`, `BackupArchive.FindEntry(string) -> ZipArchiveEntry?`, `BackupFormat.ModsHtmlEntry`, `BackupFormat.ReportEntry`.
- Produces:
  - `public static class BackupArchiveExtractor` (namespace `XivBackup.Core`)
  - `public const string MissingManifestMessage = "This backup does not include a Mod manifest (manifest/mods.html). Create a backup with Mod manifest selected to view it.";`
  - `public const string MissingReportMessage = "This backup has no manifest/backup-report.txt.";`
  - `public static string ManifestTempPath(string archivePath)`
  - `public static string ReportTempPath(string archivePath)`
  - `public static async Task<string> ExtractEntryToTempAsync(string archivePath, string entryName, string? password, string destinationPath, string missingMessage, CancellationToken token)`
  - `public static Task<string> ExtractManifestHtmlToTempAsync(string archivePath, string? password, CancellationToken token)`
  - `public static Task<string> ExtractReportToTempAsync(string archivePath, string? password, CancellationToken token)`
  - `internal static Action<string>? TempFileCreatedForTests { get; set; }` (invoked with temp path immediately after creating the temp stream, before copying; tests reset to null in `finally`)

- [ ] **Step 1: Write the failing Core extraction tests**

Create `BackupExtractionTests.cs` with:

```csharp
public static async Task ManifestExtractionWritesHtmlPathAndReplacesSafely()
// plain zip + TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>one</html>")
// extract -> path == BackupArchiveExtractor.ManifestTempPath(zip), ends ".html",
// content == "<html>one</html>"; overwrite destination with "stale", extract again ->
// content restored and no "*.tmp" remains; cleanup extracted temp folder.
// Also assert ManifestTempPath(@"C:\x\bad:name?.zip") ends with "mods.html" and contains
// no invalid filename chars after the root "XivBackup\manifests\" segment.

public static async Task ManifestExtractionEncryptedNeedsCorrectPassword()
// encrypted zip with manifest/mods.html; null password -> BackupPasswordRequiredException,
// wrong password -> BackupPasswordException("Incorrect password, or the encrypted header is damaged."),
// correct password -> content matches; no destination/tmp file exists for failed attempts.

public static async Task ManifestExtractionMissingEntryAndCorruptArchiveFailCleanly()
// valid zip without mods.html -> InvalidDataException with exact MissingManifestMessage,
// no destination/tmp; non-zip file "not a zip" -> InvalidDataException, no destination/tmp.

public static async Task ManifestExtractionCancellationAndFailureCleanup()
// pre-canceled token -> OperationCanceledException, no destination/tmp;
// set TempFileCreatedForTests = _ => cts.Cancel() on a valid zip -> OperationCanceledException,
// no destination and no "*.tmp" in destination directory;
// target destination path is an existing directory -> IOException (or InvalidDataException)
// from File.Move, no "*.tmp" remains in parent; reset hook in finally.
```

Register all four tests in `tests/XivBackup.Tests/Program.cs`; place the new registrations near the report-extraction tests.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet build XivBackup.slnx -c Release`
Expected: FAIL because `BackupArchiveExtractor`/its members do not exist.

- [ ] **Step 3: Implement `BackupArchiveExtractor`**

Implement the exact signatures above in `src/XivBackup.Core/BackupArchiveExtractor.cs`:

- `ManifestTempPath`: derive stem from `Path.GetFileNameWithoutExtension(archivePath)`, replace `Path.GetInvalidFileNameChars()` with `_` using ordinal comparison, trim whitespace and trailing `.`/spaces, fall back to `"backup"` when empty; return `Path.Combine(Path.GetTempPath(), "XivBackup", "manifests", stem, "mods.html")`.
- `ReportTempPath`: same sanitized stem and return `Path.Combine(Path.GetTempPath(), "XivBackup", "reports", stem + "-backup-report.txt")`.
- `ExtractEntryToTempAsync`:
  1. `token.ThrowIfCancellationRequested()`, normalize destination with `Path.GetFullPath`, remember whether its directory existed, create the directory.
  2. Open with `await BackupArchiveReader.OpenAsync(archivePath, password, token)` (must stay outside the entry-read catch so password exceptions propagate unchanged).
  3. Find exact entry name; if null throw `new InvalidDataException(missingMessage)`.
  4. Create unique temp path `.<Guid N invariant>.tmp` in the destination directory; create the file and invoke `TempFileCreatedForTests?.Invoke(tempPath)`.
  5. Copy entry stream to temp asynchronously with token, flush, check token, `File.Move(temp, destinationPath, overwrite: true)`.
  6. In a catch around entry open/copy for `IOException`, `InvalidDataException`, `InvalidOperationException`, `NotSupportedException` (never wrapping `OperationCanceledException` or password exceptions), throw `new InvalidDataException($"Cannot read {entryName}: {ex.Message}", ex)` after cleanup.
  7. In `finally`, delete the temp file if present (`BackupArchiveReader.TryDelete`); if the destination directory did not exist and is now empty, delete it ignoring `IOException`/`UnauthorizedAccessException`.
- `ExtractManifestHtmlToTempAsync` calls `ExtractEntryToTempAsync(archivePath, BackupFormat.ModsHtmlEntry, password, ManifestTempPath(archivePath), MissingManifestMessage, token)`.
- `ExtractReportToTempAsync` calls it with `BackupFormat.ReportEntry`, `ReportTempPath(archivePath)`, `MissingReportMessage`.

- [ ] **Step 4: Delegate report extraction in `MainForm.History.cs`**

Replace `ExtractReportToTempAsync` body with:

```csharp
internal static Task<string> ExtractReportToTempAsync(string zipPath, string? password, CancellationToken token) =>
    BackupArchiveExtractor.ExtractReportToTempAsync(zipPath, password, token);
```

Replace sync `ExtractReportToTemp` body with:

```csharp
internal static string ExtractReportToTemp(string zipPath) =>
    BackupArchiveExtractor.ExtractReportToTempAsync(zipPath, null, CancellationToken.None).GetAwaiter().GetResult();
```

Keep both existing signatures unchanged.

- [ ] **Step 5: Run build and all tests**

Run:
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
```
Expected: build 0 warnings/errors; all tests pass including existing `Extract report to temp writes report text`, `Encrypted report extraction uses password`, and the four new extraction tests.

- [ ] **Step 6: Commit**

```powershell
git add src/XivBackup.Core/BackupArchiveExtractor.cs src/XivBackup.App/MainForm.History.cs tests/XivBackup.Tests/BackupExtractionTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Add shared backup entry extraction helper"
```

---

### Task 2: Recent backups toolbar button, layout and action state

**Files:**
- Modify: `src/XivBackup.App/MainForm.History.cs` (toolbar field/columns/presentation, `manifestBusy`, `UpdateHistoryActions`)
- Modify: `src/XivBackup.App/MainForm.Updates.cs` (`RefreshUpdateActions` busy gating and history refresh)
- Modify: `src/XivBackup.App/MainForm.cs` (action guards for `manifestBusy`)
- Create: `tests/XivBackup.Tests/ViewManifestUiTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `ThemeButton`, `ToolTip tips`, `HistoryOperationSlot historySlot`, `BackupHistoryList backupList`, `RefreshUpdateActions`.
- Produces:
  - `MainForm` private field `readonly ThemeButton viewManifest` (`Text = "View manifest"`, `Dock = Fill`, `Margin = new(0, 2, 4, 2)`)
  - `MainForm` private field `bool manifestBusy`
  - Toolbar column widths in order: `62, 106, 116, 76, 66, 64, Percent100, 64, 56, 96, 112` with `viewManifest` at column 2 (between Open report and Decrypt); tab indices Verify=0, Open report=1, View manifest=2, Decrypt=3, Reveal=4, Delete=5, Clean up now=6 (kept after keep-last controls; use `TabIndex` values preserving visual order)
  - `viewManifest` text `View manifest`, accessible name `View manifest for selected backup`, tooltip `Open manifest/mods.html from the selected backup in your browser`, default (non-primary) styling.

- [ ] **Step 1: Write failing toolbar/state tests**

Create `ViewManifestUiTests.cs` (helper for `BackupHistoryEntry` rows with `BackupReportStatus.Ok`, `BackupChecksumState.Sha256`, optional `encrypted` flag, and a real temp file path) with:

```csharp
public static Task ViewManifestButtonConfiguredAndFitsAtZoomAndMinimumSize()
// For both themes Light/Dark and zoom 80,90,100,125,150 (skip larger zooms when primary
// screen cannot fit the scaled minimum size, matching existing tests):
// construct MainForm, set form.Size = form.MinimumSize, create handle, layout/DoEvents;
// reflect viewManifest; assert Text/AccessibleName/tooltip/Tag != "primary";
// parent toolbar cell == (2,0); TabIndex ordering Verify < Open report < View manifest < Decrypt;
// assert button width >= TextRenderer.MeasureText(Text, Font).Width + UiDrawing.Scale(button, 8)
// and height > 0; assert every toolbar button (verify/openReport/viewManifest/decrypt/reveal/
// delete/cleanUpBackups) fits its text + pad and has Right <= toolbar.Width.

public static Task ViewManifestEnablementFollowsSelectionAndBusyState()
// Initially disabled. Set backupList rows to one row, invoke UpdateHistoryActions -> enabled.
// Set active field to a Task.FromResult(BackupResult), invoke RefreshUpdateActions -> disabled;
// clear active -> enabled. Set installFlow=true, RefreshUpdateActions -> disabled; clear ->
// enabled. Set closing=true, UpdateHistoryActions -> disabled; clear -> enabled.
// Set manifestBusy=true, UpdateHistoryActions -> viewManifest, openReport, refreshBackups,
// verifyBackup, decryptBackup, revealBackup, deleteBackup, cleanUpBackups, run, compareRestore
// all disabled; clear manifestBusy, UpdateHistoryActions -> viewManifest enabled and
// run/compareRestore enabled again.
```

Register both in `Program.cs`.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet build XivBackup.slnx -c Release`
Expected: compile/test fail because `viewManifest`/behavior is missing.

- [ ] **Step 3: Implement toolbar and enablement**

In `MainForm.History.cs`:

- Add the `viewManifest` field and `bool manifestBusy;`.
- Change `toolbar` to `Grid(11, 1)` with the 11 column widths above. Bind font `UiFontRole.BodyStrong`, set accessible name/tooltip, add to `(2, 0)`, shift Decrypt/Reveal/Delete/Keep last label/keep field/backups label/Clean up now to columns 3–10.
- Assign explicit `TabIndex` in visual order for the toolbar buttons and keep-last input; keep labels non-tab-stop.
- In `UpdateHistoryActions` compute:

```csharp
bool selected = backupList.SelectedRow is not null;
bool backupActive = active is not null;
bool opActive = historySlot.IsActive;
bool manifestActive = manifestBusy;
bool scanning = opActive && !verifyingBackup && !historyBusy && !manifestBusy;
bool canModify = selected && !opActive && !backupActive;
verifyBackup.Enabled = canModify && !manifestActive;
decryptBackup.Enabled = canModify && backupList.SelectedRow?.Entry.Encrypted == true && !manifestActive;
deleteBackup.Enabled = canModify && !manifestActive;
openReport.Enabled = selected && !historyBusy && !scanning && !manifestActive;
revealBackup.Enabled = selected && !historyBusy && !scanning && !manifestActive;
refreshBackups.Enabled = !manifestActive;
viewManifest.Enabled = selected && !historyBusy && !scanning && !opActive && !backupActive &&
    !installFlow && !closing && !manifestActive;
```

Keep cleanup eligibility unchanged except require `!manifestActive`; keep existing `UpdateHistoryActions` early-null guard for `verifyBackup`.

- In `MainForm.Updates.cs` `RefreshUpdateActions`: add `UpdateHistoryActions()` at the end; include `!manifestBusy` in `run.Enabled`, `compareRestore.Enabled`, and the non-install-update condition of `updateAction.Enabled` (updateAction remains enabled while `installFlow` for cancel). In `StartUpdate`, block starting a new install when `manifestBusy` (`install && (active is not null || manifestBusy)`).
- In `MainForm.cs` add `|| manifestBusy` guards to `RunBackup` and `ShowCompareRestoreDialog`.

- [ ] **Step 4: Run tests to verify they pass**

Run:
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
```
Expected: all tests pass; if any button width fails at a zoom, adjust the fixed column widths within the new total budget (preserve full labels) and re-run.

- [ ] **Step 5: Commit**

```powershell
git add src/XivBackup.App/MainForm.History.cs src/XivBackup.App/MainForm.Updates.cs src/XivBackup.App/MainForm.cs tests/XivBackup.Tests/ViewManifestUiTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Add View manifest toolbar button and action state"
```

---

### Task 3: Open manifest flow, encryption retry and lifecycle

**Files:**
- Modify: `src/XivBackup.App/MainForm.History.cs` (click handler, manifest flow, `manifestWork`, busy transitions)
- Modify: `src/XivBackup.App/MainForm.cs` (`OnClosing` waits for manifest work)
- Modify: `tests/XivBackup.Tests/ViewManifestUiTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `BackupArchiveExtractor.ExtractManifestHtmlToTempAsync`, `BackupArchiveExtractor.MissingManifestMessage`, `PromptArchivePassword`, `OpenPath`, `BackupPasswordRequiredException`, `BackupPasswordException`, `BackupEncryptedDataException`, `HistoryOperationSlot`.
- Produces:
  - `MainForm` private field `Task? manifestWork`
  - `internal Task<bool> StartSelectedManifestAsync(Func<string, string, string, string?, string?>? promptPassword = null, Action<string>? openPath = null, Action<string, string>? showError = null, Func<string, string?, CancellationToken, Task<string>>? extract = null)`
  - `viewManifest.Click` wired to `await StartSelectedManifestAsync()`
  - `OpenSelectedManifestAsync` private async implementation returning `true` only when the selected manifest was extracted and passed to the opener.

- [ ] **Step 1: Write failing flow tests**

Add to `ViewManifestUiTests.cs` and register in `Program.cs`:

```csharp
public static Task SelectedBackupWithoutManifestShowsMessageAndDoesNotOpen()
// temp zip without manifest/mods.html; select row; call StartSelectedManifestAsync with
// fake prompt/open/error; assert result false, opener not called, error title
// "Cannot view manifest", message == BackupArchiveExtractor.MissingManifestMessage,
// status label text == message and statusKind == "Failed", no temp mods.html for stem,
// manifestBusy false/historySlot inactive afterward.

public static Task EncryptedManifestPromptsRetriesWrongPasswordAndOpensHtml()
// encrypted zip with manifest/mods.html content "<html>encrypted</html>";
// row Entry.Encrypted=true; fake prompt returns "wrong-pass" then "correct-pass" and
// records errors; fake open captures path; inside first prompt assert conflicting actions
// (viewManifest, openReport, refreshBackups, verifyBackup, decryptBackup, revealBackup,
// deleteBackup, cleanUpBackups, run, compareRestore) are disabled;
// await flow -> true, prompt called twice, errors[0] null and errors[1] ==
// "Incorrect password, or the encrypted header is damaged.", open path ==
// BackupArchiveExtractor.ManifestTempPath(zip), File.ReadAllText(path) contains
// "<html>encrypted</html>", error reporter not called, status/log text does not contain
// "wrong-pass" or "correct-pass", no "*.tmp" beside extracted file; cleanup temp folder.

public static Task EncryptedManifestPromptCancelAndModeSwitchSuppressOpen()
// encrypted zip row; fake prompt returns null -> result false, no open/error, no temp file,
// prompt called once.
// Second form/zip: inside prompt call form.ShowActivityLog() then return "correct-pass"
// (this cancels historySlot) -> result false, no open/error, no temp file.

public static Task MissingOrCorruptManifestBackupShowsFriendlyError()
// missing selected file -> false, error "The backup file no longer exists.", status Failed.
// existing file "not a zip" -> false, opener not called, error title "Cannot view manifest",
// message starts "Cannot open archive:", status Failed; no temp file.

public static Task ClosingCancelsInFlightManifestAndWaitsForCleanup()
// create handle; selected row; fake extract signals started then awaits
// Task.Delay(Timeout.Infinite, token); start flow via StartSelectedManifestAsync, wait
// started; invoke private OnClosing with FormClosingEventArgs(UserClosing, false) on the
// form; assert Cancel==true and manifestWork is not null/allowClose false until cancellation
// completes; pump until allowClose true and task result false; opener not called.
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet build XivBackup.slnx -c Release`
Expected: FAIL because the flow methods/click wiring are missing.

- [ ] **Step 3: Implement the manifest flow**

In `MainForm.History.cs`:

- Add `Task? manifestWork;`.
- In `InitializeHistoryPanel` wire `viewManifest.Click += async (_, _) => await StartSelectedManifestAsync();`.
- Implement `StartSelectedManifestAsync` returning `Task.FromResult(false)` when `manifestWork is not null`, otherwise call `OpenSelectedManifestAsync(...)`, set `manifestWork = task`, start a fire-and-forget tracker that awaits task (swallowing exceptions to avoid unobserved faults) and clears `manifestWork` when it is still the same task; return the task.
- Implement `OpenSelectedManifestAsync` with these exact behaviors:
  - Guard `active is not null || installFlow || closing || manifestBusy || historySlot.IsActive` or no selected row -> return false.
  - Capture path/file name/encrypted flag from `backupList.SelectedRow`.
  - Resolve defaults: prompt -> `PromptArchivePassword`, open -> `OpenPath`, showError -> `MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning)`, extract -> `Task.Run(() => BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(path, password, token), token)`.
  - Missing file: `SetStatus("Failed", "The backup file no longer exists.")`, call `showError("Cannot view manifest", "The backup file no longer exists.")`, refresh history if handle created and not disposing, return false.
  - Set `manifestBusy = true`, call `UpdateHistoryActions()` and `RefreshUpdateActions()`, then `var (epoch, source) = historySlot.Begin(); var token = source.Token;` inside try/finally.
  - Loop: check `token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing` before prompting/extracting; if encrypted (or after `BackupPasswordRequiredException`, set `encrypted = true`) prompt title `View encrypted manifest`, message `Enter the password to view the mod manifest for {fileName}.`, accept text `View manifest`, inline `passwordError`; null -> return false; recheck token/epoch; extract; recheck token/epoch/disposed before `open(extracted)` and return true.
  - Catch `BackupPasswordRequiredException` -> set `passwordError`, `encrypted = true`, continue; catch `BackupPasswordException when (encrypted)` -> set `passwordError`, continue; catch `OperationCanceledException` -> return false; catch `InvalidDataException`, `BackupEncryptedDataException`, `IOException`, `UnauthorizedAccessException`, `NotSupportedException`, `InvalidOperationException`, `ArgumentException` -> if canceled/stale/disposed return false, else `SetStatus("Failed", ex.Message)`, `showError("Cannot view manifest", ex.Message)`, return false.
  - Finally dispose/complete the history slot, set `manifestBusy = false`, and when not disposed update `UpdateHistoryActions()`/`RefreshUpdateActions()`.

- [ ] **Step 4: Update close flow**

In `MainForm.cs` `OnClosing`:

- Return only when `allowClose || (active is null && updateWork is null && manifestWork is null)`.
- When confirming/closing set `closing = true`, cancel `cancellation`/`updateCancellation`; if `manifestWork is not null` call `historySlot.Cancel()`; await `active`, `updateWork`, and `manifestWork` with individual empty catches before `allowClose = true; BeginInvoke(Close);`.
- Call `UpdateHistoryActions()`/`RefreshUpdateActions()` after setting `closing = true` when appropriate so buttons disable immediately.

- [ ] **Step 5: Run build and all tests**

Run:
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
```
Expected: 0 warnings/errors; all tests pass including new flow tests and all existing tests.

- [ ] **Step 6: Commit**

```powershell
git add src/XivBackup.App/MainForm.History.cs src/XivBackup.App/MainForm.cs tests/XivBackup.Tests/ViewManifestUiTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Open selected backup manifest with password retry"
```

---

### Task 4: UI smoke scenario and documentation

**Files:**
- Modify: `tests/XivBackup.UiSmoke/Program.cs` (new `manifest` scenario)
- Modify: `AGENTS.md` (scenario list/description)
- Modify: `docs/development.md` (helper, action, tests/smoke scenario)
- Modify: `docs/ui-smoke-checklist.md` (View manifest manual checklist)
- Modify: `README.md`
- Modify: `docs/user-guide.md`

**Interfaces:**
- Consumes: existing `VerifiedZipWriter`, `CreateEncryptedBackup`, `MainForm.ShowRecentBackups`, `BackupFormat.ModsHtmlEntry`.
- Produces: smoke scenario `manifest`; user/developer docs for **Recent backups → select backup → View manifest**.

- [ ] **Step 1: Add the `manifest` UI smoke scenario**

In `tests/XivBackup.UiSmoke/Program.cs`:

- Add `manifest` to the valid-scenario check and chooser item list.
- Add a helper that writes temporary synthetic backups with `VerifiedZipWriter` (using `SyntheticReport` callback):
  - `FFXIV-Backup-2026-12-30_120000.zip`: plain, includes `manifest/mods.html` with a small valid `<html>...` document.
  - `FFXIV-Backup-2026-12-29_120000.zip`: encrypted (password `xivbackup-smoke-pass`) including `manifest/mods.html`; extend `CreateEncryptedBackup` with optional `bool includeManifest = false` so existing `history`/`encrypted` scenarios stay unchanged.
  - `FFXIV-Backup-2026-12-28_120000.zip`: plain without `manifest/mods.html`.
- For scenario `manifest`: set `config.IncludeJustBackup = false`, create those backups in `config.OutputDir`, and on `Shown` call `form.ShowRecentBackups()` (same pattern as `history`/`encrypted`). Do not launch any browser automatically.

- [ ] **Step 2: Update documentation**

- `AGENTS.md`: add `manifest` to the UI smoke scenario list and one-line description (synthetic plain/encrypted backups with manifest plus one without; opens Recent backups).
- `docs/development.md`: mention `BackupArchiveExtractor`/View manifest under the HTML mod manifest or backup history section; add `manifest` scenario to the smoke scenario list; mention extraction tests and View manifest action in tests.
- `docs/ui-smoke-checklist.md`: add a `## View manifest` section run with `dotnet run --project tests/XivBackup.UiSmoke -- manifest` covering both themes, minimum size, all zoom presets, selection enablement, encrypted wrong-password retry/cancel, missing manifest message, corrupt backup error, temp cleanup, tab order/accessible names/tooltips, reduced-motion/hover/press/focus states and browser launch only when manually clicked.
- `README.md`: update Create a backup step 3 and/or Using the app Recent backups bullet to say select a backup in **Recent backups** and choose **View manifest** to open `manifest/mods.html` in the browser; encrypted backups prompt for the password.
- `docs/user-guide.md`: update Reading the result / Recent backups and manual restore instructions to mention **View manifest** for the selected backup, encrypted prompt/retry, missing-manifest message and temp extraction; keep `RESTORE.md` unchanged.

- [ ] **Step 3: Build and run tests**

Run:
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
```
Expected: 0 warnings/errors; all tests pass. Verify smoke project builds with the solution.

- [ ] **Step 4: Manual smoke check where practical**

Run `dotnet run --project tests/XivBackup.UiSmoke -- manifest`, inspect **Recent backups** toolbar in both themes/minimum size, select each synthetic row, check **View manifest** enablement, tab/accessible states, missing-manifest message and encrypted password prompt; confirm no browser opens until the button is clicked.

- [ ] **Step 5: Commit**

```powershell
git add tests/XivBackup.UiSmoke/Program.cs AGENTS.md docs/development.md docs/ui-smoke-checklist.md README.md docs/user-guide.md
git commit -m "Document View manifest action and add smoke scenario"
```
