# XivBackup agent notes

## Layout
- `src/XivBackup.Core` (`net10.0`): config, discovery/inventory, Penumbra reading, manifests/reports, verified ZIPs, update checking, theme resolution. Keep UI-free logic here; `RestoreGuide.md` is an embedded resource included in every backup.
- `src/XivBackup.App` (`net10.0-windows`, WinForms): `Program.cs` entrypoint/single-instance mutex, `MainForm.cs` and `MainForm.Updates.cs`, themes and custom controls. Internals are visible to both test projects.
- `tests/XivBackup.Tests`: custom console test runner (not xUnit/NUnit), with checked-in expected outputs in `Fixtures/Expected/`.
- `tests/XivBackup.UiSmoke`: interactive WinForms scenario harness using temp synthetic data, fake HTTP, and a fake installer launch.
- `installer/`: Inno Setup project, intentionally not in `XivBackup.slnx`.

## Commands (Windows, .NET 10 SDK; run from repo root)
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
dotnet run --project src/XivBackup.App -- --data-dir <temp-dir>
dotnet run --project tests/XivBackup.UiSmoke -- <scenario>
dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64
dotnet build installer/XivBackup.Installer.csproj -c Release -t:BuildInstaller
```
- The test runner has no filter or single-test option; it always runs every test registered in `tests/XivBackup.Tests/Program.cs`. Add new tests to that list. It exits nonzero on failure.
- UI smoke scenarios: `newer`, `current`, `missing`, `offline`, `slow`, `failed-launch`, `backup`, `minimum`, `system-dark`, `zoom`, `history`, `encrypted`, `restore`, `motion`, `manifest`. Omit the scenario for a chooser; `backup` delays verification for 15 seconds; `encrypted` uses synthetic password `xivbackup-smoke-pass`; `motion` seeds synthetic backup history and keeps JustBackup off so view/panel/banner/dialog/status motion can be inspected; `manifest` seeds plain/encrypted backups with a manifest plus one without and opens Recent backups.
- Build the installer through `BuildInstaller`, not by invoking `ISCC`/`XivBackup.iss` directly: the target sets `XIVBACKUP_VERSION`, self-contained publishes to `artifacts/publish/win-x64`, and writes `artifacts/installer/XivBackup-Setup-win-x64.exe`.
- The `WinX64` publish profile is separate: framework-dependent single-file output in `src/XivBackup.App/bin/Release/net10.0-windows/win-x64/publish`.
- CI is the verification contract: Release build, then `dotnet run --project tests/XivBackup.Tests -c Release --no-build` on Windows.

## Repo-specific constraints
- Never test backups against live FFXIV/mod folders. Use temporary data dirs (`--data-dir` for the app, `TempDirectory` in tests) and synthetic inputs.
- Data dir resolution: explicit `--data-dir`; else `%LOCALAPPDATA%\XivBackup` when `.xivbackup-installed` sits beside the executable; else the executable's directory. The root `config.json` is ignored/local and is not read by a normal `dotnet run`.
- Keep generated names and formats culture-invariant; tests explicitly check culture independence.
- Archive fixture tests compare normalized `manifest/mods.md`, `manifest/mods.json`, `backup-report.txt`, and `RESTORE.md`; update `tests/XivBackup.Tests/Fixtures/Expected/` only for intentional output changes.
- UI is Per-Monitor V2 DPI aware. New custom-drawn geometry must scale through `UiDrawing.Scale`/`DeviceDpi` (see `ModernControls.cs`), not hard-coded pixels.
- Theme default is `System` (Windows app theme at launch, light fallback). Explicit Light/Dark persists immediately without saving other unsaved edits; saving settings during a backup preserves `System`.
- Failed or canceled backups must leave no partial final ZIP. Cancellation throws `BackupCanceledException`; expected IO/validation failures return a failed `BackupResult` with the log path.
- Version comes from `Directory.Build.props`. Pushing a `vX.Y.Z` tag runs tests, builds the installer, and publishes the GitHub release; manual installer workflow runs produce an artifact only.
- More detail: `docs/development.md`, `docs/user-guide.md`, `docs/ui-smoke-checklist.md`, and `docs/backlog.md` (unscoped feature ideas).
