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

- Equal, older and malformed tags must not produce an update notice.
- A newer release without the installer must still offer its release page.
- Offline startup stays quiet while a manual check explains the failure.
- Canceled or interrupted downloads remove partial files.
- A backup running during the update flow prevents installer launch.

---

### Task 1: Release discovery

**Files:** Create `src/XivBackup.Core/UpdateChecker.cs` and `tests/XivBackup.Tests/UpdateCheckerTests.cs`. Modify `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** `UpdateChecker(HttpClient client)` and `Task<UpdateRelease?> CheckAsync(Version current, CancellationToken cancellationToken)`. `UpdateRelease` carries the version, release page URL and optional installer URL.

- [ ] Write and register tests using a fake HTTP handler for `v1.2.0` versus `1.1.0.0`, equal and older versions, malformed tags, a missing installer and an HTTP error.
- [ ] Run `dotnet run --project tests/XivBackup.Tests` and confirm the new tests fail before implementation.
- [ ] Implement the latest-release request, JSON parsing and four-part version comparison. Use the existing repository and exact installer filename.
- [ ] Run the test runner and confirm all tests pass.

### Task 2: Installer download

**Files:** Modify `src/XivBackup.Core/UpdateChecker.cs`, `tests/XivBackup.Tests/UpdateCheckerTests.cs` and `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** `Task<string> DownloadInstallerAsync(UpdateRelease release, string directory, IProgress<long>? progress, CancellationToken cancellationToken)` returns the completed installer path.

- [ ] Add failing tests for successful bytes, cancellation, HTTP failure and missing installer URL. Assert that failed downloads leave no partial file.
- [ ] Run the tests and confirm the new cases fail.
- [ ] Stream to a temporary file, report received bytes, and complete or clean up the file on success or failure.
- [ ] Run the test runner and confirm all tests pass.

### Task 3: WinForms update flow

**Files:** Modify `src/XivBackup.App/MainForm.cs`. Create `src/XivBackup.App/UpdateNotice.cs` if a separate control keeps the form manageable.

**Interfaces:** Consume `UpdateChecker` and `UpdateRelease` from Core. Read the current assembly version and use the existing theme palette.

- [ ] Add a **Check updates** action and a themed notice for newer releases. Start a cancellable check on `Shown` and report manual check results.
- [ ] Add confirmation before download, cancellable download progress and a launch prompt after download. Prevent launch during a backup, close the app after launch, and report launch failures.
- [ ] Explain the installed destination to portable users. Cancel in-flight update work when the form closes.
- [ ] Run `dotnet build XivBackup.slnx` and confirm the Windows app builds.

### Task 4: Documentation and verification

**Files:** Modify `README.md` and `docs/development.md`.

- [ ] Document automatic checks, manual checks and the confirmed installation flow. Add a Windows smoke checklist for the notice, failures, cancellation and an active backup.
- [ ] Run `dotnet run --project tests/XivBackup.Tests` and `dotnet build XivBackup.slnx`.
- [ ] Exercise the UI with simulated release responses and confirm the checklist before committing the task changes.
