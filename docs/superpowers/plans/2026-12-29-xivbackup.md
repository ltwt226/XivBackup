# XivBackup Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a zero-dependency Windows PowerShell 5.1 backup tool (`XivBackup`) with a responsive WinForms GUI and strict failure diagnostics that bundles an FFXIV mod manifest (with Penumbra collection state), raw Penumbra/Dalamud configs, and the latest JustBackup archive into a single verified dated `.zip`.

**Architecture:** All backup logic lives in `Backup-Core.ps1` (pure PowerShell engine, no UI dependencies, callable directly from CLI with exit codes `0`/`1`/`2`). `XivBackup-UI.ps1` wraps it in a lightweight WinForms window running backups on a background PowerShell Runspace with a `ConcurrentQueue` + `WinForms.Timer` so the UI never freezes. `Run-Backup.bat` launches the UI with `-NoProfile -ExecutionPolicy Bypass -STA` and pauses on startup failure.

**Tech Stack:** Windows PowerShell 5.1, .NET Framework 4.x (`System.IO.Compression`, `System.Web.Script.Serialization.JavaScriptSerializer`, `System.Windows.Forms`), Pester 3.4.0 (built-in) for automated tests.

**Spec:** [2026-12-29-xivbackup-design.md](file:///C:/Dev/XivBackup/docs/superpowers/specs/2026-12-29-xivbackup-design.md)

## Global Constraints
- Target OS: Windows 10/11, PowerShell `5.1` built-in, zero external dependencies (no Python, Node, or SDK installs).
- All `.ps1` source files MUST be saved as pure ASCII or UTF-8 with BOM so PowerShell 5.1 never mis-parses string literals.
- All generated text outputs (`mods.json`, `mods.md`, `backup-report.txt`, `RESTORE.md`, `config.json`, `logs\*.log`) MUST be written as BOM-free UTF-8 (`New-Object System.Text.UTF8Encoding($false)`).
- All filesystem operations MUST use `-LiteralPath` or .NET `[System.IO.*]` methods (347 of 534 live folders contain `[` or `]`).
- All file reads of live/JSON files MUST use explicit UTF-8 (trimming optional U+FEFF) and `FileShare.ReadWrite` where appropriate.
- `ConvertFrom-Json` 2 MB limit MUST be bypassed via `JavaScriptSerializer` with raised `MaxJsonLength` (e.g., `67108864`).
- `ConvertTo-Json` MUST always pass explicit `-Depth 8` and `@(...)` array wrapping where arrays are expected.
- Zip entries MUST use explicit `[System.Text.Encoding]::UTF8`, `CompressionLevel::Optimal` for text/JSON/MD, and `CompressionLevel::NoCompression` for already-compressed `.7z`/`.zip` archives.
- `<out>\<name>.zip.tmp` MUST be created in the **same directory** as `out\` for a true atomic rename, and verified by stream-reading every entry before renaming.
- Default paths: Mods `C:\FFXIV Mods`, XIVLauncher `C:\Users\TheEn\AppData\Roaming\XIVLauncher`, JustBackup search folder `%LOCALAPPDATA%\JustBackup` (also checks `pluginConfigs\JustBackup.json`).
- Running `ffxiv_dx11` / `XIVLauncher` produces a **warning** only (no blocking prompt).
- Exit codes: `0` = success, `1` = completed with warnings, `2` = fatal failure.
- Project folder: `C:\Dev\XivBackup`.

## Review Focus
1. **Mod folder names with `[` `]`, Unicode symbols, and FFXIV PUA glyphs** (confirmed live in 347+ and 54+ folders) must scan, parse, cross-reference, and serialize into `mods.md`, `mods.json`, and `.zip` without wildcard errors or mojibake.
2. **Malformed, empty, non-object (`[]`, `"str"`, `null`), or huge (>2 MB) JSON files** must produce a per-item warning (with exact path + reason) rather than crashing the backup or silently dropping the mod.
3. **Locked config file held open exclusively by another process** must produce a plain-language sharing/permission warning (hinting to close FFXIV/XIVLauncher) and continue with remaining files instead of aborting.
4. **Mid-write/corrupt zip creation** (simulated failure during zip write or verification) must delete `.zip.tmp`, preserve the log file, return exit code `2`, and leave zero corrupt `.zip` files in `out\`.
5. **Pinned vs. latest JustBackup archive & stale archive (>14 days)** must persist the search folder in `config.json` (never pinning one archive file), pick the newest `.7z`/`.zip` on each run, and emit a warning if older than 14 days (or if missing/unreadable).

---

### Task 1: Project Scaffold, Config, Logging & Low-Level Helpers

**Files:**
- Create: `C:\Dev\XivBackup\Backup-Core.ps1` (foundation helpers)
- Create: `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1` (Pester 3.4.0 test suite)
- Create: `C:\Dev\XivBackup\.gitignore` (ignores `out/`, `logs/`, `config.json`)

**Interfaces:**
- Produces in `Backup-Core.ps1`:
  - `Read-Utf8TextShared -LiteralPath <string>` -> `[string]` (reads via `FileStream(..., Open, Read, ReadWrite)`, strips leading U+FEFF if present)
  - `Write-Utf8NoBom -LiteralPath <string> -Content <string>` -> `$null` (creates parent directory if missing, writes BOM-free UTF-8)
  - `ConvertFrom-JsonSafe -Json <string>` -> parsed object via `JavaScriptSerializer` (`MaxJsonLength = 67108864`)
  - `Format-MarkdownCell -Value <string>` -> `[string]` (escapes `|`, backticks, collapses `\r\n`/`\n` to `<br>` or space)
  - `New-RunLogger -LogDirectory <string>` -> `[pscustomobject]` with `.LogPath`, `.Entries`, `.Warnings`, `.Errors`, `.Log($Level, $Message)` (writes `[yyyy-MM-dd HH:mm:ss] [LEVEL] Message` to log file + invokes optional callback scriptblock)
  - `Get-DefaultXivBackupConfig` -> `[hashtable]` (default paths + checkboxes: `ModsDir`, `XIVLauncherDir`, `JustBackupDir`, `OutputDir`, `IncludeMods`, `IncludePenumbra`, `IncludeJustBackup`, `IncludeDalamud`)
  - `Load-XivBackupConfig -LiteralPath <string>` -> `[hashtable]` (merges saved JSON over defaults; falls back with warning if corrupt)
  - `Save-XivBackupConfig -Config <hashtable> -LiteralPath <string>` -> `$null`

- [ ] **Step 1: Initialize git repo and `.gitignore` in `C:\Dev\XivBackup`**
  Run `git init` in `C:\Dev\XivBackup` and create `.gitignore` ignoring `out/`, `logs/`, and `config.json`.
  Verify: `Test-Path C:\Dev\XivBackup\.git` is `True`.

- [ ] **Step 2: Write failing Pester 3.4.0 tests for helpers, config, and logger**
  In `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`, add `Describe "Task 1 - Helpers, Config & Logger"`:
  - `Read-Utf8TextShared` reads a UTF-8 file inside a folder named `[Y] Test` containing `♥`, strips BOM, and succeeds while another `FileStream` holds it open with `FileShare.ReadWrite`.
  - `Write-Utf8NoBom` writes bytes that do NOT start with `0xEF,0xBB,0xBF`.
  - `ConvertFrom-JsonSafe` parses a >2.1 MB JSON string without throwing.
  - `Format-MarkdownCell` escapes `|` and `` ` `` and flattens embedded `\r\n`.
  - `New-RunLogger` creates `logs\xivbackup-*.log`, records `INFO`/`WARN`/`ERROR` counts accurately.
  - `Load-XivBackupConfig` / `Save-XivBackupConfig` round-trips settings without pinning a JustBackup archive file path, and gracefully returns defaults if `config.json` is corrupted.

- [ ] **Step 3: Run tests to verify they fail**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: FAIL (functions not defined).

- [ ] **Step 4: Implement Task 1 functions in `C:\Dev\XivBackup\Backup-Core.ps1`**
  Load `System.Web.Extensions` and `System.IO.Compression` / `System.IO.Compression.FileSystem` via `Add-Type`. Keep file pure ASCII. Use `[System.IO.*]` and `-LiteralPath` everywhere.

- [ ] **Step 5: Run tests to verify they pass**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: all Task 1 tests PASS.

- [ ] **Step 6: Commit Task 1**
  Commit `.gitignore`, `Backup-Core.ps1`, `tests/Backup-Core.Tests.ps1`.

---

### Task 2: Mod Metadata Scanner & Penumbra State Reader

**Files:**
- Modify: `C:\Dev\XivBackup\Backup-Core.ps1`
- Modify: `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`

**Interfaces:**
- Consumes: `Read-Utf8TextShared`, `ConvertFrom-JsonSafe`, `New-RunLogger`
- Produces:
  - `Get-PenumbraState -XIVLauncherDir <string> -Logger <psobject>` -> `[pscustomobject]` with:
    - `.Available` (`[bool]`)
    - `.ConfigFile` (`[string]` or `$null`, path to `Penumbra.json`)
    - `.StateDir` (`[string]` or `$null`, path to `pluginConfigs\Penumbra`)
    - `.Collections` (`[array]` of `{ Id, Name, FileName }`)
    - `.ModEntries` (`[hashtable]` keyed by exact folder name -> list of `{ Collection, Enabled, Priority }`, ordinal case-sensitive or matching Penumbra key)
    - `.RawFiles` (`[array]` of `{ SourcePath, RelativePath }` for zip inclusion, skipping obvious huge temp/cache files if >50 MB non-JSON)
  - `Get-ModInventory -ModsDir <string> -PenumbraState <psobject> -Logger <psobject>` -> `[pscustomobject]` with:
    - `.Mods` (`[array]` of `{ FolderName, Name, Author, Version, Description, Website, Collections, Status, Warning }`)
    - `.Orphans` (`[array]` of `{ FolderName, Collections }` for keys present in Penumbra collections but missing from disk)
    - `.TotalFolders` (`[int]`)
    - `.WarningCount` (`[int]`)

- [ ] **Step 1: Write failing Pester 3.4.0 tests for mod scanning & Penumbra state**
  Test in `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`:
  - Scans strictly 1 level deep (ignores nested mod folders inside a mod folder).
  - Handles folder names with `[` `]` and Unicode glyphs (`[Y♥] Sample Mod`).
  - Parses valid `meta.json` (`Name`, `Author`, `Version`, `Description`, `Website`).
  - Isolates faults: missing `meta.json`, malformed JSON, empty file, and non-object JSON (`["a"]`, `null`) each produce a warning logged + recorded on that mod entry without stopping other mods.
  - Cross-references two Penumbra collections (`Default`, `Alt`) where the same mod is enabled with priority `10` in one and disabled with priority `0` in the other.
  - Reports an orphaned collection entry when a folder key exists in Penumbra's collection JSON but not on disk.

- [ ] **Step 2: Run tests to verify they fail**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: FAIL (`Get-PenumbraState` / `Get-ModInventory` not defined).

- [ ] **Step 3: Implement `Get-PenumbraState` and `Get-ModInventory` in `C:\Dev\XivBackup\Backup-Core.ps1`**
  Use `[System.IO.DirectoryInfo]::GetDirectories()` for 1-level-deep listing. Validate parsed `meta.json` is `[System.Collections.IDictionary]`. Handle `collections\*.json` `Settings` dictionary safely (extract `Enabled` and `Priority`).

- [ ] **Step 4: Run tests to verify they pass**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: all Task 1 + Task 2 tests PASS.

- [ ] **Step 5: Commit Task 2**
  Commit `Backup-Core.ps1`, `tests/Backup-Core.Tests.ps1`.

---

### Task 3: JustBackup Discovery, Pre-Flight Checks & Manifest/Report Rendering

**Files:**
- Modify: `C:\Dev\XivBackup\Backup-Core.ps1`
- Modify: `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`

**Interfaces:**
- Consumes: `Read-Utf8TextShared`, `ConvertFrom-JsonSafe`, `Format-MarkdownCell`, `New-RunLogger`
- Produces:
  - `Find-LatestJustBackupArchive -JustBackupDir <string> -XIVLauncherDir <string> -OverrideFile <string> -StaleDays <int> -Logger <psobject>` -> `[pscustomobject]` (`Found`, `Path`, `FileName`, `SizeBytes`, `LastWriteTime`, `AgeDays`, `IsStale`, `Sha256`, `Warning`)
  - `Invoke-PreflightChecks -Config <hashtable> -OverrideJustBackupFile <string> -JustBackupInfo <pscustomobject> -Logger <psobject>` -> `[pscustomobject]` (`CanProceed`, `FatalReason`, `RunningProcesses`, `Warnings`, `FreeSpaceBytes`)
  - `Format-ModsMarkdown -Inventory <pscustomobject> -GeneratedAt <string>` -> `[string]` (escaped table + Orphans section)
  - `Format-ModsJson -Inventory <pscustomobject> -GeneratedAt <string>` -> `[string]` (`schemaVersion = 1`, `-Depth 8`, BOM-free safe JSON)
  - `Format-BackupReport -Summary <hashtable>` -> `[string]` (counts, duration, source paths, warnings/errors, JustBackup filename/date/size/SHA-256 + note on `.7z` internal integrity not verified)
  - `Get-RestoreGuideMarkdown` -> `[string]` (step-by-step restore instructions covering JustBackup game/plugin configs, `dalamudConfig.json`, Penumbra folder names)

- [ ] **Step 1: Write failing Pester 3.4.0 tests for JustBackup discovery, pre-flight & rendering**
  Test:
  - Picks the newest `.7z` or `.zip` in the configured search folder and computes SHA-256.
  - Falls back to reading custom backup path from `pluginConfigs\JustBackup.json` when configured folder is empty/default.
  - Flags archive older than 14 days as stale with a logged warning (does not abort).
  - Respects explicit `-OverrideFile` when provided, and warns clearly if override file is missing.
  - `Format-ModsMarkdown` escapes `|` and newlines in mod names/authors and renders the Orphans section when present.
  - `Format-ModsJson` parses back cleanly with valid `schemaVersion`, nested `Collections` arrays preserved (even for 1-item collections).
  - `Invoke-PreflightChecks` fails fatally when output folder is invalid/unwritable or no required source exists, and warns without blocking when processes are detected (via mockable `-RunningProcessNames` param for clean testing).

- [ ] **Step 2: Run tests to verify they fail**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: FAIL.

- [ ] **Step 3: Implement Task 3 functions in `C:\Dev\XivBackup\Backup-Core.ps1`**
  Keep `Invoke-PreflightChecks` free of side effects beyond optional writability probe (temp probe file created & deleted immediately). Record SHA-256 via `Get-FileHash -LiteralPath ... -Algorithm SHA256`.

- [ ] **Step 4: Run tests to verify they pass**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: all Task 1–3 tests PASS.

- [ ] **Step 5: Commit Task 3**
  Commit `Backup-Core.ps1`, `tests/Backup-Core.Tests.ps1`.

---

### Task 4: Atomic Verified Zip Builder & `Invoke-XivBackup` Entrypoint

**Files:**
- Modify: `C:\Dev\XivBackup\Backup-Core.ps1`
- Modify: `C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`

**Interfaces:**
- Consumes: all Task 1–3 functions
- Produces:
  - `New-VerifiedBackupZip -OutputZipPath <string> -TextEntries <array> -FileEntries <array> -Logger <psobject>` -> `[pscustomobject]` (`Success`, `ZipPath`, `EntryCount`, `SizeBytes`, `ErrorMessage`)
    - `TextEntries`: `@(@{ EntryName = 'manifest/mods.md'; Content = '...' })` (`CompressionLevel::Optimal`, UTF-8 no BOM)
    - `FileEntries`: `@(@{ EntryName = 'justbackup/foo.7z'; SourcePath = '...'; Compression = 'NoCompression' })` (streams via `FileShare.ReadWrite`, catches locked `IOException`/`UnauthorizedAccessException` per file with plain-language hint)
  - `Invoke-XivBackup -Config <hashtable> -OverrideJustBackupFile <string> -LogCallback <scriptblock> -ProgressCallback <scriptblock>` -> `[pscustomobject]` (`Status` in `'Success'|'Warnings'|'Failed'`, `ExitCode` `0|1|2`, `ZipPath`, `LogPath`, `WarningCount`, `ErrorCount`, `SummaryMessage`, `DurationSeconds`, `Stats`)

- [ ] **Step 1: Write failing Pester 3.4.0 tests for zip verification & end-to-end `Invoke-XivBackup`**
  Test:
  - End-to-end run against a synthetic fixture (mods with `[` `]` + Unicode, Penumbra collections + orphan, `dalamudConfig.json`, fake JustBackup `.7z`) produces `FFXIV-Backup-*.zip` containing `manifest/mods.md`, `manifest/mods.json`, `manifest/backup-report.txt`, `penumbra/Penumbra.json`, `penumbra/Penumbra/...`, `dalamud/dalamudConfig.json`, `justbackup/*.7z`, and `RESTORE.md`, with exit code `0` (or `1` if fixture has intentional warning).
  - Zip entry containing Unicode filename opens cleanly with `[System.Text.Encoding]::UTF8`.
  - A malformed `meta.json` produces exit code `1` (`Warnings`) while still creating a valid verified zip.
  - A locked file held exclusively open (`FileShare.None`) logs a sharing-violation warning mentioning closing FFXIV/XIVLauncher and still completes with remaining files.
  - Fatal failure (e.g., output dir missing/unwritable or all components disabled/missing) returns exit code `2` (`Failed`), creates **no** `.zip` or `.zip.tmp`, and preserves the log file.
  - Corrupt `.zip.tmp` verification failure deletes `.zip.tmp` and does not rename it to `.zip`.

- [ ] **Step 2: Run tests to verify they fail**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: FAIL.

- [ ] **Step 3: Implement `New-VerifiedBackupZip` and `Invoke-XivBackup` in `C:\Dev\XivBackup\Backup-Core.ps1`**
  Stream directly into `<OutputDir>\<Name>.zip.tmp`. Close archive, reopen in `Read` mode with UTF-8 encoding, stream-read every entry in 64 KB chunks to verify payload readability, then `[System.IO.File]::Move($tmpPath, $OutputZipPath)`. Wrap cleanup in `try/catch` so cleanup errors never mask the real error.

- [ ] **Step 4: Run tests to verify they pass**
  Run: `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`
  Expected: ALL tests in `Backup-Core.Tests.ps1` PASS.

- [ ] **Step 5: Commit Task 4**
  Commit `Backup-Core.ps1`, `tests/Backup-Core.Tests.ps1`.

---

### Task 5: WinForms GUI (`XivBackup-UI.ps1`) & Double-Click Launcher (`Run-Backup.bat`)

**Files:**
- Create: `C:\Dev\XivBackup\XivBackup-UI.ps1`
- Create: `C:\Dev\XivBackup\Run-Backup.bat`

**Interfaces:**
- Consumes: `Backup-Core.ps1` (`Load-XivBackupConfig`, `Save-XivBackupConfig`, `Invoke-XivBackup`)
- Produces:
  - Double-click entry point `Run-Backup.bat` invoking `powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0XivBackup-UI.ps1"` with `if errorlevel 1` pause + error display.
  - Clean WinForms window with:
    - Editable textboxes + `...` browse buttons for: Mods Folder, XIVLauncher Dir, JustBackup Search Folder (plus optional one-off Archive Override picker that is NOT persisted to `config.json`), Output Folder.
    - Checkboxes: Mod manifest (`mods.md` + `mods.json`), Penumbra state (collections & settings), JustBackup archive (latest), `dalamudConfig.json`.
    - Buttons: **Create Backup**, **Open Output**, **Open Log**.
    - Status banner (Ready / Running / Success [green] / Completed with Warnings [amber] / Failed [red]) + marquee progress bar while running.
    - Live read-only log textbox populated from a `System.Collections.Concurrent.ConcurrentQueue[string]` drained by a `WinForms.Timer` while `Invoke-XivBackup` executes inside a background `[powershell]::Create()` Runspace.
    - Form closing guard if backup is currently running (warns user or stops gracefully).

- [ ] **Step 1: Write `C:\Dev\XivBackup\XivBackup-UI.ps1` (pure ASCII / UTF-8 with BOM)**
  Keep layout clean, readable, and DPI-sensible (`AutoScaleMode = 'Font'`). Save `config.json` on successful run start (persisting `JustBackupDir`, never `OverrideJustBackupFile`).

- [ ] **Step 2: Write `C:\Dev\XivBackup\Run-Backup.bat`**
  Invoke `powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0XivBackup-UI.ps1"`. Print clear message and `pause` if exit code is non-zero.

- [ ] **Step 3: Run syntax check & smoke verification**
  Run PowerShell parser check (`[System.Management.Automation.PSParser]::Tokenize`) on both `Backup-Core.ps1` and `XivBackup-UI.ps1` confirming zero parse errors, plus re-run `Invoke-Pester -Script C:\Dev\XivBackup\tests\Backup-Core.Tests.ps1`.
  Verify: 0 parse errors, all Pester tests PASS.

- [ ] **Step 4: Commit Task 5**
  Commit `XivBackup-UI.ps1`, `Run-Backup.bat`.

- [ ] **Step 5: Final High-Effort Advisor Review**
  Dispatch a `research` subagent on `Gemini Helium (High)` to review all created files (`Backup-Core.ps1`, `XivBackup-UI.ps1`, `Run-Backup.bat`, tests) against `2026-12-29-xivbackup-design.md` for PS 5.1 bugs, Unicode/`[` `]` bugs, Runspace thread-safety issues, and failure-logic gaps; fix any findings and re-run Pester.
