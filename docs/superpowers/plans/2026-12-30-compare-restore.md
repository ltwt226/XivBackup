# Compare Backup and Guided Restore Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Compare any existing XivBackup ZIP with the current mods/Penumbra state and restore Penumbra and Dalamud configuration through a themed confirmation dialog with preflight guards, a safety snapshot, and rollback.

**Architecture:** `XivBackup.Core` gains a UI-free path mapper, mod-manifest reader/comparer (`BackupComparer`) and restore service (`RestoreService`) that verify the open `BackupArchive`, snapshot affected launcher files under the data directory, stage writes and roll back on failure/cancel. `XivBackup.App` adds a pure diff/result formatter, a password-retry open helper, a modal `CompareRestoreDialog`, and a **Compare / Restore** button in the main action row. Docs, `RESTORE.md`, expected fixture and a synthetic UI smoke scenario are updated.

**Tech Stack:** C# .NET 10 (`XivBackup.Core` net10.0, `XivBackup.App` net10.0-windows WinForms), `System.Text.Json`, `System.IO.Compression`, built-in SHA-256, existing custom WinForms controls/themes/DPI/zoom.

**Spec:** `docs/superpowers/specs/2026-12-30-compare-restore-design.md`

## Global Constraints

- Never test against real user files or locations: no `C:\FFXIV Mods`, `%APPDATA%\XIVLauncher`, `%LOCALAPPDATA%\JustBackup`, Documents/My Games, real repo `config.json`, or environment-derived paths. Every test/smoke scenario uses `TempDirectory` / `Directory.CreateTempSubdirectory` and explicitly points `ModsDir`, `XIVLauncherDir`, `JustBackupDir`, `OutputDir`, `LogDir`, data dir and snapshot dir into that temp folder.
- Register every new test in `tests/XivBackup.Tests/Program.cs`; the runner has no filter. Build: `dotnet build XivBackup.slnx -c Release`; test: `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
- Core stays UI-free. Generated folder names, timestamps, JSON and numbers are culture-invariant. Existing fixtures stay unchanged except `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`.
- UI uses existing `ThemePalette`/`ThemeApplier`/`ThemeButton`/`RoundedSurface`/`FieldFrame`/`ThemedLogTextBox`/`UiFonts` roles, `AutoScaleMode.Dpi`, `AutoScaleDimensions = 96 / zoom`, `IZoomFactorProvider` and `UiDrawing.Scale` where custom drawing exists. No palette/font changes, no redesign.
- Restore scope only: `penumbra/Penumbra.json` -> `<launcher>\pluginConfigs\Penumbra.json`, `penumbra/Penumbra/<relative>` -> `<launcher>\pluginConfigs\Penumbra\<relative>`, `dalamud/dalamudConfig.json` -> `<launcher>\dalamudConfig.json`. Ignore `manifest/*`, `RESTORE.md`, `justbackup/*`; reject unsafe/duplicate/unsupported `penumbra/` entries. Never modify mods folders or delete extra current launcher files.
- Restore blocks when `ffxiv_dx11` or `XIVLauncher` is running, verifies the archive (Verified or LegacyVerified), snapshots affected current components before any overwrite, stages temp files in destination directories, and rolls back on failure/cancel. Snapshot folder is kept only when at least one target file was changed.
- Password handling reuses `BackupArchiveReader`/`BackupPasswordDialog`; never store/log password or write it to snapshot metadata. Keep UTF-8 no BOM for generated JSON where practical; culture-invariant formats.

## Review Focus

- Existing junction/symlink below `XIVLauncherDir` on a mapped target path (including targeted file) must block restore before snapshot/writes; snapshot traversal must skip reparse points.
- Mid-apply failure or cancellation (locked/read-only target or cancel between moves) must restore overwritten files, delete newly added ones, leave extra files untouched, clean temps, and report rollback success or partial failure with the snapshot path.
- Encrypted backup flow: wrong-password retries with inline error, cancel is side-effect free, invalid wrapper/corrupt payload fails non-retryably without prompting, and the open decrypted temp archive is disposed when re-comparing or closing the dialog.
- Archives with traversal/duplicate/unsupported restore entries or missing/malformed `manifest/mods.json`: Compare still handles safely (diff when manifest valid, restore disabled with clear warning), and no file is written outside the target.
- Sparse/ambiguous metadata must not produce false rename pairs; missing current mods/launcher folders produce warnings and empty current state without crashes; restore with all files unchanged makes no snapshot and reports nothing to do.

---

### Task 1: Restore path mapping and backup comparison core

**Files:**
- Create: `src/XivBackup.Core/RestorePaths.cs`
- Create: `src/XivBackup.Core/BackupCompare.cs`
- Create: `tests/XivBackup.Tests/TestBackups.cs` (shared synthetic archive fixture helper)
- Create: `tests/XivBackup.Tests/CompareTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public enum RestoreComponent { Penumbra, Dalamud }`
  - `public sealed record RestoreSourceFile(string EntryName, string TargetRelativePath, RestoreComponent Component)`
  - `public sealed record RestoreScope(IReadOnlyList<RestoreSourceFile> Files, IReadOnlyList<string> Errors)` with `int PenumbraFileCount`, `bool IncludesDalamud`, `bool IsRestorable => Errors.Count == 0 && Files.Count > 0`
  - `public static class RestorePathMapper`:
    - `RestoreScope Map(IEnumerable<string> entryNames)` — validates and maps as above; `TargetRelativePath` uses `/` (`pluginConfigs/Penumbra.json`, `pluginConfigs/Penumbra/...`, `dalamudConfig.json`); rejects empty/`.`/`..`/`\`/`:`/rooted/empty path segments, duplicate target paths case-insensitively, and any `penumbra/` entry not matching the two penumbra patterns; ignores other top-level entries; sorts files ordinal by `EntryName` or target.
    - `string ResolveTarget(string xivLauncherDir, string targetRelativePath)` — combines under full launcher path; throws `InvalidOperationException` if result escapes launcher root.
    - `IReadOnlyList<string> ValidateTargetTree(string xivLauncherDir, RestoreScope scope)` — walks existing path components below the launcher directory for each target; returns error strings naming any `FileAttributes.ReparsePoint` component or inspection IO failure.
  - `public enum ModManifestState { Available, Missing, Invalid }`
  - `public sealed record MetadataChange(string Field, string Before, string After)`
  - `public enum CollectionChangeKind { Added, Removed, Updated }`
  - `public sealed record CollectionChange(string Collection, CollectionChangeKind Kind, bool? BeforeEnabled, bool? AfterEnabled, int? BeforePriority, int? AfterPriority)`
  - `public sealed record ModChange(string FolderName, IReadOnlyList<MetadataChange> Metadata, IReadOnlyList<CollectionChange> Collections)`
  - `public sealed record ModRename(string OldFolderName, string NewFolderName, bool Possible, ModEntry Backup, ModEntry Current, IReadOnlyList<MetadataChange> Metadata, IReadOnlyList<CollectionChange> Collections)`
  - `public sealed record BackupComparison(ModManifestState ManifestState, IReadOnlyList<string> Warnings, IReadOnlyList<ModEntry> Added, IReadOnlyList<ModEntry> Removed, IReadOnlyList<ModRename> Renamed, IReadOnlyList<ModChange> Changed, RestoreScope Scope)` with `bool RestoreAvailable => Scope.IsRestorable`
  - `public static class BackupModManifest { bool TryParse(string json, out IReadOnlyList<ModEntry> mods, out string error) }`
  - `public static class BackupComparer { Task<BackupComparison> CompareAsync(BackupArchive archive, string? modsDir, string? xivLauncherDir, CancellationToken token) }`
  - Test helper `TestBackups.WriteAsync(string path, params ArchiveItem[] items)` and `TestBackups.WriteEncryptedAsync(string path, string password, params ArchiveItem[] items)` using `VerifiedZipWriter { EncryptionIterationsOverride = 1000 }` with a synthetic report body (synthetic data only).

- [ ] **Step 1: Write failing CompareTests** covering:
  - `MappingMapsPenumbraAndDalamudAndRejectsUnsafeOrDuplicateEntries`: valid mapping for `penumbra/Penumbra.json`, `penumbra/Penumbra/collections/a.json`, `dalamud/dalamudConfig.json`; ignores `manifest/mods.json`, `RESTORE.md`, `justbackup/x.zip`; errors for `penumbra/notes.txt`, `penumbra/Penumbra/../escape.json`, `penumbra/Penumbra//x.json`, `penumbra/Penumbra/a\\b.json`, duplicate target differing by case; `ResolveTarget` escaping throws.
  - `ManifestParserReadsRenderedInventoryAndRejectsInvalid`: `ManifestRenderer.Json` output round-trips mods/collections; invalid JSON, non-object root, wrong `schemaVersion`, missing/empty `FolderName`, duplicate folder, bad collection Enabled/Priority return false with clear error.
  - `CompareReportsAddedRemovedMetadataAndCollectionChanges`: build backup `manifest/mods.json`, current temp mods with `meta.json` and collection JSONs; assert Added/Removed lists, Changed metadata fields in fixed order Name/Author/Version/Description/Website, collection Added/Removed/Updated (Enabled and Priority before/after), warnings empty, restore scope counts.
  - `RenamesPairExactThenPossibleAndRejectAmbiguousOrSparse`: exact rename (same Name/Author/Version/Website, different folder, collection change included); possible rename (Version differs, Name/Author/Website same, metadata/collection differences on rename); two candidates on one side stay added/removed; metadata warning/missing meta not paired; Name-only entries with Author/Version/Website all empty not paired.
  - `MissingManifestOrMalformedManifestStillReturnsRestoreScope`: no `manifest/mods.json` -> `ManifestState.Missing`, warning, Added/Removed empty, restore scope still counts Penumbra/Dalamud; malformed JSON/unsupported schema -> `ManifestState.Invalid` warning; `RestoreAvailable` reflects mapping errors.
  - `MappingErrorsKeepModDiffButDisableRestore`: archive with readable `manifest/mods.json` plus `penumbra/notes.txt` -> diff still present, `RestoreAvailable == false`, `Scope.Errors` names entry.
  - `MissingCurrentFoldersWarnAndCompareAgainstEmpty`: missing current mods dir -> all backup mods removed + warning; missing launcher dir -> warning + backup collections removed for common mods; existing `PenumbraReader` warnings propagated.
  - `CompareHonorsCancellationAndOpensEncryptedArchive`: canceled token throws; encrypted test archive opened with password via `BackupArchiveReader.OpenAsync` compares successfully; wrong/missing password throw through reader (assert reader exceptions; existing tests cover details).

- [ ] **Step 2: Run Release build/tests and confirm new tests fail** (missing types).

- [ ] **Step 3: Implement `RestorePaths.cs`, `BackupCompare.cs` and `TestBackups.cs`.**
  - Mapping/path validation rules exactly as above; use `Path.GetFullPath` root-prefix check on resolved targets; segment validation rejects invalid filename chars/trailing dot-space concerns; target tree walk checks existing components below launcher root (not launcher root itself) using `File.GetAttributes` for reparse points, stopping at first missing component.
  - Manifest parser per spec strictness: `schemaVersion` if present must be number 1; `mods` array; each object requires non-empty `FolderName` string, optional metadata strings default `""`, optional `Status`/`Warning` default `""`, optional `Collections` array whose entries require non-empty `Collection`, bool `Enabled`, integer `Priority`; duplicate folders invalid; ignore unknown fields.
  - Comparer: read manifest entry via `archive.FindEntry("manifest/mods.json")`; missing/invalid set state + warning in `Warnings`; only scan current when manifest available: if `modsDir` missing/whitespace or `!Directory.Exists` warn and use empty mods; if launcher missing/whitespace/`!Directory.Exists` warn and use empty `PenumbraState`, else `PenumbraReader.Read` with warning callback and token; if mods exist `ModInventory.Scan` with same warnings/token. Diff with Ordinal dictionaries, metadata comparison fixed field order, collection diff Added/Removed/Updated sorted ordinal, rename pairing exactly per spec eligibility/requirements (metadata warning empty, Name non-empty; exact all four equal + at least one of Author/Version/Website non-empty; loose Name/Author/Website equal + at least one of Author/Website non-empty; unique bucket only; exact first then loose on remaining). Compute metadata/collection changes for renames too. Always compute `RestorePathMapper.Map(archive.EntryNames)` and add mapping errors to restore errors; sort lists ordinal.
- [ ] **Step 4: Run tests to confirm all pass** (build Release, run runner).
- [ ] **Step 5: Commit** `git add src/XivBackup.Core/RestorePaths.cs src/XivBackup.Core/BackupCompare.cs tests/XivBackup.Tests/TestBackups.cs tests/XivBackup.Tests/CompareTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add backup comparison and restore path mapping"`

---

### Task 2: Restore service — preflight, verification, snapshot, plan and apply

**Files:**
- Create: `src/XivBackup.Core/RestoreService.cs`
- Create: `tests/XivBackup.Tests/RestoreTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `RestorePathMapper`, `RestoreScope`, `BackupVerifier`, `BackupArchive`, `IPreflightProbe`, `TestBackups`.
- Produces:
  - `public enum RestoreOutcome { Success, Failed, Canceled }`
  - `public sealed record RestoreProgress(string Message)`
  - `public sealed record RestorePreflightResult(bool CanRestore, string? FatalReason, IReadOnlyList<string> Warnings)`
  - `public sealed record RestoreResult(RestoreOutcome Outcome, int FilesAdded, int FilesOverwritten, int FilesUnchanged, string? SnapshotPath, bool RollbackAttempted, bool RollbackSucceeded, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, string Summary)`
  - `public sealed class RestoreService`:
    - `RestoreService(IPreflightProbe? probe = null)`
    - `RestorePreflightResult CheckPreflight(BackupArchive archive, string? xivLauncherDir, string? dataDir)`
    - `Task<RestoreResult> RestoreAsync(BackupArchive archive, string backupPath, string? xivLauncherDir, string? dataDir, IProgress<RestoreProgress>? progress, CancellationToken cancellationToken)`
    - `internal Action<string>? BeforeApplyFile { get; set; }`, `internal Action<string>? BeforeRollbackFile { get; set; }` and `internal DateTime? SnapshotTimestampOverride { get; set; }` test seams (hooks invoked with target path before applying/rollback step; exceptions participate in normal failure/rollback handling; timestamp override pins snapshot folder/manifest time).
  - Snapshot folder: `<dataDir>\snapshots\restore-<yyyy-MM-dd_HHmmss>` (collision suffix `-1`, `-2`, ...), copies affected current components with relative layout (`pluginConfigs/Penumbra.json`, `pluginConfigs/Penumbra/...`, `dalamudConfig.json`), skips reparse-point files/dirs; `snapshot.json` UTF-8 no BOM indented with `{ schemaVersion: 1, createdAt: "yyyy-MM-dd HH:mm:ss", sourceBackup, targetXIVLauncherDir, files: [{ path, length, sha256 }] }` sorted ordinal by path, SHA-256 lower-case hex, not listing itself.

- [ ] **Step 1: Write failing RestoreTests** covering:
  - `RestoreOverwritesAddsOnlyAndPreservesExtraFiles`: backup has Penumbra.json, collections/a.json, collections/new.json, dalamudConfig.json; current has old Penumbra.json, old a.json, extra Penumbra/stray.txt; result Success, counts added/overwritten/unchanged, restored files equal backup, stray preserved, snapshot folder contains old Penumbra.json/a.json/stray.txt/dalamud and `snapshot.json` with expected schema/hashes/createdAt/sourceBackup/target paths; no `.tmp` files.
  - `RestoreSkipsUnchangedAndReportsNothingToDo`: targets already identical -> Success, 0 added/overwritten, unchanged count, `SnapshotPath == null`, no snapshot folder created for that run; no writes.
  - `RestorePreflightRejectsInvalidRequestsAndRunningProcesses`: missing/blank launcher, no restorable entries, mapping errors, fake probe `CanWriteDirectory=false`, blocked snapshot root (file named `snapshots`), reparse target (create directory junction via `cmd.exe /c mklink /J` under temp launcher; if creation not permitted throw explicit test failure? use temp only), running `ffxiv_dx11`, running `XIVLauncher` (case-insensitive fake probe) -> `CanRestore=false` with clear fatal reason and `RestoreAsync` returns Failed without creating snapshot/changing targets.
  - `RestoreVerificationFailureBlocksBeforeSnapshotOrWrites`: archive with checksum manifest mismatch results Failed with verification problem, target unchanged, no snapshot.
  - `RestoreAcceptsLegacyVerifiedArchiveAndEncryptedArchive`: legacy ZIP without checksums accepting CRC passes; encrypted archive opened with correct password restores (wrong password fails at open with `BackupPasswordException`; existing reader tests cover API).
  - `SnapshotManifestIsCultureInvariantAndUsesRelativePaths`: run under non-invariant culture (`de-DE` or `ar-SA`), restore, assert folder name regex `^restore-\d{4}-\d{2}-\d{2}_\d{6}(-\d+)?$`, `createdAt` invariant format, paths use `/`, files sorted, sha256 lower-case 64 hex.
  - `SnapshotCollisionUsesNextSuffix`: set `SnapshotTimestampOverride` to a fixed timestamp, pre-create `snapshots\restore-<that timestamp>`, restore -> snapshot path uses `-1` suffix; restore again -> `-2` suffix; all exist.
  - `RestoreHandlesTargetIoFailureBeforeAndDuringApply`: existing target path is directory at mapped file location -> Failed clear error, no target corruption, no leftover temps; snapshot copy read failure (hold target file open FileShare.None before restore) -> Failed, target intact, no snapshot left (cleanup partial).
  - `RestoreAllChangedFilesAreAddedWhenTargetMissing`: missing `pluginConfigs`/`Penumbra` dirs created; snapshot still created with empty `files` and manifest.

- [ ] **Step 2: Run tests to confirm fail.**

- [ ] **Step 3: Implement `RestoreService.cs` (success path, preflight/snapshot/plan/staging/apply with temp cleanup; rollback hook fields present; on apply failure initially cleanup temps/leave snapshot and return Failed without rollback until Task 3 — rollback/cancel tests live in Task 3).**
  - Preflight details: mapping errors -> fatal; no files -> `This backup contains no Penumbra or Dalamud files to restore.`; blank/missing launcher -> clear fatal; `CanWriteDirectory` exceptions caught; `dataDir` blank or snapshot root creation/writability failure -> fatal; `ValidateTargetTree` errors -> fatal; running process names -> `Close FINAL FANTASY XIV and XIVLauncher before restoring.`; `Warnings` empty unless future needs.
  - `RestoreAsync` catches `OperationCanceledException` when token canceled into Canceled result; expected IO/unauthorized/invalid-data/not-supported/invalid-operation/argument/security exceptions into Failed result with errors; verification uses `new BackupVerifier().VerifyOpenArchiveAsync(archive, token)` and requires `Verified`/`LegacyVerified`; plan classification streams archive entry + target to compare content (length then SHA-256 or byte stream) into Add/Overwrite/Unchanged; errors reading target/archive fail before snapshot; snapshot creation copies only current files of components present in backup skipping reparse points and hashes while copying; `snapshot.json` via `JsonSerializer` anonymous object `WriteIndented=true` with `UTF8Encoding(false)`; staging creates target dirs and unique `.xivbackup-restore-<guid>.tmp` per file copying with token; rechecks running processes before staging; apply moves temps over targets with `File.Move(temp, target, overwrite: true)`; success summary includes counts and snapshot path.

- [ ] **Step 4: Run tests to confirm pass.**
- [ ] **Step 5: Commit** `git add src/XivBackup.Core/RestoreService.cs tests/XivBackup.Tests/RestoreTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add restore preflight snapshot and apply service"`

---

### Task 3: Restore rollback, cancellation and rollback-failure reporting

**Files:**
- Modify: `src/XivBackup.Core/RestoreService.cs`
- Modify: `tests/XivBackup.Tests/RestoreTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: rollback/cancel behavior and result fields per spec (`BeforeApplyFile`/`BeforeRollbackFile` seams; rollback uses `CancellationToken.None`; snapshot kept only when at least one target changed; if failure/cancel occurs before any target change, remove snapshot and set `SnapshotPath=null`; rollback errors collected and set `RollbackSucceeded=false`).

- [ ] **Step 1: Write failing tests:**
  - `MidApplyFailureRollsBackOverwrittenAndNewFiles`: archive adds new file and overwrites existing file plus another overwrite; current has extra file; `BeforeApplyFile` throws IOException on the third changed target after two applied; assert Failed, `RollbackAttempted`, `RollbackSucceeded`, `FilesAdded/FilesOverwritten` reflect plan or attempted? (spec says result counts; define written counts as successfully applied before rollback? Better assert outcome/rollback/errors/snapshot; target bytes equal original, newly added file removed, extra file preserved, no temps, snapshot kept with original files).
  - `RollbackFailureIsReportedWithSnapshotPath`: `BeforeApplyFile` throws on second target and `BeforeRollbackFile` throws IOException on first rollback target; result Failed, `RollbackAttempted=true`, `RollbackSucceeded=false`, `Errors` contains original + rollback failure, `SnapshotPath` non-null and snapshot has original file; target left in partial state (documented).
  - `CancellationBeforeApplyRemovesSnapshotAndTemps`: progress callback cancels token when a `RestoreProgress` message starts with `"Staging"`; result Canceled, target unchanged, `SnapshotPath == null`, snapshot folder removed, no temp files; `RollbackAttempted=false`.
  - `CancellationDuringApplyRollsBack`: `BeforeApplyFile` cancels token on second target (after first applied) -> result Canceled, `RollbackAttempted=true`, `RollbackSucceeded=true`, original files restored/new removed, snapshot kept, `SnapshotPath` non-null, errors empty, summary says canceled/rolled back.
  - `ApplyFailureOnFirstFileRemovesSnapshot`: single target failure before any move -> Failed, no snapshot kept, `RollbackAttempted=false`.
  - `RollbackUsesSnapshotNotCancelledToken`: cancel during apply and assert rollback completes with target original (covered by cancellation test; verify no OperationCanceled escapes).

- [ ] **Step 2: Run tests to confirm fail.**

- [ ] **Step 3: Implement rollback/cancel in `RestoreService.cs`.** Track changed/planned/applied targets and existed-before; on apply exception or cancellation after apply started, roll back applied targets in reverse order using snapshot copy (if existed before; temp+move or overwrite copy) or `File.Delete` for newly added; ignore canceled token; collect rollback errors; cleanup remaining temps; keep snapshot and set `SnapshotPath` whenever at least one target applied; remove snapshot best-effort when none applied; map apply failure to Failed, cancellation to Canceled; summary includes rollback outcome and snapshot path; `BeforeApplyFile`/`BeforeRollbackFile` hooks invoked at each step.

- [ ] **Step 4: Run tests to confirm pass; full runner green.**
- [ ] **Step 5: Commit** `git add src/XivBackup.Core/RestoreService.cs tests/XivBackup.Tests/RestoreTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add restore rollback and cancellation handling"`

---

### Task 4: App-side diff formatting and encrypted archive open helper

**Files:**
- Create: `src/XivBackup.App/CompareTextFormatter.cs`
- Create: `src/XivBackup.App/CompareRestoreFlow.cs`
- Create: `tests/XivBackup.Tests/CompareUiTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `internal static class CompareTextFormatter`:
    - `string FormatComparison(BackupComparison comparison, string backupName)` — deterministic multi-line text with warnings/mapping errors, added/removed/renamed (Possible label), metadata changes (`Field: "before" -> "after"`), collection changes (Added/Removed/Updated with On/Off and Priority), no-difference message, restore contents counts; invariant numbers.
    - `string FormatRestoreResult(RestoreResult result)` — outcome summary, counts, snapshot path, rollback status, errors/warnings.
  - `internal static class CompareRestoreFlow`:
    - `Task<BackupArchive?> OpenArchiveAsync(string path, Func<string, string?, string?> promptPassword, CancellationToken token)` — retries `BackupArchiveReader.OpenAsync` on `BackupPasswordRequiredException` (prompt with null error) and `BackupPasswordException` (prompt with exception message); returns null when prompt returns null; lets `BackupEncryptedDataException`/`InvalidDataException`/IO exceptions propagate; disposes nothing except on failed retries; never passes a password to unencrypted archives beyond ignored password behavior (first attempt null).
    - `string? PromptPassword(ThemePalette palette, UiFonts fonts, double zoomFactor, IWin32Window owner, string fileName, string? error)` maybe keep in dialog instead; only `OpenArchiveAsync` required for tests.

- [ ] **Step 1: Write failing CompareUiTests:**
  - `FormatterShowsAllComparisonSectionsAndEmptyStates`: build `BackupComparison` with Added/Removed/Renamed (exact + possible with metadata/collection changes)/Changed metadata+collection changes/warnings/restore scope -> assert section headers, counts, labels, before/after text, `Possible rename` wording, restore counts; no-difference comparison shows no-difference message; manifest missing warning shown; restore unavailable shows errors.
  - `FormatterShowsRestoreOutcomeAndRollback`: Success with snapshot path/counts; Failed rollback succeeded; Failed rollback failed includes errors and snapshot path; Canceled.
  - `OpenArchiveAsyncPromptsRetriesAndHandlesCancel`: unlock encrypted synthetic archive using `TestBackups.WriteEncryptedAsync` with low iterations; first call prompts once with `error == null`, returns password, opens archive with `IsEncrypted == true`; wrong password then correct: prompts twice with second error `"Incorrect password, or the encrypted header is damaged."`; prompt returns null -> helper returns null; invalid encrypted wrapper throws `BackupEncryptedDataException` with zero prompts; plain archive opens with zero prompts; dispose archive deletes decrypt temp.
- [ ] **Step 2: Run tests confirm fail.**
- [ ] **Step 3: Implement `CompareTextFormatter.cs` and `CompareRestoreFlow.cs`.** Formatting uses invariant culture and stable field order; `OpenArchiveAsync` loop as above (first attempt password `null`, on required/wrong prompt with error, null -> return null, then retry with entered password).
- [ ] **Step 4: Run tests confirm pass.**
- [ ] **Step 5: Commit** `git add src/XivBackup.App/CompareTextFormatter.cs src/XivBackup.App/CompareRestoreFlow.cs tests/XivBackup.Tests/CompareUiTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add compare formatting and password-aware archive open flow"`

---

### Task 5: Compare / Restore dialog and main form entry point

**Files:**
- Create: `src/XivBackup.App/CompareRestoreDialog.cs`
- Modify: `src/XivBackup.App/MainForm.cs`
- Modify: `src/XivBackup.App/MainForm.Updates.cs`
- Modify: `tests/XivBackup.Tests/CompareUiTests.cs`
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs` (layout fit checks include new button)
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `CompareTextFormatter`, `CompareRestoreFlow`, `BackupComparer`, `RestoreService`, `BackupPasswordDialog`, `IZoomFactorProvider`, `UiFonts`, `ThemePalette`, `ThemedLogTextBox`, `FieldFrame` pattern.
- Produces:
  - `internal sealed class CompareRestoreDialog : Form, IZoomFactorProvider`:
    - constructor `(ThemePalette palette, UiFonts fonts, double zoomFactor, string modsDir, string xivLauncherDir, string outputDir, string dataDir, string? initialBackupPath = null, RestoreService? restoreService = null)` (service injection optional for tests).
    - `internal TextBox PathBox`, `internal ThemeButton BrowseButton`, `internal ThemeButton CompareButton`, `internal ThemeButton RestoreButton`, `internal ThemeButton CloseButton`, `internal Label StatusLabel`, `internal ThemedLogTextBox ResultText`, `internal BackupComparison? Comparison`, `internal double ZoomFactor`.
    - Flow: browse ZIP filter/default output dir; Compare opens archive via `CompareRestoreFlow.OpenArchiveAsync` with prompt callback using `BackupPasswordDialog` (Prompt mode, title `Encrypted backup`, message `Enter the password to open <file>.`, accept `Compare`, inline error) off UI thread after prompt; runs `BackupComparer.CompareAsync` off UI thread with current path fields; keeps open archive for restore; renders `CompareTextFormatter.FormatComparison`; enables Restore when `Comparison.RestoreAvailable`; clears/disposes previous archive on re-compare/close; errors shown in status/result + MessageBox, restore disabled; busy/cancel handling with `CancellationTokenSource`, close while busy cancels and closes after operation completes; restore click runs `CheckPreflight` before confirmation, confirmation `MessageBox` Yes/No default No (backup name, target folder, components/counts, overwrite/add-only + other files kept, snapshot root, mods/JustBackup not restored, close game/launcher), then `RestoreAsync` off UI thread with progress updates, appends `FormatRestoreResult` and shows outcome/snapshot clearly; disables repeat restore after completion; preflight failure shows clear warning without confirmation; dispose cancels work and disposes archive.
    - Theming/DPI: `AutoScaleMode.Dpi`, `AutoScaleDimensions = 96 / zoomFactor`, `BackupPasswordDialog` reuse, `ThemeApplier.Apply`, fonts from `UiFonts` roles, existing controls; accessible names on path/results/buttons; status `LiveSetting = Polite`; layout resizable with scrollable result area and fits logical `~640x520` at 150% (metrics chosen by builder within test constraints).
  - `MainForm`: `readonly ThemeButton compareRestore` with `Text = "Compare / Restore"`, `AccessibleName = "Compare and restore from a backup"`, tooltip; actions grid 3 columns (percent, compare width ~168, run 156); secondary styling via default `ThemeButton` tag; `BodyStrong` font; click opens dialog with current `mods`, `launcher`, `output` field values, `dataDir`, `palette`, `fonts`, `ZoomFactor`, initial path = selected Recent backups row path when `recentBackupsMode`; does not save config or refresh history; `RefreshUpdateActions` also sets `compareRestore.Enabled = active is null && !installFlow && !closing`; disabled during backup/update install/close.

- [ ] **Step 1: Write failing UI tests** in `CompareUiTests.cs` / `AppPresentationTests.cs`:
  - `MainFormCompareRestoreButtonConfiguredAndFits`: field exists text/accessibility/tooltip/enabled; `RefreshUpdateActions` disables when active/installFlow simulated via reflection or fields; actions row columns leave space; button width >= text + pad at zoom presets 80/90/100/125/150 and minimum size (similar to `EncryptionLayoutFitsAtZoomAndMinimumSize`, guard screen size like existing test).
  - `CompareRestoreDialogIsThemedScaledAndAccessible`: construct light/dark with `UiFonts(1.5)`, zoom 1.5, synthetic temp paths; `AutoScaleMode.Dpi`, `ZoomFactor==1.5`, colors palette, controls accessible names, `ResultText` readonly log styling, buttons text, Restore disabled initially; `OnShown` focus not required in test.
  - `CompareRestoreDialogCompareAndRestoreUseSyntheticWorkspace`: optional end-to-end at service/flow level if dialog methods accessible without modal dialogs; at minimum test internal `ApplyRestoreResult`/`ShowResult` formatting or run compare via pumping with temp files and fake preflight/restore service? If MessageBox confirmation would block, test helper method or avoid clicking Restore; ensure Compare path + password helper covered. Provide test of `CompareRestoreDialog` disposal with an open archive field via reflection (dispose archive temp cleanup).
  - Update `AppPresentationTests.EncryptionLayoutFitsAtZoomAndMinimumSize` button list / add compareRestore check and ensure existing tests pass.
- [ ] **Step 2: Run tests confirm fail.**
- [ ] **Step 3: Implement `CompareRestoreDialog.cs` and MainForm changes.**
  - Use `ThemedLogTextBox` (`Tag = "log"`, BorderStyle.None, Multiline, ReadOnly, ScrollBars.Vertical, Dock Fill) inside `RoundedSurface`/panel; avoid blocking layout.
  - Prompt password with `BackupPasswordDialog` using dialog palette/fonts/zoom; cancel returns null leaving dialog ready, not error.
  - Restore confirmation wording covers all required facts; `MessageBoxDefaultButton.Button2` with YesNo/Warning.
  - While restoring, `CloseButton` acts as cancel (cancels token and waits for result/rollback); FormClosing cancels and defers close until work completes; dispose always disposes archive and CTS.
  - MainForm actions row layout and update-enable rules.
- [ ] **Step 4: Run tests confirm pass.**
- [ ] **Step 5: Commit** `git add src/XivBackup.App/CompareRestoreDialog.cs src/XivBackup.App/MainForm.cs src/XivBackup.App/MainForm.Updates.cs tests/XivBackup.Tests/CompareUiTests.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add compare and restore dialog entry point"`

---

### Task 6: Docs, RESTORE guide/fixture and UI smoke scenario

**Files:**
- Modify: `src/XivBackup.Core/RestoreGuide.md`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`
- Modify: `docs/user-guide.md`, `docs/development.md`, `README.md`, `docs/ui-smoke-checklist.md`, `docs/backlog.md`, `AGENTS.md`
- Modify: `tests/XivBackup.UiSmoke/Program.cs`
- Modify: `tests/XivBackup.Tests/RenderingTests.cs` only if guide/encryption assertions need updates
- Possibly create: `tests/XivBackup.Tests/GuideTests.cs` or reuse fixture tests

**Interfaces:**
- Consumes: embedded `RestoreGuide.md`, existing UI smoke harness (`MainForm`, `BackupService`, `VerifiedZipWriter`, temporary dir).
- Produces: updated guide and docs; synthetic `restore` smoke scenario (argument accepted, chooser list and usage error updated, temp mods/launcher/collection files + backup ZIP with `manifest/mods.json`, `penumbra/...`, `dalamud/dalamudConfig.json`; form.Shown opens `CompareRestoreDialog` prefilled with the synthetic backup path; all paths inside temp directory; no real paths).

- [ ] **Step 1: Update `RestoreGuide.md` and fixture; add/update guide test if needed.** Add guided restore section (Compare / Restore button, choose ZIP, password if encrypted, review differences, confirmation, close FFXIV/XIVLauncher, Penumbra+Dalamud mapping/overwrite-add-only, mods/JustBackup manual, snapshot location/manual recovery, rollback), renumber sections. Copy exact new guide text to `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`; keep other fixtures untouched. Run tests confirming archive fixture + encryption guide tests pass.
- [ ] **Step 2: Update docs (`docs/user-guide.md`, `docs/development.md`, `README.md`, `docs/ui-smoke-checklist.md`, `docs/backlog.md` item 2 status, `AGENTS.md` scenario list) covering everything in spec documentation section.**
- [ ] **Step 3: Add synthetic `restore` smoke scenario in `tests/XivBackup.UiSmoke/Program.cs`** (safe temp-only paths); update scenario validation/chooser/usage; ensure `dotnet build XivBackup.slnx -c Release` succeeds.
- [ ] **Step 4: Full verification.** Run `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`; confirm all tests pass. Run `dotnet run --project tests/XivBackup.UiSmoke -- restore` briefly? Interactive; instead inspect/launch for manual smoke if practical, otherwise ensure build passes and document manual smoke checklist. Also grep tests for real paths to confirm none (`XIVLauncher` only in synthetic strings/assertions, no default path access).
- [ ] **Step 5: Commit** `git add <files> && git commit -m "document compare restore and add smoke scenario"`

---

## Final whole-branch verification

- `git status` clean except intentional files; branch reviewed for unrelated changes (no backlog items 4-6, no UI redesign).
- Run Release build + complete console test runner; all pass.
- Check generated diff/test artifacts contain no real user path reads/writes; snapshot/manifest temp cleanup verified by tests.
- Finish branch per repo workflow (push/PR/merge as applicable).
