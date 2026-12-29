# Update Checker Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a nonblocking release checker and a user-confirmed installer download to XivBackup.

**Architecture:** Put release parsing and HTTP operations in Core with an injected `HttpClient` for tests. The WinForms app owns notifications, consent, cancellation and launching setup when no backup is active.

**Tech Stack:** .NET 10, WinForms, `System.Text.Json`, `HttpClient`, existing console test runner.

**Spec:** `docs/superpowers/specs/2026-09-10-update-checker-design.md`

## Global Constraints

- Windows x64 release asset `XivBackup-Setup-win-x64.exe` from `ltwt226/XivBackup`.
- Stable tags use `vX.Y.Z`. Compare against the running assembly version.
- Startup checks must not block startup or interrupt backups. Installation requires user consent and an idle app.
- Preserve existing settings, logs and backups. Portable settings are not migrated.

## Review Focus

- Equal and older tags produce no notice. Malformed release data fails a manual check.
- A newer release without the installer must still offer its release page.
- Offline startup stays quiet while a manual check explains the failure.
- Canceled or interrupted downloads remove partial files.
- A backup running during the update flow prevents installer launch.

---

### Task 1: Release discovery

**Files:** Create `src/XivBackup.Core/UpdateChecker.cs` and `tests/XivBackup.Tests/UpdateCheckerTests.cs`. Modify `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** `UpdateChecker(HttpClient client)` and `Task<UpdateRelease?> CheckAsync(Version current, CancellationToken cancellationToken)`. `UpdateRelease` carries the version, release page URL and optional installer URL. A null result means the release is not newer. Invalid release data throws `InvalidDataException`.

- [x] Write and register tests using a fake HTTP handler for `v1.2.0` versus `1.1.0.0`, `1.2.0.0` and `1.2.0.1`, malformed tags or response data, a missing installer and an HTTP error. Assert the request identifies XivBackup with a User-Agent.
- [x] Run `dotnet run --project tests/XivBackup.Tests` and confirm the new tests fail before implementation.
- [x] Implement the latest-release request, User-Agent, JSON parsing and four-part version comparison. Normalize missing components to zero, parse stable `vX.Y.Z` tags as `X.Y.Z.0`, and select the exact installer filename.
- [x] Run the test runner and confirm all tests pass.

### Task 2: Installer download

**Files:** Modify `src/XivBackup.Core/UpdateChecker.cs`, `tests/XivBackup.Tests/UpdateCheckerTests.cs` and `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** `Task<string> DownloadInstallerAsync(UpdateRelease release, string directory, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)` returns the completed installer path. `UpdateDownloadProgress` carries `BytesReceived` and nullable `TotalBytes`.

- [x] Add failing tests for successful bytes, unknown length, cancellation, HTTP failure, missing installer URL and destination collisions. Assert that failed downloads leave no partial file and existing files remain untouched.
- [x] Run the tests and confirm the new cases fail.
- [x] Stream to a new temporary file, report bytes and optional total, and complete or clean up the file on success or failure. The UI supplies a unique directory under the system temporary directory.
- [x] Run the test runner and confirm all tests pass.

### Task 3: WinForms update flow

**Files:** Modify `src/XivBackup.App/MainForm.cs` and `src/XivBackup.App/XivBackup.App.csproj`. Create `src/XivBackup.App/UpdateNotice.cs` if a separate control keeps the form manageable.

**Interfaces:** Consume `UpdateChecker` and `UpdateRelease` from Core. Read the current assembly version and use the existing theme palette.

- [ ] Read the version from the WinForms entry assembly. Add a **Check updates** action and a themed notice in a collapsible root-grid row. Start a cancellable check on `Shown`, keep automatic failures quiet, and report manual results.
- [ ] Disable the update action during checks or downloads so startup and manual checks cannot overlap. Offer **View release** when no installer is present. Use indeterminate progress when total size is unknown.
- [ ] Ask before downloading and again before launching. Prevent backup starts during the download flow and recheck `active` immediately before launch. Close after successful launch, and report launch failures.
- [ ] Delete staged files when a launch is declined or fails. Keep a successfully launched file in the temporary directory for Windows cleanup. Detect portable mode using `LaunchOptions.InstalledMarkerFileName` beside the executable and explain that existing settings remain in the current data directory.
- [ ] Coordinate update cancellation with the existing backup and form-closing flow. Cancel pending work on close and avoid updating disposed controls. Allow the checker, version and installer launcher to be injected for UI smoke testing.
- [ ] Run `dotnet build XivBackup.slnx` and confirm the Windows app builds.

### Task 4: Documentation and verification

**Files:** Modify `README.md`, `docs/development.md` and `docs/ui-smoke-checklist.md`. Create a Windows smoke launcher under `tests/XivBackup.UiSmoke` that references the app and injects a fake HTTP handler, version and installer launcher. Grant that test project access to the internal form.

- [ ] Document automatic checks, manual checks and the confirmed installation flow. Add smoke scenarios for newer, current, missing-asset and offline responses, canceled downloads, failed launches and an active backup. Check both themes and minimum window size.
- [ ] Run `dotnet run --project tests/XivBackup.Tests` and `dotnet build XivBackup.slnx`.
- [ ] Exercise the UI with simulated release responses and confirm the checklist before committing the task changes.
