# Development notes

## Build and run

Install the .NET 10 SDK on Windows. From the repository root

```text
dotnet build XivBackup.slnx
dotnet run --project src/XivBackup.App
```

Publish the framework-dependent, single-file Windows x64 build

```text
dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64
```

The executable is written to `src/XivBackup.App/bin/Release/net10.0-windows/win-x64/publish`. Portable builds use the executable directory for data. Installed builds use `%LOCALAPPDATA%\XivBackup`. Pass `--data-dir <path>` to use an isolated settings and log directory.

## Build the Windows installer

On 64-bit Windows with the .NET 10 SDK, run the following from the repository root

```text
dotnet build installer/XivBackup.Installer.csproj -c Release -t:BuildInstaller
```

The build restores the pinned Inno Setup compiler from NuGet, publishes a self-contained app and writes `artifacts/installer/XivBackup-Setup-win-x64.exe`. The generated `artifacts` directory can be removed between builds. Inno Setup is free for non-commercial use and requires a license for commercial use. See the [Inno Setup licensing page](https://jrsoftware.org/inno-setup/purchase).

The installer installs for the current user without administrator access. Its marker file makes the app use `%LOCALAPPDATA%\XivBackup` for settings, logs and default output. Portable builds retain their existing behavior. Uninstalling removes the program and shortcuts while preserving user data.

The **Windows installer** GitHub Actions workflow can be run manually to produce a build artifact. Pushing a tag such as `v1.2.3` builds the matching version and attaches the setup file to a GitHub Release. Local builds use the version in `Directory.Build.props`, which can be overridden with `-p:Version=1.2.3`.

## Publish a release

1. Update `Version` in `Directory.Build.props` to the intended `X.Y.Z` version.
2. Build the solution and run the tests. Commit the version change and push the release commit to `main`.
3. Tag that commit with `vX.Y.Z` and push the tag. The workflow runs tests, builds the installer and publishes the release with `XivBackup-Setup-win-x64.exe`.
4. Check the [Actions page](https://github.com/ltwt226/XivBackup/actions) for a successful run and confirm the installer is attached on the [Releases page](https://github.com/ltwt226/XivBackup/releases).

A manual workflow run produces an artifact only. The in-app checker reads the latest stable release and compares its tag with the installed assembly version. Existing versions without the checker need one manual update first.

## Theme behavior

A new config stores `Theme: "System"`. On each launch, `System` resolves to the Windows app theme from `AppsUseLightTheme` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` (`0` = dark, `1` = light), falling back to light when it is unavailable or unexpected. Switching themes saves an explicit `Light` or `Dark` choice in `config.json` immediately, without saving other unsaved edits. Saving settings during a backup preserves `System`, so the next launch checks Windows again. The app does not follow Windows theme changes while open. The theme button is icon-only; its tooltip and accessible name read `Switch to light mode` / `Switch to dark mode`.

## Backup history and verification

`BackupFormat` defines the embedded metadata entries: `manifest/backup-report.txt` and `manifest/checksums.json`. The checksum manifest is UTF-8 JSON with `schemaVersion: 1`, `algorithm: "SHA-256"` and ordinal-sorted `{name, length, sha256}` entries covering every other ZIP entry including the report, but not itself. `VerifiedZipWriter` writes and verifies both generated files; its returned payload summary excludes them. `ZipHashing` holds the shared SHA-256 streaming helpers used by write-time and later verification.

`BackupVerifier` checks an existing archive against its manifest, collecting missing/extra entries and length/SHA-256 mismatches; malformed manifests fail without throwing. Archives without a manifest use a full-read CRC-32 check and report `LegacyVerified` instead of SHA-256 verification. `BackupHistoryScanner` lists top-level `FFXIV-Backup-<yyyy-MM-dd_HHmmss>[-<n>].zip` files and reads report status/date plus checksum availability (`Sha256`, `Legacy` or `Unknown` for unreadable archives) without aborting on per-file errors. `BackupRetention.Plan`/`Prune` share the same filename ordering and support protected paths so the current run's ZIP is never pruned. `BackupConfig.KeepLastBackups` defaults to `0` (keep all); `BackupService` prunes after a verified backup only when it is greater than zero and logs results.

The lower panel's Recent backups mode shares the activity panel's header, theme and zoom plumbing. `UiLayout.CalculateHistoryHeights` gives the history body the slack above the 312px workspace minimum (252px at the 760px default, 113px with the notice at the 681px minimum client, capped at 320px on tall windows) without changing the activity log budget. `BackupHistoryList` is a themed owner-drawn list (scaled through `UiDrawing`), `HistoryOperationSlot` cancels/ignores stale scans and verifications, and verification results are cached for the session only while path/size/mtime match. Generated fixtures `Fixtures/Expected/backup-report.txt` and `RESTORE.md` were updated intentionally; `mods.md`/`mods.json` fixtures are unchanged.

## Tests

```text
dotnet run --project tests/XivBackup.Tests
```

The console test runner exits nonzero on failure. Tests use temporary directories, synthetic inputs and checked-in reference outputs. They cover configuration, inventory, archive discovery, report rendering, ZIP verification, collisions and cancellation.

Use the [Windows UI smoke checklist](ui-smoke-checklist.md) for interactive checks. Point the app at a temporary data directory and synthetic inputs during testing.

The update checker requests the latest stable release from the public GitHub repository. The app supplies its assembly version and owns the HTTP client. Tests inject an HTTP handler and never download or launch a real installer.

For simulated Windows UI checks, run `dotnet run --project tests/XivBackup.UiSmoke` and choose a scenario. You can also pass a scenario after `--`, such as `-- slow`. The launcher uses temporary synthetic inputs and a fake installer launcher. The `backup` scenario delays ZIP verification for 15 seconds to make the active-backup state visible. The `history` scenario opens Recent backups mode with synthetic new, warning, legacy and corrupt backups in a temporary output folder.

## Display scaling

The app uses Per-Monitor V2 DPI awareness through `ApplicationHighDpiMode` in `src/XivBackup.App/XivBackup.App.csproj`. The form uses `AutoScaleMode.Dpi` so fixed layout metrics scale consistently with point-sized fonts across displays. Custom-drawn controls size pens, corner radii and hit areas from `DeviceDpi` with `UiDrawing.Scale`; new drawing code should do the same so it stays sharp when the window moves between displays with different scaling. The UI smoke launcher uses the same DPI mode.

View zoom is stored as `ZoomPercent` in `BackupConfig`. The supported presets are 80, 90, 100 (default), 125 and 150; any other value normalizes to 100. The effective scale is `DeviceDpi / 96 × ZoomPercent / 100`. At startup the form sets `AutoScaleDimensions` to `96 / ZoomFactor`, so WinForms scales the layout, `TableLayoutPanel` absolute sizes, paddings and window minimum size by the effective scale. Changing zoom at runtime rescales through the same WinForms path by `newZoom / oldZoom`, regenerates the role fonts in `UiFonts`, and recalculates the responsive layout. `UiDrawing.Scale` and `UiLayout.ScaleFactor` include the active zoom so custom drawing and height budgets stay proportional. Selecting a preset saves only `ZoomPercent` through the same load-modify-save flow as the theme toggle. `dotnet run --project tests/XivBackup.UiSmoke -- zoom` opens the synthetic workspace at 150% and the minimum window size for visual checks.

## Project layout

- `src/XivBackup.App` contains the WinForms interface, themes, icons and publish profile. `UiFonts.cs` resolves Segoe UI Variable Display/Text (fallback Segoe UI) and Cascadia Mono (fallback Consolas); `UiLayout.cs` owns the bounded content-column rules and responsive activity-body height budget.
- `src/XivBackup.Core` contains configuration, discovery, rendering and verified ZIP creation.
- `tests/XivBackup.Tests` contains the test runner and reference fixtures.
