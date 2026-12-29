# Update checker design

## Goal

Help Windows users discover and install newer XivBackup releases from inside the app.

## Behavior

- Check the latest stable GitHub Release once when the window opens, without blocking startup. Also provide a **Check updates** action for an immediate check.
- Compare the release tag `vX.Y.Z` with the WinForms entry assembly version, treating missing version components as zero. Ignore equal or older versions. Invalid release data or a failed automatic check leaves the workspace usable and quiet. A manual check reports invalid data as a failure.
- Show an in-app notice when a newer release exists. Offer **Download and install** when `XivBackup-Setup-win-x64.exe` is present and **View release** when it is absent. Manual checks report up-to-date and failure results.
- Ask for confirmation before downloading. Show download progress when available and allow cancellation. After downloading, ask whether to launch the installer. Close XivBackup after a successful launch so setup can update it.
- A backup in progress must finish before installation can start. Prevent new backups during the download and launch flow, and check again immediately before launching setup. Keep settings, logs and backups in their existing locations. Portable users receive a notice that setup creates or updates the per-user installation and does not migrate portable settings.
- Failed or canceled downloads and declined launches leave no installer behind. Completed installers are staged in a unique temporary directory. After a successful launch, leave the file for Windows temporary-file cleanup. A failed installer launch leaves the app open and explains the problem.
- Allow one check or download at a time. Disable the update action while busy and cancel outstanding work when closing the window. Show indeterminate progress if the download size is unknown.

## Scope

Use the existing public GitHub repository and release asset name. No account or additional app dependencies are required. The checker only offers stable releases and never installs in the background. Existing manual installation remains available.

## Verification

Test version comparison, release parsing, missing assets, HTTP failures, download completion and cancellation using a fake HTTP handler. Build the Windows app and exercise the notice, manual check, confirmation and backup-in-progress behavior with simulated responses.
