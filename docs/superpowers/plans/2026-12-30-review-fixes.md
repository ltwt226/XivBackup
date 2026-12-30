# Review Fixes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix all nine findings from the XivBackup review at commit `267142a`.

**Architecture:** Keep parsing/formatting and cancellation rules in `XivBackup.Core`, keep WinForms presentation and log-path display in `XivBackup.App`, and extend the existing console test runner with regression tests. The test project targets `net10.0-windows` and references the app so palette and control accessibility can be tested directly.

**Tech Stack:** .NET 10, WinForms, `System.Text.Json`, `System.Security.Cryptography`, existing console test runner.

**Spec:** `docs/superpowers/specs/2026-12-30-review-fixes.md`

## Global Constraints

- Do not change the public backup layout, manifest schema, update API endpoints, or installer asset name.
- Keep `Theme: "System"` behavior and all existing passing tests intact.
- No production code without a failing test first, except configuration/documentation-only changes (workflow YAML and plan checklists).
- Commit after each task on branch `fix/review-findings`.

## Review Focus

- Locale calendars/decimal separators in every filename and report field, not only `ManifestRenderer`.
- Null or blank paths coming from hand-edited config files or cleared UI fields, especially relative-path resolution.
- Cancellation and unexpected failures during scanning or ZIP verification must still leave an accessible log.
- Update downloads must fail closed when digest metadata is missing, malformed, or does not match.
- Accessible progress state and non-text contrast must work in both themes.

---

### Task 1: Culture-invariant report, log, and ZIP naming

**Files:**
- Modify: `src/XivBackup.Core/BackupService.cs`, `src/XivBackup.Core/RunLog.cs`, `src/XivBackup.Core/ReportRenderer.cs`
- Test: `tests/XivBackup.Tests/RenderingTests.cs`, `tests/XivBackup.Tests/BackupTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `ReportRenderer.Render` uses invariant `Generated`/`Duration`/`Modified`/`Age` text; `RunLog` filenames and timestamp lines use invariant date/time; `BackupService` ZIP filenames use invariant `yyyy-MM-dd_HHmmss`.

- [ ] **Step 1: Add failing culture tests**
  - Add `RenderingTests.ReportFormattingIsCultureIndependent` using `BackupReport` for `2026-01-02 03:04:05`, duration `1.234`, under `th-TH` and `de-DE`, asserting `"Generated: 2026-01-02 03:04:05"`, `"Duration (before final zip verification): 1.23s"`, and no `"2569"`.
  - Add `BackupTests.ZipAndLogNamesAreCultureIndependent` running a minimal `BackupService` under `th-TH` and asserting the ZIP filename and log filename start with the Gregorian `yyyy-MM-dd` prefix and that the first log line starts with `[YYYY-` using the Gregorian year.
  - Register both tests in `tests/XivBackup.Tests/Program.cs`.
- [ ] **Step 2: Run tests and confirm RED** (`dotnet run --project tests/XivBackup.Tests -c Release`; new tests fail with Buddhist/format mismatches).
- [ ] **Step 3: Implement invariant formatting**
  - Use `CultureInfo.InvariantCulture` in `BackupService` ZIP name, `RunLog` path and line timestamp, and all formatted fields in `ReportRenderer` (including `LastWriteTime` and `AgeDays`).
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Use invariant culture for report, log and ZIP names`.

### Task 2: Config path normalization and invalid `--data-dir` handling

**Files:**
- Modify: `src/XivBackup.Core/ConfigStore.cs`, `src/XivBackup.Core/LaunchOptions.cs`, `src/XivBackup.Core/JustBackupFinder.cs`, `src/XivBackup.Core/BackupService.cs`
- Test: `tests/XivBackup.Tests/ConfigTests.cs`, `tests/XivBackup.Tests/DiscoveryTests.cs`, `tests/XivBackup.Tests/BackupTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `ConfigStore.Load` defaults every null/whitespace path; `LaunchOptions.Parse` converts invalid path resolution into `ArgumentException` with the usage message; `JustBackupFinder.Find` ignores blank candidate dirs and does not read `JustBackup.json` when `XIVLauncherDir` is blank; `BackupService` does not resolve `dalamudConfig.json` relative when `XIVLauncherDir` is blank.

- [ ] **Step 1: Add failing tests**
  - `ConfigTests.NullAndBlankPathsUseDefaults`: for JSON with null values and JSON with blank strings, assert all five path properties equal `BackupConfig.Defaults(temp.Path)` values.
  - `ConfigTests.InvalidDataDirIsUsageError`: assert `LaunchOptions.Parse(["--data-dir", "C:\\bad:dir"], temp.Path)` throws `ArgumentException`.
  - `DiscoveryTests.BlankLauncherSkipsRelativeJustBackupSettings`: in a temporary current directory containing `pluginConfigs/JustBackup.json` pointing to a temp archive, with `XIVLauncherDir = ""`, assert `JustBackupFinder.Find` returns null; restore the current directory in `finally`.
  - `BackupTests.BlankLauncherDoesNotReadRelativeDalamudConfig`: in a temporary current directory containing `dalamudConfig.json`, with `XIVLauncherDir = ""` and only `IncludeDalamud` selected, assert `BackupService.RunAsync` returns `ExitCode == 2` and `ZipPath == null`; restore the current directory in `finally`.
  - Register the new tests in `Program.cs`.
- [ ] **Step 2: Run tests and confirm RED.**
- [ ] **Step 3: Implement**
  - `ConfigStore.Load`: restore null/whitespace `ModsDir`, `XIVLauncherDir`, `JustBackupDir`, `OutputDir`, `LogDir` from `defaults`.
  - `LaunchOptions.Parse`: wrap path resolution in try/catch for `ArgumentException`, `NotSupportedException`, `IOException` and throw `ArgumentException("Usage: XivBackup.exe [--data-dir <path>]", ex)`.
  - `JustBackupFinder.Find`: build candidate dirs only from non-blank values; read `JustBackup.json` only when `XIVLauncherDir` is non-blank; filter blank dirs before `Directory.Exists`.
  - `BackupService.RunAsync`: guard the `Path.Combine(config.XIVLauncherDir, "dalamudConfig.json")` path with `!string.IsNullOrWhiteSpace(config.XIVLauncherDir)` (preflight already warns when missing).
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Normalize config paths and reject invalid data dirs`.

### Task 3: Backup cancellation log path and exception coverage

**Files:**
- Modify: `src/XivBackup.Core/BackupService.cs`, `src/XivBackup.App/MainForm.cs`
- Test: `tests/XivBackup.Tests/BackupTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `public sealed class BackupCanceledException : OperationCanceledException { public string? LogPath { get; } }`; `BackupService.RunAsync` throws it on cancellation and catches `InvalidDataException`, `NotSupportedException`, `SecurityException` as normal failed results; `MainForm.RunBackup` reads `LogPath` on cancellation so `Open Log` is enabled when the log exists.

- [ ] **Step 1: Add failing tests**
  - `BackupTests.CanceledRunCarriesLogPath`: cancel a token before calling `BackupService.RunAsync`; assert a `BackupCanceledException` is thrown with an existing `LogPath` whose content contains `"Backup canceled."`.
  - `BackupTests.InvalidDataFailureReturnsResultAndLog`: use `VerifiedZipWriter` with a verifier throwing `InvalidDataException("archive broke")`; assert `RunAsync` returns `Status == "Failed"`, `ExitCode == 2`, non-null `LogPath`, and the log contains `"archive broke"`.
  - Register both tests in `Program.cs`.
- [ ] **Step 2: Run tests and confirm RED.**
- [ ] **Step 3: Implement**
  - Add `BackupCanceledException` in `BackupService.cs`; wrap `OperationCanceledException` in the catch block after logging `"Backup canceled."`.
  - Broaden the catch filter at `BackupService.cs` to include `InvalidDataException`, `NotSupportedException`, `System.Security.SecurityException`.
  - In `MainForm.RunBackup`, add `catch (BackupCanceledException ex) { lastLog = ex.LogPath ?? ""; SetStatus("Warnings", "Backup canceled."); }` before the existing `OperationCanceledException` catch.
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Preserve log path on canceled or invalid backups`.

### Task 4: Cancellation-aware Penumbra and mod scanning

**Files:**
- Modify: `src/XivBackup.Core/PenumbraReader.cs`, `src/XivBackup.Core/ModInventory.cs`, `src/XivBackup.Core/BackupService.cs`
- Test: `tests/XivBackup.Tests/InventoryTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `PenumbraReader.Read(string xivLauncherDir, Action<string> warn, CancellationToken cancellationToken = default)` and `ModInventory.Scan(string modsDir, PenumbraState state, Action<string> warn, CancellationToken cancellationToken = default)`; both throw `OperationCanceledException` when the token is canceled; `BackupService` passes its token to both.

- [ ] **Step 1: Add a failing test**
  - `InventoryTests.ScansHonorCancellation`: with a canceled token, assert `PenumbraReader.Read(temp.Path, _ => { }, cts.Token)` and `ModInventory.Scan(temp.Path, new PenumbraState(), _ => { }, cts.Token)` both throw `OperationCanceledException`.
  - Register the test in `Program.cs`.
- [ ] **Step 2: Run tests and confirm RED** (build fails until signatures exist).
- [ ] **Step 3: Implement**
  - Add optional token parameters; call `cancellationToken.ThrowIfCancellationRequested()` at start and per directory/file/collection iteration.
  - Pass `cancellationToken` at the `PenumbraReader.Read` and `ModInventory.Scan` calls in `BackupService`.
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Honor cancellation while scanning Penumbra and mod metadata`.

### Task 5: HTML escaping in the Markdown manifest

**Files:**
- Modify: `src/XivBackup.Core/ManifestRenderer.cs`
- Test: `tests/XivBackup.Tests/RenderingTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `ManifestRenderer.Cell` HTML-encodes `&`, `<`, `>` before converting newlines to `<br>` and escaping `|`/backtick.

- [ ] **Step 1: Add a failing test**
  - `RenderingTests.ManifestHtmlIsEscaped`: use metadata containing `<b>Name</b> & Co`, URL `https://x/?a=1&b=2`, collection `<i>Default</i>`, orphan `<script>x</script>` and newline `C\r\nD`; assert Markdown contains `&lt;b&gt;Name&lt;/b&gt; &amp; Co`, `https://x/?a=1&amp;b=2`, `&lt;i&gt;Default&lt;/i&gt;`, `C<br>D`, and no raw `<b>`, `<i>`, or `<script>`.
  - Register the test in `Program.cs`.
- [ ] **Step 2: Run tests and confirm RED.**
- [ ] **Step 3: Implement** the ordered replacements in `Cell`.
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Escape HTML in Markdown manifest cells`.

### Task 6: Verify installer downloads with GitHub asset SHA-256 digest

**Files:**
- Modify: `src/XivBackup.Core/UpdateChecker.cs`, `tests/XivBackup.UiSmoke/Program.cs`
- Test: `tests/XivBackup.Tests/UpdateCheckerTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `UpdateRelease(Version Version, Uri ReleaseUrl, Uri? InstallerUrl, string? InstallerSha256 = null)`; `CheckAsync` returns installer URL only when the asset has a valid `sha256:<64 hex>` digest (normalized lowercase); `DownloadInstallerAsync` requires a digest, hashes streamed bytes, and throws `InvalidDataException` on mismatch before moving the file.

- [ ] **Step 1: Add/update failing tests**
  - Update `UpdateCheckerTests.Release` with a valid `digest`; assert parsed normalized lowercase digest in a new `InstallerDigestIsParsedAndNormalized` test (use uppercase hex input).
  - Add `MissingOrMalformedDigestOffersReleaseOnly`: omitted digest, null digest, `md5:...`, and `sha256:xyz` assets yield `InstallerUrl == null` but a non-null release page.
  - Add `DownloadRejectsDigestMismatch`: release created with the hash of different bytes causes `InvalidDataException` and leaves no files in the target directory.
  - Add `DownloadWithoutDigestIsRejected`: `DownloadRelease() with { InstallerSha256 = null }` throws `InvalidOperationException` without HTTP download.
  - Update `DownloadRelease` helper to supply the SHA-256 of `[1,2,3]` for existing download tests; register new tests in `Program.cs`.
  - Update `ScenarioHandler` in `tests/XivBackup.UiSmoke/Program.cs` to include the SHA-256 digest of the bytes it serves.
- [ ] **Step 2: Run tests and confirm RED.**
- [ ] **Step 3: Implement** digest parsing, fail-closed installer eligibility, streaming `IncrementalHash` calculation and comparison in `DownloadInstallerAsync`.
- [ ] **Step 4: Run full test runner and confirm GREEN** (also build `XivBackup.slnx` for UiSmoke).
- [ ] **Step 5: Commit** `Require and verify installer SHA-256 digest in updater`.

### Task 7: Presentation accessibility — contrast and accessible progress

**Files:**
- Modify: `src/XivBackup.App/ThemePalette.cs`, `src/XivBackup.App/ThemeProgressBar.cs`, `src/XivBackup.App/MainForm.cs`, `src/XivBackup.App/MainForm.Updates.cs`, `src/XivBackup.App/XivBackup.App.csproj`
- Test: `tests/XivBackup.Tests/XivBackup.Tests.csproj`, `tests/XivBackup.Tests/Program.cs`, create `tests/XivBackup.Tests/AppPresentationTests.cs`

**Interfaces:**
- Produces: `ThemePalette.For` has `BorderStrong` contrast ≥3:1 vs Surface and Input in both themes; `ThemeProgressBar` exposes a `ProgressBar` accessible object with `Value` `"0%"`, `"42%"`, `"In progress"`, `"100%"` and `MainForm` sets accessible names for both progress bars plus `AutomationLiveSetting.Polite` on the status label.

- [ ] **Step 1: Prepare test project and add failing tests**
  - Change `tests/XivBackup.Tests/XivBackup.Tests.csproj` to `net10.0-windows`, `<UseWindowsForms>true</UseWindowsForms>`, add a ProjectReference to `src/XivBackup.App/XivBackup.App.csproj`; add `<InternalsVisibleTo Include="XivBackup.Tests" />` to `XivBackup.App.csproj`; mark `tests/XivBackup.Tests/Program.cs` `Main` with `[STAThread]`.
  - Add `AppPresentationTests.PaletteInputBordersMeetContrast` (WCAG relative-luminance helper; assert BorderStrong vs Surface and Input ≥3.0 for Light/Dark).
  - Add `AppPresentationTests.ProgressBarExposesAccessibleValue`: create `ThemeProgressBar { AccessibleName = "Backup progress" }`, assert accessibility `Name`, `Role == ProgressBar`, and `Value` for idle, 0.42 fraction, indeterminate running, and complete.
  - Register both tests in `Program.cs`.
- [ ] **Step 2: Run tests and confirm RED.**
- [ ] **Step 3: Implement**
  - Update `ThemePalette` `BorderStrong` values to passing contrast (`#757D9E` light, `#6B7395` dark or other measured ≥3:1 values).
  - Override `CreateAccessibilityInstance` in `ThemeProgressBar` with a `ControlAccessibleObject` exposing role, value, and invariant-formatted percent text; keep per-control accessible names in `MainForm` (`"Backup progress"`, `"Update download progress"`).
  - Set `status.LiveSetting = AutomationLiveSetting.Polite` (add `using System.Windows.Forms.Automation;`).
- [ ] **Step 4: Run full test runner and confirm GREEN.**
- [ ] **Step 5: Commit** `Improve input contrast and exposed progress accessibility`.

### Task 8: Documentation, report note, and workflow action pinning

**Files:**
- Modify: `src/XivBackup.Core/ReportRenderer.cs`, `tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt`, `docs/superpowers/plans/2026-12-30-windows-theme-default.md`, `.github/workflows/ci.yml`, `.github/workflows/installer.yml`

**Interfaces:**
- Produces: report note without hard-coded `logs\`; completed theme plan checkboxes; workflow actions pinned to commit SHAs.

- [ ] **Step 1: Update expected report fixture first and confirm RED** (`Note: Post-write .zip payload verification results are recorded in the run log.`).
- [ ] **Step 2: Update `ReportRenderer` note and confirm GREEN.**
- [ ] **Step 3: Mark the completed windows-theme plan checkboxes.**
- [ ] **Step 4: Pin workflow actions**
  - `actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7`
  - `actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6`
  - `actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7`
  - `actions/download-artifact@9000827ccba6bdab643e8b6fd33ac0654aef8333 # v8`
  in `ci.yml` and `installer.yml`.
- [ ] **Step 5: Run build and full test runner; commit** `Update report wording and pin workflow actions`.

## Closing verification

- Run `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`; expect 0 warnings/errors and all tests passing.
- Record that interactive UI checklist items requiring visual desktop inspection remain unchecked if not performed.
