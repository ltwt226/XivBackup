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

The build restores the pinned Inno Setup compiler from NuGet, publishes a self-contained single-file app and writes `artifacts/installer/XivBackup-Setup-win-x64.exe`. The install folder holds only `XivBackup.exe` plus the marker and uninstaller files. The generated `artifacts` directory can be removed between builds. Inno Setup is free for non-commercial use and requires a license for commercial use. See the [Inno Setup licensing page](https://jrsoftware.org/inno-setup/purchase).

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

## Backup encryption

Optional encryption uses only .NET built-ins (`AesGcm`, `Rfc2898DeriveBytes.Pbkdf2`, `HMACSHA256`, `RandomNumberGenerator`); there are no new packages, native libraries or installer changes.

- **Outer format:** an encrypted backup is still a standard ZIP with exactly `RESTORE.md` (plaintext encryption preamble plus the normal restore guide), `manifest/encryption.json` and `payload.enc` (stored uncompressed). `payload.enc` is the complete normal inner backup ZIP (payload, report, checksum manifest) encrypted as a chunked AES-256-GCM stream. Either marker in an outer ZIP means encrypted family; a wrapper missing/duplicating/adding entries, or containing an invalid/unsupported header, is an invalid encrypted wrapper and never falls through to legacy verification.
- **Crypto parameters:** schema `XivBackup-Encrypted` version 1, AES-256-GCM with 16-byte tags, PBKDF2-HMAC-SHA256 with 600,000 iterations and a random 16-byte salt, random 4-byte nonce prefix plus 8-byte big-endian chunk index per nonce, 65,536-byte chunks. PBKDF2 output is 64 bytes: 32-byte AES key + 32-byte password-check key. `passwordCheck` is HMAC-SHA256 over `XivBackup password check v1\n` plus the canonical header descriptor. Header JSON is strict (exact fields, canonical base64, supported constants, iteration bounds 1..10,000,000 for readers; writers always use 600,000). `BackupEncryptionWriterContext`/`BackupEncryptionReaderContext` live in `src/XivBackup.Core/BackupEncryption.cs`; tests may set the internal `VerifiedZipWriter.EncryptionIterationsOverride` to keep KDF fast.
- **Validation order:** wrapper structure → header schema/constants → password present (`BackupPasswordRequiredException`) → password check (`BackupPasswordException`, meaning wrong password or damaged header) → payload framing/tag decrypt (`BackupEncryptedDataException` with `"The encrypted backup payload is corrupted or has been tampered with."`). Payload records are `uint32_be length L` + `L` ciphertext bytes + 16-byte tag; non-final chunks have `L == 65536`, final has `L < 65536` (an exact multiple gets a trailing empty final record). AAD binds the header descriptor, chunk index and final flag.
- **Reader and verifier:** `BackupArchiveReader.OpenAsync(path, password, token)` in `BackupArchive.cs` opens plain ZIPs directly and decrypts encrypted wrappers to a delete-managed inner ZIP in the system temp folder (`XivBackup/decrypt-*.zip`). `BackupArchive` owns the inner temp and removes it on dispose; `OpenEntry`/`FindEntry` provide readable entries for future compare/restore. `BackupArchiveReader.Inspect(zip)` performs marker/wrapper/header inspection for history without a password. `BackupVerifier.VerifyAsync(path, password, token)` and `VerifyOpenArchiveAsync(archive, token)` return `BackupVerificationResult` with `Encrypted` and `PasswordRejected` flags; `SaveDecryptedCopyAsync`/`DecryptToFileAsync` verifies the inner archive and writes a decrypted copy atomically with a temp file in the destination folder. `BackupHistoryScanner` treats valid encrypted wrappers as `Encrypted`/`Encrypted`, `Encrypted = true`, detail `Password required`, and malformed wrappers as `Unknown`/`Unknown`, `Encrypted = false`.
- **Writer flow:** encrypted writes create the inner ZIP in the system temp folder, encrypt it into `.guid.zip.tmp` in the output folder, reopen the outer temp through `BackupArchiveReader.OpenAsync` with the password, run the configured `IZipVerifier` against the decrypted inner ZIP, and atomically move to the final collision-free name. All temps are removed in `finally`; plaintext inner files never live in the output folder. Collision retries regenerate the report filename, inner archive, fresh salt/nonce and outer temp. Reports gain `Encryption: None` or `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)`; `backup-report.txt` fixture was updated for that line, `RESTORE.md`/`mods.md`/`mods.json` fixtures are unchanged.
- **Passwords:** `BackupEncryption` enforces 8–1024 characters for new backups (no trimming or normalization, case-sensitive, UTF-8); `BackupPasswordPolicy` supplies dialog validation. Passwords are never persisted in `config.json`, logs, reports, exception messages or temp names. Only `BackupConfig.EncryptBackups` is saved. There is no DPAPI storage and no password recovery.
- **UI:** Backup contents has a sixth `Encrypt backup` option. `BackupPasswordDialog` is a themed, Per-Monitor DPI/zoom-scaled modal dialog (Create and Prompt modes, masked fields, inline errors, accessible names, Enter/Escape). Create Backup prompts before saving settings or clearing the log; cancel is side-effect free. Recent backups adds a `Decrypt` button, prompts for Verify/Open report/Decrypt with retry on wrong passwords, and keeps all crypto/decryption on the existing background-history path. `UiDrawing.Scale` also recognizes `IZoomFactorProvider` so custom-drawn controls in dialogs scale with the owner's zoom.
- **Tests and smoke:** `tests/XivBackup.Tests/EncryptionTests.cs` covers header/crypto/framing, reader/wrapper validation, verifier classification, decrypt cleanup, writer layouts/failures/collisions, service/config behavior; `HistoryTests`/`AppPresentationTests` cover encrypted history, dialogs and report extraction. Smoke scenario `encrypted` opens History with one synthetic encrypted backup and enables the checkbox; use synthetic password `xivbackup-smoke-pass`. The `history` scenario also includes an encrypted entry.

## HTML mod manifest

When `IncludeMods` builds an inventory, `BackupService` also writes `manifest/mods.html` with `ManifestRenderer.Html` (`src/XivBackup.Core/ManifestRenderer.Html.cs`). The document is a self-contained structured ledger: embedded tokenized CSS with light/dark system palettes, responsive layout and print styles, plus one static inline script that adds live search and a **Warnings only** filter as progressive enhancement (controls stay hidden and all entries show without JavaScript). A CSP meta tag allows only inline styles/scripts and blocks network/external loads; there are no external assets, fonts, images or requests. The ledger lists Name, Exact Folder, Author, Version, Description, Website, collections with enabled/priority and status/warning, with placeholders for empty fields; the orphan section is included only when `IncludeOrphans` is true and orphans exist. Only absolute `http`/`https` URLs with a host become links; every metadata value is HTML-escaped and counts/priorities/timestamps are invariant. `manifest/mods.md` and `manifest/mods.json` output is unchanged. Because `manifest/mods.html` is a normal payload entry, checksum coverage, verification and encrypted inner archives include it automatically. `tests/XivBackup.Tests/Fixtures/Expected/mods.html` is the reference fixture, covered by `ArchiveFixtureTests` and `RenderingTests`.

`BackupArchiveExtractor` in Core extracts `manifest/mods.html` or `manifest/backup-report.txt` from plain or encrypted archives, using `BackupArchiveReader.OpenAsync`, atomic unique temp-file writes under `%TEMP%\XivBackup` and cleanup on failure/cancellation. The **Recent backups** toolbar exposes **View manifest** beside **Open report** for the selected row; encrypted rows prompt through `BackupPasswordDialog` with wrong-password retry, cancel/close/mode switch cancels cleanly, and a missing manifest shows a clear message. Tests live in `BackupExtractionTests` and `ViewManifestUiTests`; the `manifest` UI smoke scenario seeds plain/encrypted manifest backups plus one without a manifest.

## Compare and restore

- `RestorePathMapper` only maps `penumbra/Penumbra.json` to `pluginConfigs/Penumbra.json`, `penumbra/Penumbra/<relative>` to `pluginConfigs/Penumbra/<relative>` and `dalamud/dalamudConfig.json` to `dalamudConfig.json`; other top-level entries are ignored for restore. It rejects empty/`.`/`..`/backslash/colon/rooted segments, case-insensitive duplicate target paths and unknown `penumbra/` entries. `ValidateTargetTree` walks existing components below the launcher folder and reports reparse-point files/directories (symlinks/junctions) on target paths.
- `BackupModManifest.TryParse` reads the backup's `manifest/mods.json` into existing `ModEntry`/`CollectionEntry` shapes (strict required folder/collection fields, schemaVersion 1 if present, ignores unknown fields). `BackupComparer.CompareAsync(archive, modsDir, xivLauncherDir, token)` combines that with `PenumbraReader.Read`/`ModInventory.Scan` and returns `BackupComparison` (`ManifestState`, `Warnings`, `Added`, `Removed`, `Renamed`, `Changed`, `Scope`). Metadata changes compare Name/Author/Version/Description/Website in that order; collection changes classify Added/Removed/Updated with enabled/priority before/after. Rename pairing is one-to-one and only for mods with no metadata warning and a non-empty Name: exact matches require equal Name/Author/Version/Website plus at least one non-Name field; possible matches on remaining unpaired folders require equal Name/Author/Website with at least one of Author/Website non-empty. Mapping errors still allow a mod diff but make `RestoreAvailable` false.
- `RestoreService` is UI-free and takes `IPreflightProbe` (default `WindowsPreflightProbe`). `CheckPreflight` validates mapping, restorable entries, launcher existence/writability, snapshot root (`<dataDir>\snapshots`) creatability/writability (walking up to an existing writable ancestor when the data folder does not exist yet, without creating it), target reparse points and running `ffxiv_dx11`/`XIVLauncher` processes; target tree validation is repeated after snapshotting and before each staging/apply move. `RestoreAsync` verifies the open archive with `BackupVerifier` (Verified or LegacyVerified required), builds an Add/Overwrite/Unchanged plan by comparing entry/target length and SHA-256, snapshots current files for the components in the backup (skipping reparse points) to `restore-<yyyy-MM-dd_HHmmss>` with collision suffixes, writes `snapshot.json` (`schemaVersion`, `createdAt`, `sourceBackup`, `targetXIVLauncherDir`, sorted `files[{path,length,sha256}]`, UTF-8 no BOM), rechecks processes, stages hidden `.xivbackup-restore-<guid>.tmp` files in destination directories, then moves them over targets. Apply failure/cancellation rolls back applied files in reverse order using snapshot copies (or deletes newly added files), cleans temps, and returns `RestoreResult` with outcome/counts/snapshot path/rollback flags/errors. The snapshot folder is kept only when at least one target was changed. Tests use internal `BeforeApplyFile`, `BeforeRollbackFile` and `SnapshotTimestampOverride` seams.
- App side: `CompareRestoreFlow.OpenArchiveAsync` runs `BackupArchiveReader.OpenAsync` off the UI thread and prompts/retries on `BackupPasswordRequiredException`/`BackupPasswordException`; `CompareTextFormatter` renders deterministic diff and restore-result text; `CompareRestoreDialog` is a themed, Per-Monitor DPI/zoom-scaled modal with ZIP path/Browse/Compare, scrollable results, Restore/Cancel and inline password dialog reuse. The main action row has a secondary **Compare / Restore** button (prefilling a selected Recent backups row when present); `RefreshUpdateActions` disables it during backups/install flows/close. `RESTORE.md` now includes guided restore instructions; `Fixtures/Expected/RESTORE.md` and guide-content assertions were updated intentionally. Smoke scenario `restore` opens the dialog prefilled with a synthetic backup and synthetic current mods/collections.

## Tests

```text
dotnet run --project tests/XivBackup.Tests
```

The console test runner exits nonzero on failure. Tests use temporary directories, synthetic inputs and checked-in reference outputs. They cover configuration, inventory, archive discovery, report rendering, ZIP verification, collisions and cancellation.

Use the [Windows UI smoke checklist](ui-smoke-checklist.md) for interactive checks. Point the app at a temporary data directory and synthetic inputs during testing.

The update checker requests the latest stable release from the public GitHub repository. The app supplies its assembly version and owns the HTTP client. Tests inject an HTTP handler and never download or launch a real installer.

For simulated Windows UI checks, run `dotnet run --project tests/XivBackup.UiSmoke` and choose a scenario. You can also pass a scenario after `--`, such as `-- slow`. The launcher uses temporary synthetic inputs and a fake installer launcher. The `backup` scenario delays ZIP verification for 15 seconds to make the active-backup state visible. The `history` scenario opens Recent backups mode with synthetic new, warning, legacy, encrypted and corrupt backups in a temporary output folder. The `encrypted` scenario enables **Encrypt backup** and opens Recent backups mode with a synthetic encrypted backup (password `xivbackup-smoke-pass`). The `restore` scenario opens the Compare / Restore dialog prefilled with a synthetic backup ZIP containing mod manifest, Penumbra and Dalamud files and synthetic current mods/collections in temporary folders. The `manifest` scenario opens Recent backups with synthetic plain and encrypted backups that contain `manifest/mods.html`, plus one backup without it, so **View manifest** can be inspected without launching a browser automatically.

## UI motion

Motion lives in `src/XivBackup.App/UiMotion.cs` and `UiMotionOverlay.cs`. `UiMotion` defines the shared duration/easing tokens, color interpolation, a single 15 ms ticker and `AnimationsEnabled`, which reads the Windows **Animation effects** setting through `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION)`. When that setting is off (or the owning control is hidden, not handled or disposed), every animation snaps to its final value synchronously.

- View switches between Activity log and Recent backups use a click-through snapshot overlay (`UiMotionOverlay`) plus a row-height transition; the overlay is mouse-transparent and never takes focus. Rapid toggles, resizing, zoom changes and form dispose cancel and clean up the overlay and its bitmaps.
- Activity panel expand/collapse and the update notice animate `MainForm` row heights; `UpdateResponsiveLayout` remains the immediate snap path. The zoom menu still snaps instantly (only the View button flashes briefly) and theme switching stays instant.
- Dialog entrance, status-dot pulses and control hover/press/focus transitions use owner-scoped tracks that cancel automatically when the owner is disposed. `UiMotion.AnimationsEnabledOverride` is internal for deterministic tests; leave it `null` in app code.

Tests live in `tests/XivBackup.Tests/MotionTests.cs`; the `motion` UI smoke scenario (`dotnet run --project tests/XivBackup.UiSmoke -- motion`) seeds synthetic history and disables JustBackup so view, panel, banner, dialog and status motion can be inspected manually.

## Display scaling

The app uses Per-Monitor V2 DPI awareness through `ApplicationHighDpiMode` in `src/XivBackup.App/XivBackup.App.csproj`. The form uses `AutoScaleMode.Dpi` so fixed layout metrics scale consistently with point-sized fonts across displays. Custom-drawn controls size pens, corner radii and hit areas from `DeviceDpi` with `UiDrawing.Scale`; new drawing code should do the same so it stays sharp when the window moves between displays with different scaling. The UI smoke launcher uses the same DPI mode.

View zoom is stored as `ZoomPercent` in `BackupConfig`. The supported presets are 80, 90, 100 (default), 125 and 150; any other value normalizes to 100. The effective scale is `DeviceDpi / 96 × ZoomPercent / 100`. At startup the form sets `AutoScaleDimensions` to `96 / ZoomFactor`, so WinForms scales the layout, `TableLayoutPanel` absolute sizes, paddings and window minimum size by the effective scale. Changing zoom at runtime rescales through the same WinForms path by `newZoom / oldZoom`, regenerates the role fonts in `UiFonts`, and recalculates the responsive layout. `UiDrawing.Scale` and `UiLayout.ScaleFactor` include the active zoom so custom drawing and height budgets stay proportional. Selecting a preset saves only `ZoomPercent` through the same load-modify-save flow as the theme toggle. `dotnet run --project tests/XivBackup.UiSmoke -- zoom` opens the synthetic workspace at 150% and the minimum window size for visual checks.

## Project layout

- `src/XivBackup.App` contains the WinForms interface, themes, icons and publish profile. `UiFonts.cs` resolves Segoe UI Variable Display/Text (fallback Segoe UI) and Cascadia Mono (fallback Consolas); `UiLayout.cs` owns the bounded content-column rules and responsive activity-body height budget.
- `src/XivBackup.Core` contains configuration, discovery, rendering and verified ZIP creation.
- `tests/XivBackup.Tests` contains the test runner and reference fixtures.
