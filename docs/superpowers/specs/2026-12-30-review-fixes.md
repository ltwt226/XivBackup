# Review fixes design

## Intent

Resolve every finding raised in the project review of commit `267142a` while preserving the existing backup and update behavior.

## Requirements

1. All user-visible timestamps, report durations, ZIP filenames and run-log filenames/timestamps are formatted with the invariant culture. Reports, manifests and filenames no longer use the current locale calendar or decimal separator.
2. `ConfigStore.Load` restores null or blank values for `ModsDir`, `XIVLauncherDir`, `JustBackupDir`, `OutputDir` and `LogDir` from defaults. Blank launcher paths never trigger relative-path reads of `pluginConfigs/JustBackup.json` or `dalamudConfig.json`. Invalid `--data-dir` paths produce the friendly usage error instead of an unhandled `NotSupportedException`.
3. Cancellation of a backup exposes the run-log path so the UI can enable **Open Log**. Unexpected archive failures (`InvalidDataException`, `NotSupportedException`, `SecurityException`) are converted to normal failed `BackupResult` values with an error written to the log.
4. Penumbra file/collection scanning and mod metadata scanning observe a `CancellationToken` so cancelling or closing the window is responsive on large mod libraries.
5. Markdown inventory cells HTML-encode `&`, `<`, and `>` before adding `<br>` line breaks, while keeping pipe and backtick escaping.
6. The update checker requires a valid `sha256:<64 hex>` digest from the GitHub release asset before offering **Download and install**, and verifies downloaded bytes against that digest before moving the installer into place. Malformed or missing digests leave **View release** available but never offer an unverified download.
7. Input borders meet WCAG 2.2 non-text contrast (≥3:1 against both Surface and Input) in light and dark palettes. The progress bar exposes an accessible name/value and the status label uses a polite live setting.
8. The report's verification note no longer hard-codes `logs\`. The completed Windows theme plan is marked complete, and GitHub Actions used in the release workflow are pinned to commit SHAs.

## Verification

- Build the solution and run the console test runner (all tests pass).
- Add focused regression tests for each behavior: report/log/ZIP invariant formatting, null/blank config paths, invalid `--data-dir`, relative-path avoidance, cancellation log path, `InvalidDataException` handling, scanner cancellation, HTML escaping, updater digest parsing/verification, palette contrast, and accessible progress value.
- Manual UI smoke items that require interactive desktop verification remain documented in `docs/ui-smoke-checklist.md`; report them if not performed.
