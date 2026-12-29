# XivBackup

A Windows desktop backup tool for **FINAL FANTASY XIV**. It packages your mod inventory, Penumbra state, Dalamud settings and latest JustBackup archive into a verified ZIP without copying mod asset files.

The app uses C#, .NET 10 and WinForms with no third-party runtime dependencies.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## Requirements

- Windows 10 or 11
- .NET 10 Windows Desktop Runtime to run the published application
- .NET 10 SDK to build and test from source

## Run

Build and launch from the repository root

```text
dotnet build XivBackup.slnx
dotnet run --project src/XivBackup.App
```

Publish a framework-dependent Windows x64 executable

```text
dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64
```

Double-click `src/XivBackup.App/bin/Release/net10.0-windows/win-x64/publish/XivBackup.exe`.

The app stores settings and logs beside the executable by default. To use a different data directory, pass `--data-dir` followed by its path. For example

```text
XivBackup.exe --data-dir "C:\Dev\XivBackup"
```

Existing explicit paths in `config.json` remain unchanged. The one-time archive override is never saved.

## Backups

Review the locations and select the components to include, then choose **Create Backup**. **Open Output** selects the finished archive and **Open Log** opens the run log. The theme toggle saves your preference immediately.

- **Mod manifest** scans one level of mod folders and writes `manifest/mods.md` and `manifest/mods.json`. Enable **Orphaned entries** to include uninstalled mods referenced by Penumbra.
- **Penumbra state** copies the selected configuration and collection files.
- **Dalamud settings** copies `dalamudConfig.json`.
- **JustBackup archive** selects the newest `.zip` or `.7z` in the configured location, including configured JustBackup paths. A one-time override can select a different archive.
- **Restore guide and report** include `RESTORE.md` and `manifest/backup-report.txt`.

The app streams files into a temporary archive, verifies each entry's size and SHA-256, then publishes the final ZIP. Optional files that cannot be opened produce warnings. Failed or canceled runs remove the temporary archive. Existing ZIPs are never overwritten.

## Tests

```text
dotnet run --project tests/XivBackup.Tests
```

The dependency-free test runner uses temporary synthetic inputs and checked-in reference outputs. The [Windows UI smoke checklist](docs/ui-smoke-checklist.md) covers interactive checks.

## Project layout

- `src/XivBackup.App` contains the WinForms interface, themes and publish profile.
- `src/XivBackup.Core` contains discovery, configuration, rendering and verified archive creation.
- `tests/XivBackup.Tests` contains the test runner and reference fixtures.
