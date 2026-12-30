# Feature backlog

Candidate features discussed on 2026-12-30. Each entry is an idea, not an approved design. Before implementing one, brainstorm it and write a design/spec under `docs/superpowers/specs/`. Items are intended to be tackled one at a time.

## 1. Backup history and re-verification

**What:** A "Recent backups" view that lists existing backup ZIPs in the output folder (date, size, warning/status from the report), with actions to open the report, reveal/delete the ZIP, and retention (for example keep the last N). Also embed a machine-readable checksum manifest inside each backup (e.g. `manifest/checksums.json` with entry names, lengths and SHA-256) and add a "Verify backup" action so an existing ZIP can be re-checked later after copying, cloud sync or moving drives.

**Why / current state:** The UI only tracks `lastZip`/`lastLog` in memory (`MainForm.cs`), so after a restart **Open Output** falls back to the output folder. ZIP verification happens once at creation inside `VerifiedZipWriter.WriteAsync`/`ZipVerifier` and is recorded only in the run log. `backup-report.txt` carries warnings and the JustBackup hash, but no per-entry hashes.

**Things to decide:** checksum file name/format and whether it covers itself; whether older backups without checksums can still be listed/verified; how history determines status when the report lives inside the ZIP; retention rules/defaults; whether `ZipVerifier` can be reused; which expected fixtures in `tests/XivBackup.Tests/Fixtures/Expected/` need intentional updates.

## 2. Compare current state to a backup and guided restore

**Status:** Implemented — see [the design](superpowers/specs/2026-12-30-compare-restore-design.md).

**What:** Pick a previous backup and compare it to the current mods/Penumbra state: added/removed/renamed mod folders, collection/priority/enabled changes, metadata changes. Optionally add a guided restore wizard that copies Penumbra and Dalamud files back from the backup, taking a safety snapshot of the current state first.

**Why / current state:** `RESTORE.md` is currently manual copy instructions. `manifest/mods.json` already contains mods, collections and metadata, and `PenumbraReader`/`ModInventory` can rebuild the current inventory for diffing.

**Things to decide:** restore scope (Penumbra/Dalamud only vs. JustBackup archive; extracting `.7z` is outside the current ZIP writer); restore path mapping (`penumbra/...` to `XIVLauncherDir\pluginConfigs\...`); safety snapshot location/format and rollback behavior; confirmation and running-game checks; tests must use temporary synthetic data dirs, never live FFXIV/mod folders.

## 3. Optional backup encryption

**Status:** Implemented — see [the design](superpowers/specs/2026-12-30-optional-backup-encryption-design.md).

**What:** Optional password protection/encryption for the backup archive.

**Why / current state:** Backups can contain plugin/account configuration and mod lists. `VerifiedZipWriter` uses `System.IO.Compression.ZipArchive`, which does not support encryption, so this needs a format or library decision.

**Things to decide:** approach (AES-encrypted ZIP through a library such as SharpZipLib/7-Zip, an encrypted payload inside a normal ZIP, or another container); strong KDF and AES (no ZipCrypto); impact on the verified-write/atomic-save flow and on `RESTORE.md` being readable before decryption; password handling (never stored in plaintext `config.json`; prompt each run, optional DPAPI storage?); dependency/publish/installer/licensing impact; how the report states that the archive is encrypted.

## 4. HTML/clickable manifest

**Status:** Implemented — see [the design](superpowers/specs/2026-12-30-html-manifest-design.md).

**What:** Include a self-contained `manifest/mods.html` in the backup alongside `mods.md` and `mods.json`, with clickable website links (and possibly search/filter plus the orphan section).

**Why / current state:** `ManifestRenderer` already renders Markdown and JSON with each mod's name, folder, author, version, website and collections; `Website` is plain text in the Markdown table today.

**Things to decide:** self-contained styling (no external assets); safe URL handling (link only http/https and escape mod metadata to prevent HTML injection); whether to add search/filter; keep `mods.md`/`mods.json` unchanged and update `RestoreGuide.md` and expected fixtures only for intentional output changes.

## 5. View zoom / UI scaling control

**What:** A "View" button or dropdown to adjust the app's zoom/scale (for example 100%/125%/150%, or zoom in/out/reset) and persist the choice.

**Why / current state:** The app is Per-Monitor V2 DPI aware (`ApplicationHighDpiMode` in the csproj) and custom-drawn geometry scales from `DeviceDpi` through `UiDrawing.Scale` (`ModernControls.cs`; see `docs/development.md`, Display scaling). `MainForm.cs` also mixes fonts with absolute pixel sizes (`ClientSize`, `MinimumSize`, fixed column widths/heights, padding). There is no user-facing zoom.

**Things to decide:** whole-app scale vs. content-only scaling (such as log text); how to apply it consistently to fonts, TableLayoutPanel absolute sizes, padding, custom drawing and DPI; interaction with per-monitor DPI changes and `MinimumSize`; persistence in `BackupConfig`/`ConfigStore` (like theme, or saved with other settings) plus normalization/tests; UI smoke coverage for the largest scale at the minimum window size.

## 6. UI modernization: Fluent structure + hairline density

**Status:** Direction chosen on 2026-12-30 from a design audit; not yet designed or implemented. Run a design pass and write a spec before changing the UI.

**Chosen direction:** Combine native Windows 11 Fluent structure and typography with a small amount of dark-technical precision (Linear/Raycast-like): neutral surfaces, hairline borders/density, and one deliberate non-purple signal accent. Keep both light and dark themes first-class; keep the native title bar (optional Mica on Windows 11 is a nice-to-have, not a requirement).

**Audit findings** (from `docs/images/workspace-light.png` and `workspace-dark.png`; re-capture screenshots before designing):

- **P1 — Generic purple SaaS skin:** indigo/violet accent (`#514BC6` light, `#AAA5FF` dark), lavender-tinted surfaces, and the purple gradient `BrandMark` read as a default AI dashboard rather than a purpose-built FFXIV utility. Move to neutral graphite/paper surfaces plus one non-purple signal color; flatten or redesign the gradient mark.
- **P1 — Empty activity log dominates the window:** the dark navy log panel takes roughly 40% of the window and is empty on first paint (a harsh dark slab in light mode). Collapse it to a compact summary/hint strip and expand the console when a run starts. This overlaps with backlog item 1 (backup history/last-backup summary), so check whether that item should land first or share the lower panel.
- **P1 — Equal-weight outline controls:** five identical **Browse** buttons plus **Check updates**, theme toggle, **Open Output**, and **Open Log** all share the same outline treatment. Make path rows the folder-picker affordance (inline/ghost button), demote utility actions into quieter icon buttons or a small menu, and keep the action row for backup actions.
- **P1 — Flat default typography:** Segoe UI at nearly uniform weight/size; paths are UI text. Use a clear type ramp (Fluent: 12 caption / 14 body / 18 body large / 20 subtitle), Segoe UI Variable where available with fallback, monospace for paths and the activity log, and stronger label/title contrast.
- **P1 — Boxes inside boxes:** rounded cards containing rounded inputs/buttons. Reduce nested surfaces and corner radii (Fluent uses 4–8px), rely on spacing and hairline rules, and let one or two flat groups carry the layout.
- **P2 — Polish:** hide the progress track when idle; make disabled **Orphaned entries** clearly dimmed/locked with a dependency hint; consider a Light/Dark/System control or icon-only theme toggle with tooltip (reflects the saved `System` default); replace the "Final Fantasy XIV / Backup workspace" slash tagline with a plain descriptor (or version); even out density between the cramped left card and roomy right card (consider moving **Output folder** or **Archive override** out of the stack).
- **P3 — Preference:** optional Mica backdrop; solid brand mark; utility links in a footer/about menu.

**Current code to touch:**

- `src/XivBackup.App/MainForm.cs` builds the whole layout (`Grid`, `Card`, `PathRow`, `AddCheck`) with absolute row/column sizes (`ClientSize = new(1080, 760)`, `MinimumSize = new(920, 720)`), inline fonts, paddings and margins.
- `src/XivBackup.App/ThemePalette.cs` holds the light/dark hex palettes; `ThemeApplier.cs` maps control roles to palette keys and applies the DWM title bar theme.
- Custom painting lives in `ModernControls.cs` (`UiDrawing`, `RoundedSurface`, `BrandMark`, `OptionCheckBox`, `StatusMark`), `ThemeButton.cs`, `ThemeProgressBar.cs`, `ThemedLog.cs`, and the log scrollbar.
- Update banner/header controls are in `MainForm.Updates.cs`.

**Constraints for the implementing agent:**

- Keep Per-Monitor V2 DPI awareness: all custom-drawn geometry must scale through `UiDrawing.Scale`/`DeviceDpi`, never hard-coded pixels (see `AGENTS.md` and `docs/development.md`, Display scaling).
- Preserve theme behavior: default `System` follows Windows at launch with light fallback; explicit Light/Dark persists immediately without saving other unsaved edits; saving settings during a backup preserves `System`.
- Maintain WCAG 2.2 AA contrast for any new palette (body ≥4.5:1, large/UI ≥3:1), visible keyboard focus cues, accessible names, and the polite live status. Palette contrast is covered by tests in `tests/XivBackup.Tests` — update them intentionally with the new palette.
- Use `dotnet run --project tests/XivBackup.UiSmoke -- <scenario>` and the interactive checklist in `docs/ui-smoke-checklist.md` to verify layouts/states, including dark, minimum-size, backup, and update states. Refresh `docs/images/workspace-light.png` and `workspace-dark.png` (referenced by `README.md`) if the visuals change.
- Coordinate with backlog items 1 (history/summary) and 5 (View zoom/scaling): fixed pixel sizes in `MainForm.cs` affect both, so avoid adding new hard-coded layout assumptions that make zoom harder.

**Things to decide in the design pass:** exact non-purple accent and surface ramp for both themes (e.g., FFXIV-inspired gold/amber vs meteor red, keeping contrast); Segoe UI Variable vs Segoe UI fallback based on Windows version; whether to add Mica with graceful fallback; how far to reduce radii/nesting; inline vs ghost Browse behavior; Light/Dark/System control placement; final lower-panel composition (summary vs log vs expandable); whether `MainForm`'s fixed 1080×760 / 920×720 metrics stay; screenshot/test update plan.

**Inspiration:** Windows 11 / Fluent 2 guidance (Segoe UI Variable and type ramp, 12px gutters, 4–8px geometry, Mica for long-lived windows; Microsoft Learn “Design Windows apps” / “Typography in Windows” / “Mica material”); Linear and Raycast for hairline surface ladders, compact density, single accent, and monospace metadata.

## 7. UI motion and reduced-motion feedback

**Status:** Implemented — see [the design](superpowers/specs/2026-12-30-ui-motion-design.md).

**What:** Short, purposeful motion for view switches, activity panel expand/collapse, update notice, control hover/press/focus, dialog entrances, status changes and zoom flash; all of it snaps instantly when Windows animation effects are disabled.

## Considered but not selected

- Scheduled/automatic backups plus a headless CLI (`--backup`, `--verify`; `BackupService` is UI-free and `BackupResult` already has 0/1/2 exit codes, while `LaunchOptions` only accepts `--data-dir`).
- Richer backup inputs (configurable extra files/folders, auto-detect paths) and a preflight preview before running.
- Smaller quality-of-life items such as log retention/cleanup and completion notifications.
