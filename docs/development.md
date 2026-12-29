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

## Tests

```text
dotnet run --project tests/XivBackup.Tests
```

The console test runner exits nonzero on failure. Tests use temporary directories, synthetic inputs and checked-in reference outputs. They cover configuration, inventory, archive discovery, report rendering, ZIP verification, collisions and cancellation.

Use the [Windows UI smoke checklist](ui-smoke-checklist.md) for interactive checks. Point the app at a temporary data directory and synthetic inputs during testing.

## Project layout

- `src/XivBackup.App` contains the WinForms interface, themes, icons and publish profile.
- `src/XivBackup.Core` contains configuration, discovery, rendering and verified ZIP creation.
- `tests/XivBackup.Tests` contains the test runner and reference fixtures.
