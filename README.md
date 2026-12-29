# XivBackup

A lightweight, zero-dependency Windows backup tool for **FINAL FANTASY XIV** that packages your mod inventory, Penumbra state, Dalamud config, and latest JustBackup archive into a single verified `.zip` ready for cloud upload — without uploading tens of gigabytes of mod asset files.

The new desktop app uses **C#**, **.NET 10**, and **WinForms**. The original Windows PowerShell 5.1 version remains available during the migration.

The desktop workspace includes light and dark themes, a two-column layout for locations and backup contents, and a live activity log.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## What It Does

- **Mod Manifest (`mods.md` + `mods.json`)**  
  Scans your Penumbra mod folder (1 level deep) and extracts each mod's real name, exact folder name, author, version, description, and website/source link from `meta.json`.
  - Handles folder names with brackets (`[`, `]`), Unicode symbols, and FFXIV Private Use Area glyphs cleanly without wildcard errors or mojibake.
- **Penumbra State (`penumbra/`)**  
  Copies `Penumbra.json` and the `pluginConfigs\Penumbra\` folder, and cross-references your collection JSONs to annotate each mod with explicit per-collection status (e.g., `Default (On, Prio 10); Alt (Off, Prio 0)`). Uninstalled mods still referenced in Penumbra collections can optionally be listed separately under **Orphaned Penumbra Entries** in the mod manifest (off by default; their total count is always recorded). The toggle affects the generated manifest only. Raw Penumbra state is copied unchanged when selected.
- **Dalamud Config (`dalamud/`)**  
  Saves a copy of `dalamudConfig.json` directly from `%APPDATA%\XIVLauncher`.
- **JustBackup Archive (`justbackup/`)**  
  Auto-detects and bundles the newest `.7z`/`.zip` archive from `%LOCALAPPDATA%\JustBackup` (and checks `pluginConfigs\JustBackup.json` for custom paths). Warns if the latest archive is older than 14 days.
- **Restore Guide & Report**  
  Includes `RESTORE.md` and `manifest/backup-report.txt` with counts, duration, warnings, errors, and the bundled JustBackup archive's size, date, and SHA-256 hash.

## Run the .NET desktop app

The published Windows x64 executable requires the **.NET 10 Windows Desktop Runtime**. Building from source also requires the **.NET 10 SDK**.

From the repository root, build and run with

```powershell
dotnet build XivBackup.slnx
dotnet run --project src/XivBackup.App
```

To publish a framework-dependent, single-file executable

```powershell
dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64
& .\src\XivBackup.App\bin\Release\net10.0-windows\win-x64\publish\XivBackup.exe
```

Published builds keep settings and logs beside the executable by default. To reuse an existing installation's `config.json`, logs and default output location, pass its data directory

```powershell
& .\src\XivBackup.App\bin\Release\net10.0-windows\win-x64\publish\XivBackup.exe --data-dir "C:\Dev\XivBackup"
```

For a separate portable installation, copy `config.json` beside the executable. Explicit paths in the configuration remain unchanged. The one-off archive override is never saved.

Run the .NET test suite with

```powershell
dotnet run --project tests/XivBackup.Tests
```

The parity test uses Windows PowerShell to generate a synthetic reference archive.

## Legacy PowerShell version

### Requirements

- Windows 10 or 11 (uses built-in PowerShell 5.1 and .NET Framework 4.x WinForms).
- *(Optional)* [JustBackup](https://github.com/NightmareXIV/JustBackup) for backing up FFXIV game settings and plugin configurations.

### How to Run

1. Double-click **`Run-Backup.vbs`** for the windowless launch. It opens the XivBackup window without a visible console.
   Use **Dark mode** or **Light mode** in the header to switch themes. Your choice is saved immediately and restored on the next launch.
2. Review or edit the pre-filled paths:
   - **Mods Folder** (default: `C:\FFXIV Mods`)
   - **XIVLauncher Dir** (default: `%APPDATA%\XIVLauncher`)
   - **JustBackup Folder** (default: `%LOCALAPPDATA%\JustBackup` — remembers the *folder*, not a pinned file, so it always grabs the newest archive)
   - **Override Archive (once)** — optional one-off archive picker (not saved between runs)
   - **Output Folder** (default: `.\out`)
3. Choose which components to include (such as whether to include **Orphaned Penumbra entries**, which is off by default) and click **Create Backup**.
4. When finished, click **Open Output** to grab the `.zip` (for uploading to your cloud drive) or **Open Log** to inspect the run details.

> **Single-instance guard:** Launching XivBackup while it is already open displays a notice instead of starting a second window. The optional `Run-Backup.bat` launcher remains available for console-based troubleshooting.

> **Tip:** You *can* run XivBackup while FFXIV / XIVLauncher are open — it will log a warning and continue. Closing the game first just guarantees the latest config changes are flushed to disk and not locked mid-write.

### Status Outcomes

- **Green (`Success`)** — All selected components backed up and verified with no warnings.
- **Amber (`Completed with warnings`)** — Verified backup created, with one or more non-fatal warnings (e.g., game running, a malformed `meta.json`, or a stale JustBackup archive). Click **Open Log** for details.
- **Red (`Failed`)** — Fatal error (e.g., unwritable output folder, insufficient disk space, no usable payload files). No partial or corrupt `.zip` is left behind.

## What's Inside Each Backup `.zip`

```text
FFXIV-Backup-YYYY-MM-DD_HHmmss.zip
├── manifest/
│   ├── mods.md              # Human-readable mod table and optional orphaned entries
│   ├── mods.json            # Structured inventory (schemaVersion 1)
│   └── backup-report.txt    # Counts, duration, warnings, errors, JustBackup SHA-256
├── penumbra/
│   ├── Penumbra.json        # Raw Penumbra plugin config
│   └── Penumbra/            # Raw Penumbra collections & state files
├── dalamud/
│   └── dalamudConfig.json   # Raw Dalamud configuration
├── justbackup/
│   └── <latest-archive>     # Latest JustBackup archive (stored without re-compression)
└── RESTORE.md               # Step-by-step restore instructions
```

## Failure Handling & Safety

The PowerShell implementation uses the following mechanisms.

- **Fault isolation:** One missing/malformed `meta.json` or locked config file logs a warning with the exact path and continues instead of aborting the whole backup.
- **Atomic & verified archives:** Builds to `<output>\<name>.zip.tmp` in the same folder as `out\`, stream-reads every entry back to verify integrity, and only then renames to `.zip`. Cleanup runs in `finally` so canceling mid-run doesn't leave orphaned `.zip.tmp` files.
- **Large JSON & Unicode safe:** Uses `JavaScriptSerializer` with raised `MaxJsonLength` (avoids PowerShell 5.1's 2 MB `ConvertFrom-Json` limit), BOM-free UTF-8 outputs, explicit UTF-8 zip entry names, and `-LiteralPath` / .NET I/O everywhere.
- **CLI exit codes:** When calling `Invoke-XivBackup` directly from PowerShell (`Backup-Core.ps1`), it returns `ExitCode`: `0` (success), `1` (completed with warnings), or `2` (failed).

### Running the PowerShell Tests

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Backup-Core.Tests.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\Ui-Layout.Tests.ps1
```

## Project Layout

```text
XivBackup/
├── XivBackup.slnx           # .NET solution
├── src/
│   ├── XivBackup.App/       # WinForms desktop app and publish profile
│   └── XivBackup.Core/      # Backup engine
├── Run-Backup.vbs           # Windowless double-click launcher (Windows Script Host)
├── Run-Backup.bat           # Optional console launcher for troubleshooting
├── XivBackup-UI.ps1         # WinForms GUI (runs backup in a background runspace)
├── Ui-Theme.ps1             # Light and dark palettes and control styling
├── Backup-Core.ps1          # Core backup engine (no UI dependency)
├── tests/
│   ├── XivBackup.Tests/    # .NET test runner and parity checks
│   ├── Fixtures/           # Synthetic PowerShell reference fixture
│   ├── Backup-Core.Tests.ps1
│   └── Ui-Layout.Tests.ps1  # Checks layout at multiple window sizes
├── config.json              # Created automatically on first run (git-ignored)
├── logs/                    # Timestamped run logs (git-ignored)
└── out/                     # Generated backup archives (git-ignored)
```
