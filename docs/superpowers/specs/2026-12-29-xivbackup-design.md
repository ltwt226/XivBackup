# XivBackup — Design Document

**Date:** 2026-12-29  
**Project Folder:** `C:\Dev\XivBackup`

## Intent & Why
Create a lightweight, manually triggered Windows backup tool for FFXIV mods, in-game settings, and Dalamud/Penumbra configuration. Instead of uploading 26–74 GB of mod files to the cloud, the backup captures a rich mod manifest (with metadata and Penumbra state) alongside the small config/backup archives into a single dated `.zip` ready for manual cloud upload.

## Goals
- Scan `C:\FFXIV Mods` strictly 1 level deep (currently 534+ Penumbra-format mod folders) and extract each mod's real name, exact folder name, author, version, description, and website/source link from `meta.json`.
- Capture Penumbra's raw state (`Penumbra.json` and `pluginConfigs\Penumbra\`, including `collections\` and `active_collections.json`) and cross-reference explicit per-collection entries to annotate each mod with collection name, enabled state, and priority (e.g., `Default (On, Prio 10); Alt (Off, Prio 0)`). Inheritance resolution is out of scope; raw JSONs are bundled for full fidelity. Orphaned collection entries (folder missing on disk) are reported as a separate section/list.
- Bundle the **latest JustBackup archive** (auto-detected from `%LOCALAPPDATA%\JustBackup` and/or `pluginConfigs\JustBackup.json`, persisting the **search folder** rather than pinning one file, with optional one-off manual file override).
- Produce a single dated `.zip` archive containing a human-readable `mods.md`, machine-readable `mods.json`, raw configs, `backup-report.txt`, and `RESTORE.md`.
- Provide a simple, zero-install desktop GUI launched by double-clicking `Run-Backup.bat` that stays responsive while running.
- Include thorough failure logic, per-item fault isolation, atomic & verified zip creation, and readable logs so any failure clearly explains what went wrong and why.

## Non-Goals
- Backing up actual mod asset files (the 74 GB / 26 GB compressed files).
- Automated/scheduled execution (user kicks this off manually, roughly weekly or biweekly).
- Automatic cloud uploading (user drags the resulting `.zip` into their cloud storage).
- Replacing JustBackup for FFXIV game config or full `pluginConfigs` backup.

## Anti-Goals
- Leaving behind a corrupt or half-written `.zip` that looks like a valid backup.
- Letting one malformed `meta.json` or missing optional file silently skip items or abort the whole backup without explaining what happened.
- Requiring external runtimes (Python, Node, .NET SDK installs) or a local web server.

## Constraints
- OS: Windows 10/11 with built-in PowerShell 5.1+ and .NET Framework 4.x WinForms (`System.Windows.Forms`).
- Default paths:
  - Mods folder: `C:\FFXIV Mods`
  - XIVLauncher folder: `C:\Users\TheEn\AppData\Roaming\XIVLauncher`
  - JustBackup search folder: `%LOCALAPPDATA%\JustBackup` (also checks `pluginConfigs\JustBackup.json` for a custom configured path; user can pick a different folder or override with a specific archive for a single run).
- Live filesystem realities observed in `C:\FFXIV Mods`:
  - **347 of 534 folders contain `[` or `]`** — all path operations MUST use `-LiteralPath` or .NET `[System.IO.*]` methods (never wildcard `-Path`).
  - **54 of 534 folders contain Unicode or FFXIV Private Use Area glyphs** — read files explicitly as UTF-8 (trimming optional BOM), write `mods.json`/`mods.md`/`backup-report.txt`/logs as BOM-free UTF-8 (`UTF8Encoding($false)`), save `.ps1` scripts as ASCII (or UTF-8 with BOM), and pass `[System.Text.Encoding]::UTF8` when creating `.zip` entries.
- PowerShell 5.1 JSON & WinForms constraints:
  - `ConvertFrom-Json` has a 2 MB default limit — use `System.Web.Script.Serialization.JavaScriptSerializer` with raised `MaxJsonLength` (and validate parsed `meta.json` is a dictionary/object).
  - `ConvertTo-Json` truncates past `-Depth 2` and unrolls single-item arrays — always pass explicit `-Depth` (e.g., `8`) and `@(...)` array wrapping.
  - `Run-Backup.bat` must launch PowerShell with `-NoProfile -ExecutionPolicy Bypass -STA -File ...` (`-STA` is required for WinForms file/folder dialogs).
  - Run `Backup-Core.ps1` off the UI thread (background PowerShell Runspace + `ConcurrentQueue` polled by a `WinForms.Timer`) so the window stays responsive; handle close-mid-backup cleanly.

## Approaches Considered
1. **PowerShell CLI script + `.bat` launcher** — Zero dependencies, fast, easy to maintain, but terminal-only.
2. **Python script + `.bat` launcher** — Slightly nicer JSON/Unicode tooling, but requires Python installed.
3. **Web app / local server** — Nice UI potential, but browsers cannot access local folders directly without running a local backend server, adding unnecessary complexity.
4. **PowerShell + built-in WinForms GUI + `.bat` launcher *(Selected)*** — Zero extra installs like #1, gives the user a simple clickable window like #3, and avoids local-server overhead.

## Architecture & File Layout
```text
C:\Dev\XivBackup\
├── Run-Backup.bat          # Double-click launcher (-NoProfile -ExecutionPolicy Bypass -STA; pauses on launch error)
├── XivBackup-UI.ps1        # Responsive WinForms GUI (paths, checkboxes, progress/status, live log, Open Output/Log)
├── Backup-Core.ps1         # Reusable backup engine (no UI dependency; CLI-friendly with exit codes)
├── config.json             # Persists paths (JustBackup search folder, not pinned file) and checkbox defaults
├── logs\                   # Timestamped run logs (xivbackup-YYYY-MM-DD_HHmmss.log)
└── out\                    # Output backups (FFXIV-Backup-YYYY-MM-DD_HHmmss.zip)
```

### Inside Each Output Archive
```text
FFXIV-Backup-YYYY-MM-DD_HHmmss.zip
├── manifest\
│   ├── mods.md             # Escaped Markdown table (Name, Folder, Author, Version, Link, Penumbra Collections, Status) + Orphans section
│   ├── mods.json           # Structured inventory (schemaVersion, explicit per-collection entries, orphans, per-mod warnings)
│   └── backup-report.txt   # Counts, duration, warnings, errors, source paths, JustBackup filename/date/size/SHA-256
├── penumbra\
│   ├── Penumbra.json       # Raw plugin config (if present)
│   └── Penumbra\           # Raw Penumbra config & collections JSONs (copied verbatim, excluding large cache/temp files if any)
├── dalamud\
│   └── dalamudConfig.json  # Raw Dalamud config safety copy (if present)
├── justbackup\
│   └── <archive-file>      # Latest JustBackup archive (stored with CompressionLevel::NoCompression)
└── RESTORE.md              # Step-by-step restore notes (JustBackup + Dalamud + Penumbra folder names)
```

## Failure Logic & Diagnostics
1. **Pre-flight Validation** (before creating staging/output):
   - Verify selected required paths exist (`Mods` folder when mod manifest is enabled; `XIVLauncher` folder when Penumbra/Dalamud is enabled).
   - Verify output folder exists or can be created, and is writable.
   - Check free disk space on the output drive (need roughly `>= 1x` JustBackup archive size + headroom when streaming directly into `ZipArchive`).
   - Check if `ffxiv_dx11` / `XIVLauncher` processes are running: **warn and proceed** (no blocking prompt). Note that live configs may be mid-write or momentarily locked.
2. **Fault Isolation (Warnings vs. Fatal Errors)**:
   - **Per-mod warning (non-fatal):** missing, empty, non-object, or malformed `meta.json` records the exact folder name and error reason, still lists the folder in `mods.md`/`mods.json`, and continues.
   - **Per-source warning (non-fatal):** missing `dalamudConfig.json`, missing `Penumbra` folder, unlocated JustBackup archive, or **stale JustBackup archive (older than 14 days)** logs a clear warning with exact path/age and continues if at least one selected component produced data.
   - **Locked/permission error:** read files with `FileStream(..., Open, Read, ReadWrite)` sharing where possible; catch `IOException` and `UnauthorizedAccessException` specifically with a plain-language hint (e.g., close FFXIV/XIVLauncher and retry) plus the underlying exception message.
   - **Fatal error:** output folder unwritable, insufficient disk space, no usable source data produced at all, zip creation/verification failure, or unexpected unhandled exception. Stops cleanly with exact step name, reason, and log path.
3. **Structured Logging**:
   - Every run writes `logs\xivbackup-YYYY-MM-DD_HHmmss.log` (BOM-free UTF-8) with timestamped `[INFO]`, `[WARN]`, and `[ERROR]` lines, file paths, exception messages, and script line info on unexpected errors.
   - Post-write `.zip` verification results are written to `logs\*.log` (since `backup-report.txt` is sealed inside the zip before closing).
   - `Run-Backup.bat` pauses and prints the error if PowerShell itself fails to launch.
4. **Atomic & Verified Zip Output**:
   - Stream entries directly into `<out>\<name>.zip.tmp` (in the **same directory/volume** as `out\` for a true atomic rename) via `System.IO.Compression.ZipArchive` with UTF-8 entry names: `Optimal` compression for text/JSON/MD, `NoCompression` for already-compressed `.7z`/`.zip` JustBackup archives.
   - After closing, reopen `<name>.zip.tmp` and stream-read every entry to verify compressed payloads aren't truncated/corrupt (not just checking Central Directory entry count). For `.7z` JustBackup archives (which .NET 4.x cannot open internally), record filename, modified timestamp, byte size, and SHA-256 hash in `backup-report.txt` and note that internal `.7z` integrity was not verified.
   - Atomically rename `<name>.zip.tmp` → `<name>.zip` only after verification passes.
   - Cleanup runs inside `try/catch` with `-LiteralPath ... -Recurse -Force` so cleanup errors never mask the original fatal error, and no corrupt `.zip` is left behind.
5. **Clear Outcomes**:
   - **UI:** distinct status summary for `Success` (green), `Completed with Warnings` (amber, shows warning count + highlights), and `Failed` (red, plain reason + **Open Log** button).
   - **CLI exit codes:** `0` = success, `1` = completed with warnings, `2` = fatal failure.

## Decisions Left to Builder
- Exact WinForms control dimensions, spacing, and visual polish.
- Specific Markdown escaping helper for `|`, backticks, and embedded newlines in `mods.md` table cells.
- Whether any non-JSON large cache files inside `pluginConfigs\Penumbra\` need exclusion (default: include config/collection JSONs and small metadata; skip obviously unrelated huge temp files if present).
