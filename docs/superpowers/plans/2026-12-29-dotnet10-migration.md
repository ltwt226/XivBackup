# XivBackup .NET 10 Migration Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Deliver a small, console-free .NET 10 WinForms executable with backup and settings parity with the PowerShell app.

**Architecture:** Keep the backup engine in a platform-independent core library and the Windows UI in a separate WinForms executable. Use the existing PowerShell engine as a fixture-based compatibility reference until acceptance.

**Tech Stack:** C#, .NET 10, WinForms, System.Text.Json, System.IO.Compression, SHA-256, dependency-free console test runner.

**Spec:** [Design](../specs/2026-12-29-dotnet10-migration-design.md)

**Status:** Implemented on the `dotnet10-migration` branch. The [Windows smoke checklist](../checklists/dotnet10-ui-smoke.md) records the published-app checks. The parity test generates its reference archive at runtime from synthetic inputs.

## Global Constraints

- Target `net10.0` for core and tests, `net10.0-windows` for the WinForms app.
- Publish a framework-dependent `win-x64` single-file executable; .NET 10 Windows Desktop Runtime is required.
- Preserve the PowerShell implementation and existing backup files throughout migration.
- Use synthetic temporary fixtures for tests. Do not read or modify live mod and backup directories in automated tests.
- Preserve archive schema version 1, raw config bytes, existing config keys, and light/dark preferences.
- Stream large files and verify written ZIP entries before publishing the final filename.

## Review Focus

1. Unicode, brackets, malformed JSON, and ordinal Penumbra folder matching.
2. Legacy config files, missing theme values, and one-off override persistence.
3. Locked optional sources, stale archives, and partial success reporting.
4. Cancellation, output collisions, and verification failures without a final partial ZIP.
5. UI responsiveness, disabled button readability, and startup without a console.

---

### Task 1: Solution, configuration, and fixture harness

**Files**
- Create: `XivBackup.slnx`, `src/XivBackup.Core/XivBackup.Core.csproj`, `src/XivBackup.App/XivBackup.App.csproj`, `tests/XivBackup.Tests/XivBackup.Tests.csproj`
- Create: `src/XivBackup.Core/BackupConfig.cs`, `src/XivBackup.Core/ConfigStore.cs`, `src/XivBackup.Core/LaunchOptions.cs`, `tests/XivBackup.Tests/Program.cs`, `tests/XivBackup.Tests/ConfigTests.cs`, `tests/XivBackup.Tests/TempDirectory.cs`

**Interfaces**
- `BackupConfig` has the existing path and boolean properties plus `Theme` (`Light` or `Dark`).
- `ConfigStore.Load(string dataDir): BackupConfig` and `ConfigStore.Save(string dataDir, BackupConfig config): void` read and write `config.json`.
- `LaunchOptions.Parse(string[] args, string baseDir): LaunchOptions` resolves the optional data directory.
- `TempDirectory : IDisposable` exposes `Path` and removes its own fixture directory on disposal.
- `Program` registers each test explicitly as a named `Func<Task>` (synchronous tests use `Task.CompletedTask`). Provide `Assert.Equal`, `Assert.True`, and `Assert.ThrowsAsync` helpers. Report the executed count and fail if no tests run.

- [x] Create the solution and three projects with the target frameworks above. Set app `OutputType=WinExe` and `UseWindowsForms=true`; reference core from app and tests. Create the runner shell and assertion helpers before registering tests.
- [x] Write `ConfigTests.LegacyConfigDefaultsToLight`, `InvalidThemeDefaultsToLight`, and `RoundTripPreservesThemeAndPaths` using temporary JSON files. Assert existing paths and flags survive, and no override path is serialized.
- [x] Run `dotnet run --project tests/XivBackup.Tests` and confirm the tests fail until `ConfigStore` exists.
- [x] Implement config defaults and JSON serialization. Default missing/invalid themes to Light. Resolve default output and log paths under the supplied data directory and retain explicit paths.
- [x] Finish runner exception reporting, cleanup, and nonzero failure exit code. Run the tests and confirm all three config cases execute and pass. Register new cases in `Program.cs` in each later task.
- [x] Commit the solution, projects, config, and tests.

### Task 2: Penumbra and mod inventory

**Files**
- Create: `src/XivBackup.Core/PenumbraReader.cs`, `src/XivBackup.Core/ModInventory.cs`, `src/XivBackup.Core/Models.cs`
- Create: `tests/XivBackup.Tests/InventoryTests.cs`

**Interfaces**
- `PenumbraReader.Read(string xivLauncherDir, Action<string> warn): PenumbraState` returns raw file mappings and explicit collection entries keyed by ordinal folder name.
- `ModInventory.Scan(string modsDir, PenumbraState state, Action<string> warn): Inventory` returns mods, orphans, folder count, and warning count.
- `ModEntry` contains FolderName, Name, Author, Version, Description, Website, Collections, Status, Warning. Collection entries contain Collection, Enabled, Priority.

- [x] Write `InventoryTests.UnicodeFoldersAndOrphans` with bracketed Unicode names and two collections; assert exact folder keys, priorities, and one orphan.
- [x] Write `InvalidMetadataIsAnEntryWarning` for missing, empty, malformed, array, and null metadata; assert each folder remains listed.
- [x] Run the test runner and confirm the new tests fail.
- [x] Implement the readers using one-level mod enumeration, ordinal collection matching, and recursive raw Penumbra file discovery. Skip non-JSON files larger than 50 MiB with a warning.
- [x] Run the test runner and confirm all tests pass. Commit the inventory and tests.

### Task 3: Manifest and report compatibility

**Files**
- Create: `src/XivBackup.Core/ManifestRenderer.cs`, `src/XivBackup.Core/ReportRenderer.cs`, `tests/XivBackup.Tests/RenderingTests.cs`
- Create: `tests/Fixtures/New-ParityFixture.ps1` to generate baseline outputs from synthetic PowerShell fixtures at test time.

**Interfaces**
- `ManifestRenderer.Markdown(Inventory inventory, DateTime generatedAt, bool includeOrphans): string`
- `ManifestRenderer.Json(Inventory inventory, DateTime generatedAt, bool includeOrphans): string`
- `ReportRenderer.Render(BackupReport report): string` and `ReportRenderer.RestoreGuide(): string`

- [x] Write `New-ParityFixture.ps1 -Root <temporary-directory>` to create synthetic mods, collections, Dalamud config, and a JustBackup archive under that root. Write `fixture-config.json` with all paths under the root. Dot-source `Backup-Core.ps1`, call `Invoke-XivBackup` with that config and injected empty running-process names, and write the resulting ZIP path to `baseline-archive.txt`. Fail if no ZIP is produced. Never use live defaults.
- [x] Run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/Fixtures/New-ParityFixture.ps1 -Root <temporary-directory>`. Capture the resulting ZIP as the reference. Normalize only line endings, timestamps, temporary path prefixes, and explicitly variable report fields.
- [x] Assert camelCase root JSON properties and PascalCase nested mod/collection properties, with arrays for zero, one, and many entries. Compare Markdown and `RESTORE.md` as well as JSON.
- [x] Write tests asserting schemaVersion 1, nested arrays for zero/one/many collections, escaped Markdown cells, and orphan inclusion both on and off.
- [x] Assert that a generated time of January 2, 2026 at 03:04:05 serializes as the exact string `2026-01-02 03:04:05` under a non-default culture. Format `generatedAt` with invariant culture and `yyyy-MM-dd HH:mm:ss` rather than the default JSON DateTime serializer.
- [x] Run `dotnet run --project tests/XivBackup.Tests` and confirm the rendering tests fail.
- [x] Implement rendering with the existing JSON property names and Markdown headings/columns. Preserve report counts, warning details, and the restore guide.
- [x] Run the test runner and compare the baseline fixtures. Commit renderers and tests.

### Task 4: Discovery and preflight

**Files**
- Create: `src/XivBackup.Core/JustBackupFinder.cs`, `src/XivBackup.Core/Preflight.cs`, `src/XivBackup.Core/RunLog.cs`
- Create: `src/XivBackup.Core/IPreflightProbe.cs`, `src/XivBackup.Core/WindowsPreflightProbe.cs`, `tests/XivBackup.Tests/DiscoveryTests.cs`

**Interfaces**
- `JustBackupFinder.Find(BackupConfig config, string? overrideFile, DateTime now, Action<string> warn): JustBackupInfo?`
- `IPreflightProbe` exposes `DirectoryExists(string): bool`, `CreateDirectory(string): void`, `CanWriteDirectory(string): bool`, `AvailableBytes(string): long?`, and `RunningProcessNames(): IReadOnlyList<string>`. The Windows implementation uses the real filesystem and process list. The write probe removes its temporary file in `finally`.
- `Preflight.Check(BackupConfig config, JustBackupInfo? archive, IPreflightProbe probe): PreflightResult`
- `RunLog` writes timestamped entries and exposes warning/error lists and the log path.

- [x] Write tests for newest archive selection, configured fallback, missing override, and an archive older than 14 days. Assert explicit overrides do not change saved settings.
- [x] Write tests with a fake `IPreflightProbe` for missing required folders, unwritable output, insufficient space, unknown free space, and running game warnings.
- [x] Test a missing but creatable output directory, a directory creation failure, and an existing unwritable directory. Assert creation happens before the write probe and disk-space check, and failures prevent ZIP creation.
- [x] Run the test runner and confirm discovery/preflight tests fail.
- [x] Implement discovery, shared-read SHA-256, preflight checks, and UTF-8 logs. Create missing output directories before probing writability and free space. Treat creation/write failures as fatal and unknown free space as a warning. Use the Windows probe in production.
- [x] Run the test runner and commit the passing task.

### Task 5: Streaming verified backup

**Files**
- Create: `src/XivBackup.Core/VerifiedZipWriter.cs`, `src/XivBackup.Core/ArchiveModels.cs`, `src/XivBackup.Core/BackupService.cs`, `tests/XivBackup.Tests/BackupTests.cs`

**Interfaces**
- `ArchiveItem` carries entry name, source path or text bytes, required flag, and compression choice. `ArchiveWriteSummary` contains written entry names and skipped-source warnings. `ZipWriteResult` contains the committed path and summary.
- `VerifiedZipWriter.WriteAsync(string finalPath, IReadOnlyList<ArchiveItem> items, Func<ArchiveWriteSummary, string> reportFactory, CancellationToken cancellationToken): Task<ZipWriteResult>` writes `manifest/backup-report.txt` last using the summary.
- Inject `IArchiveSource.OpenRead(ArchiveItem): Stream` and `IZipVerifier.VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token): Task` into the writer for failure tests. Production implementations use files and ZIP readback.
- `BackupService.RunAsync(BackupConfig config, string? overrideFile, IProgress<BackupProgress>? progress, CancellationToken cancellationToken): Task<BackupResult>`
- `BackupResult` contains Status (Success, Warnings, Failed), ExitCode (0, 1, 2), ZipPath, LogPath, SummaryMessage, warning/error counts, and duration.

- [x] Write an end-to-end fixture test covering every component and compare ZIP entry names, raw bytes, JSON, and report contents with the baseline.
- [x] Write tests for an optional source failing to open, a required source failing to open, an optional stream failing after its entry starts, no usable payload, a filename collision, cancellation during streaming, and injected verification failure. Assert no partial final ZIP or leftover temporary file.
- [x] Assert the report factory sees only completed entries and skipped-source warnings. Verify actual Penumbra, Dalamud, and JustBackup counts in the final report.
- [x] Run the test runner and confirm the new tests fail.
- [x] Implement streaming writes and per-entry length/SHA-256 verification. Open each source before creating its entry. Skip optional open failures with a warning; abort on any failure after entry creation. Append the report from completed entries, then verify it too.
- [x] Use a unique temporary file in the output directory. Move without overwriting; on a destination collision retry with a numeric suffix. Delete the temporary file in `finally` on failure or cancellation.
- [x] Implement orchestration and progress reporting. Require at least one usable payload before adding the report; propagate cancellation after cleanup.
- [x] Run all tests and commit the archive writer, service, and tests.

### Task 6: WinForms interface

**Files**
- Create: `src/XivBackup.App/Program.cs`, `src/XivBackup.App/MainForm.cs`, `src/XivBackup.App/ThemePalette.cs`, `src/XivBackup.App/ThemeButton.cs`
- Create: `src/XivBackup.App/ThemeApplier.cs`, `docs/superpowers/checklists/dotnet10-ui-smoke.md`

**Interfaces**
- `MainForm(BackupConfig config, BackupService service, string dataDir)` owns the UI and invokes the backup service and static `ConfigStore`.
- `ThemePalette.For(string theme)` provides the current light/dark colors. `ThemeApplier.Apply(Control root, ThemePalette palette)` styles controls.
- `Program` accepts optional `--data-dir <path>` and uses a named session-local mutex for single-instance launch.

- [x] Add tests for argument parsing and theme normalization. Run the test runner and confirm new tests fail.
- [x] Implement startup, config loading, and single-instance notice. Use the executable directory by default and honor `--data-dir`.
- [x] Build the responsive header, locations, contents, action buttons, status, and activity log. Wire folder/file dialogs and Open Output/Log.
- [x] Implement theme switching with immediate persistence, readable disabled buttons, and supported Windows title-bar styling. Preserve unsaved path edits when changing themes.
- [x] Wire asynchronous backup, progress, cancellation, and close confirmation. Await cleanup before closing.
- [x] Build with `dotnet build XivBackup.slnx`; run the test runner. Complete the Windows smoke checklist for both themes, resizing, restart persistence, duplicate launch, and cancellation. Commit the UI and checklist.

### Task 7: Publish and validate the migration

**Files**
- Create: `src/XivBackup.App/Properties/PublishProfiles/WinX64.pubxml`
- Modify: `README.md`, `.gitignore`
- Create: `tests/XivBackup.Tests/ParityTests.cs`

**Interfaces**
- Set the app assembly name to `XivBackup`. The publish profile produces a framework-dependent `XivBackup.exe` for `win-x64`.
- Parity tests compare synthetic PowerShell and .NET archive contents, ignoring run timestamps and ZIP container metadata.

- [x] Write `ParityTests` to invoke `New-ParityFixture.ps1` in a fresh temporary directory on Windows, load `fixture-config.json`, and run the .NET service against the same inputs with separate output/log paths. Compare entry sets, raw bytes, JSON property casing and array shapes, Markdown, restore guide, and normalized report fields. Register the test and confirm a deliberate mismatch fails.
- [x] Add the publish profile with `SelfContained=false` and `PublishSingleFile=true`. Ignore build outputs and document SDK build, publish, and launch commands.
- [x] Document that published builds default to `AppContext.BaseDirectory`. Show `XivBackup.exe --data-dir "C:\Dev\XivBackup"` to reuse the existing config and explain copying `config.json` beside the executable for a separate portable install. Explicit paths in config remain unchanged.
- [x] Run `dotnet build XivBackup.slnx`, `dotnet run --project tests/XivBackup.Tests`, and the existing PowerShell tests.
- [x] Run `dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64`. Launch the published executable with a temporary `--data-dir` and verify no console, settings persistence, and a usable fixture backup.
- [x] Review the acceptance checklist and document any remaining differences. Commit the publish profile, parity tests, and documentation. Keep the legacy implementation available.
