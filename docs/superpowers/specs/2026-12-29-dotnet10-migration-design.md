# XivBackup .NET 10 migration design

## Intent

Port the Windows desktop backup tool to C# and .NET 10 so it starts directly as a small GUI executable. Retain the current workflow, archive format, visual themes, and backup behavior. The user has .NET 10 SDK and Windows Desktop Runtime installed.

## Approaches

1. **C# WinForms, framework-dependent .NET 10** is the selected approach from the conversation. Reuse the WinForms interaction model and ship a small application that uses the installed Windows Desktop Runtime.
2. **C# WinForms, self-contained .NET 10** removes the runtime prerequisite but bundles a much larger runtime. Keep it as an optional future distribution choice.
3. **C# .NET Framework 4.8** can use the Windows-provided framework, but targets the older framework instead of the installed .NET 10.

## Scope and constraints

- Target Windows 10/11, C# and .NET 10. Use WinForms and built-in libraries without third-party runtime dependencies. Development requires the .NET 10 SDK and Windows Desktop targeting pack.
- Publish a framework-dependent Windows executable, with an initial `win-x64` single-file publish profile. The installed .NET 10 Windows Desktop Runtime remains required.
- Preserve the PowerShell implementation and existing scripts while validating parity. No automatic deletion or replacement of old backups, settings, or mod files.
- Keep manual operation. Scheduling, uploading, copying mod assets, and Penumbra inheritance resolution remain out of scope.
- Use synthetic fixtures for automated tests. Never use live user backup folders in tests.

## Architecture

- `src/XivBackup.Core` targets `net10.0` and contains configuration, discovery, inventory, report rendering, logging, preflight, and verified archive creation. It has no WinForms dependency.
- `src/XivBackup.App` targets `net10.0-windows` with `UseWindowsForms` and `WinExe`. It owns the form, themes, dialogs, single-instance guard, and cancellation UI.
- `tests/XivBackup.Tests` is a dependency-free console test runner targeting `net10.0`, using temporary fixtures and a nonzero exit code on failure. The UI also gets a manual Windows smoke checklist.
- A solution at the repository root builds both projects and tests. The UI calls an asynchronous backup service with progress and cancellation; UI updates run on the UI thread.

## Compatibility

- Read existing `config.json` keys including paths, component flags, `IncludeOrphans`, and `Theme`. Default to Light for missing or invalid themes. Save theme changes immediately without saving unrelated edits. Keep the one-off archive override out of the config.
- Default the data directory to the executable directory, as with the portable scripts. Support `--data-dir <path>` for explicit portable settings, logs, and default output. Existing explicit paths in config take precedence.
- Resolve the executable directory with `AppContext.BaseDirectory`, including in single-file builds. A published executable in a build folder will not automatically find the repository's config. Use `XivBackup.exe --data-dir "C:\Dev\XivBackup"` to reuse it, or copy `config.json` beside the executable for a separate portable installation. Do not silently search parent directories.
- Preserve archive entry names and schema version 1 for `manifest/mods.json`, including nested collection fields and orphan counts. Preserve Markdown headings, columns, and explicit collection status semantics. Timestamps may vary by run.
- Serialize `generatedAt` as a string formatted `yyyy-MM-dd HH:mm:ss` with invariant culture, matching the PowerShell output.
- Preserve raw Penumbra and Dalamud files byte-for-byte, the latest or explicitly selected JustBackup archive, `manifest/backup-report.txt`, and `RESTORE.md`. The orphan toggle affects generated manifests only.
- Compare representative outputs with the PowerShell implementation using fixtures. Document any unavoidable differences before changing the format.

## Backup behavior

- Scan mod folders one level deep. Preserve exact Unicode and bracketed names. Invalid or missing metadata produces a warning and a fallback inventory entry.
- Read Penumbra collections and explicit settings with ordinal folder-key matching. Track orphan entries separately and include them in manifests only when selected.
- Find the newest JustBackup archive in the configured search folder, with the existing configured-path fallback and one-run override. Warn when missing or older than 14 days.
- Preflight required directories, output writability and available disk space. Running FFXIV or XIVLauncher produces a warning and allows the backup to continue.
- Create the configured output directory if it is missing, then probe writability with a temporary file removed in cleanup. A directory creation or write failure is fatal and must leave no partial archive.
- Stream entries into a temporary ZIP in the output directory. Verify every written entry by reading it back and comparing its length and SHA-256 with the bytes written. Rename only after verification. Remove the temporary file on failure or cancellation; never overwrite an existing final archive.
- Open optional sources before creating their ZIP entries. An open failure can be skipped with a warning when usable payload remains. A read or write failure after an entry starts aborts the entire temporary archive, since ZIP creation cannot discard that entry safely. Cancellation also aborts and cleans up.
- Generate the report last from the entries successfully written, including skipped-source warnings and actual component counts. Verify the report along with the other entries. No usable data, output failure, or verification failure returns a failed result. Preserve success, warning, and failure exit/status meanings.
- Log timestamped diagnostics and report actual included files. Treat `.7z` as opaque and record its hash without claiming internal verification.

## Desktop experience

- Recreate the current responsive header, locations, contents, action buttons, status banner, and activity log. Preserve the light and darker high-contrast dark palettes, including readable disabled buttons.
- Launch without a console. Enforce one instance per Windows session and show a notice for a second launch.
- Keep the window responsive during work. Closing during a backup asks for confirmation and waits for cancellation cleanup before exiting.
- Preserve browse dialogs, Open Output, Open Log, and theme switching. Use Windows-managed dialogs and title-bar styling where supported.

## Acceptance

- Build and run tests on Windows with .NET 10. Test Unicode and bracket paths, malformed metadata, orphan toggle, legacy settings, locked optional files, stale and overridden archives, cancellation, collisions, and verification failures.
- Compare generated fixture archives against the PowerShell baseline for entry names, JSON structure, raw file bytes, and meaningful report content.
- Generate the baseline with a checked-in PowerShell fixture script using only a caller-supplied temporary directory. Compare root and nested JSON property casing and array shapes, Markdown, restore guide, and normalized report fields.
- Smoke-test both themes, resizing, disabled controls, persistence after restart, duplicate launch, backup completion, and close during backup.
- Publish and launch the framework-dependent executable without a visible console. Verify it reads an existing config and produces a usable archive.

## Builder decisions

Choose internal class names and control spacing as needed while keeping the boundaries above. Keep the existing PowerShell version as the reference until the parity checks pass.
