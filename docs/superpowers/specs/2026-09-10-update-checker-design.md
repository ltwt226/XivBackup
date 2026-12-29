# Update checker design

## Goal

Help Windows users discover and install newer XivBackup releases from inside the app.

## Behavior

- Check the latest stable GitHub Release once when the window opens, without blocking startup. Also provide a **Check updates** action for an immediate check.
- Compare the release tag `vX.Y.Z` with the running app's assembly version. Ignore equal or older versions. An invalid release or failed automatic check leaves the workspace usable and quiet.
- Show an in-app notice when a newer release exists. Offer **Download and install** when `XivBackup-Setup-win-x64.exe` is present and **View release** when it is absent. Manual checks report up-to-date and failure results.
- Ask for confirmation before downloading. Show download progress when available and allow cancellation. After downloading, ask whether to launch the installer. Close XivBackup after a successful launch so setup can update it.
- A backup in progress must finish before installation can start. Keep settings, logs and backups in their existing locations. Portable users receive a notice that setup creates or updates the per-user installation and does not migrate portable settings.
- Failed or canceled downloads leave no partial installer. A failed installer launch leaves the app open and explains the problem.

## Scope

Use the existing public GitHub repository and release asset name. No account or additional app dependencies are required. The checker only offers stable releases and never installs in the background. Existing manual installation remains available.

## Verification

Test version comparison, release parsing, missing assets, HTTP failures, download completion and cancellation using a fake HTTP handler. Build the Windows app and exercise the notice, manual check, confirmation and backup-in-progress behavior with simulated responses.
