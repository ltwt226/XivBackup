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

The executable is written to `src/XivBackup.App/bin/Release/net10.0-windows/win-x64/publish`. The app uses `AppContext.BaseDirectory` for its default data directory. Pass `--data-dir <path>` to use an isolated settings and log directory.

## Build the Windows installer

On 64-bit Windows with the .NET 10 SDK, run the following from the repository root

```text
dotnet build installer/XivBackup.Installer.csproj -c Release -t:BuildInstaller
```

The build restores the pinned Inno Setup compiler from NuGet, publishes a self-contained app and writes `artifacts/installer/XivBackup-Setup-win-x64.exe`. The generated `artifacts` directory can be removed between builds. Inno Setup is free for non-commercial use and requires a license for commercial use. See the [Inno Setup licensing page](https://jrsoftware.org/inno-setup/purchase).

The installer installs for the current user without administrator access. Its marker file makes the app use `%LOCALAPPDATA%\XivBackup` for settings, logs and default output. Portable builds retain their existing behavior. Uninstalling removes the program and shortcuts while preserving user data.

The **Windows installer** GitHub Actions workflow can be run manually to produce a build artifact. Pushing a tag such as `v1.2.3` builds the matching version and attaches the setup file to a GitHub Release. Local builds use the version in `Directory.Build.props`, which can be overridden with `-p:Version=1.2.3`.

## Tests

```text
dotnet run --project tests/XivBackup.Tests
```

The console test runner exits nonzero on failure. Tests use temporary directories, synthetic inputs and checked-in reference outputs. They cover configuration, inventory, archive discovery, report rendering, ZIP verification, collisions and cancellation.

Use the [Windows UI smoke checklist](ui-smoke-checklist.md) for interactive checks. Point the app at a temporary data directory and synthetic inputs during testing.

The update checker requests the latest stable release from the public GitHub repository. The app supplies its assembly version and owns the HTTP client. Tests inject an HTTP handler and never download or launch a real installer.

For simulated Windows UI checks, run `dotnet run --project tests/XivBackup.UiSmoke` and choose a scenario. You can also pass a scenario after `--`, such as `-- slow`. The launcher uses temporary synthetic inputs and a fake installer launcher. The `backup` scenario delays ZIP verification for 15 seconds to make the active-backup state visible.

## Project layout

- `src/XivBackup.App` contains the WinForms interface, themes, icons and publish profile.
- `src/XivBackup.Core` contains configuration, discovery, rendering and verified ZIP creation.
- `tests/XivBackup.Tests` contains the test runner and reference fixtures.
