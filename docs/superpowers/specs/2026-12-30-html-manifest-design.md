# HTML/clickable manifest design

## Intent

Every backup that includes the mod manifest should also contain a self-contained `manifest/mods.html` that can be opened directly in a browser. It should present the same inventory data as `manifest/mods.md` and `manifest/mods.json`, make safe website URLs clickable, and remain useful offline without external assets, scripts or network requests.

The user chose **option 1: static HTML/CSS with no script**. There is no client-side search/filter; browser Find is the intended way to locate entries in the page.

## Goals

- Write `manifest/mods.html` alongside `manifest/mods.md` and `manifest/mods.json` whenever `IncludeMods` produces an inventory.
- Render every mod's metadata: name, exact folder, author, version, description, website, collections with enabled state and priority, and status/warning text.
- Include the orphaned entries section only when `IncludeOrphans` is enabled and orphaned entries exist, matching the Markdown behavior; when excluded, show the orphan count as excluded in the summary.
- Make a website clickable only when it is an absolute `http` or `https` URL with a host. Render every other or malformed value as escaped plain text.
- HTML-escape every dynamic value in both text and attribute contexts, including names, folders, authors, versions, descriptions, websites, collection labels, statuses, warnings, and orphan data.
- Produce a complete, deterministic, culture-invariant UTF-8 HTML document with the same generated timestamp formatting as the other manifests.
- Keep styling self-contained in an embedded `<style>` element: no external stylesheets, fonts, images, scripts, or network requests.
- Preserve `manifest/mods.md` and `manifest/mods.json` output byte-for-byte, and keep the backup report unchanged.
- Include the new entry in checksum-manifest coverage and verification, plain and encrypted archive paths, and documentation/fixtures.

## Non-goals

- No search/filter UI, inline or external JavaScript, sorting controls, or interactive behavior.
- No changes to `manifest/mods.md`, `manifest/mods.json`, `manifest/checksums.json`, `manifest/backup-report.txt`, archive encryption format, history, compare/restore scope, retention, themes, zoom, or UI motion.
- No legacy archive backfill or conversion: older backups without `manifest/mods.html` remain valid and verifiable; legacy CRC verification is unchanged.
- No changes to restore mapping: backup manifests remain non-restorable entries for Compare / Restore.
- No external web fonts, icon libraries, images, analytics, or remote CSS.

## Constraints

- `XivBackup.Core` remains UI-free and uses .NET 10 built-ins only; no new packages.
- Generated output is culture-invariant and deterministic for the supplied inventory and timestamp.
- Only intentional fixture changes: add `tests/XivBackup.Tests/Fixtures/Expected/mods.html`, update `Fixtures/Expected/RESTORE.md` to mention the HTML manifest, and update the ZIP entry/checksum expectations in `ArchiveFixtureTests`. `mods.md`, `mods.json`, and `backup-report.txt` fixtures remain unchanged.
- Tests use the custom console runner and temporary synthetic data only. Register every new test in `tests/XivBackup.Tests/Program.cs`.
- Verify with `dotnet build XivBackup.slnx -c Release` (0 warnings/errors) and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.

## Approaches

- **Chosen: static HTML/CSS rendered in Core.** A single `ManifestRenderer.Html` method emits complete semantic HTML with an embedded stylesheet, responsive tables, light/dark system color support, and accessible table markup. It has no script surface, no external dependencies, is easy to diff deterministically, and works when extracted and opened offline.
- **Rejected: static HTML/CSS plus an inline filter script.** A small script could filter rows progressively, but it adds script surface, accessibility/state behavior, and test complexity for a feature that browser Find already covers. The user explicitly selected the no-script option.
- **Rejected: HTML generated from Markdown or a separate templating dependency.** Converting Markdown would risk losing description/escaping control and add parsing fragility; a new dependency conflicts with the no-new-packages constraint.

## Design

### Entry and API

- Add `BackupFormat.ModsHtmlEntry = "manifest/mods.html"` as the format constant.
- Add `ManifestRenderer.Html(Inventory inventory, DateTime generatedAt, bool includeOrphans)`.
- In `BackupService`, when `IncludeMods` scans an inventory, queue `ManifestRenderer.Html(...)` as a required UTF-8 text entry at `manifest/mods.html` alongside the existing Markdown and JSON entries. Because it is a normal payload item, `VerifiedZipWriter` includes it in checksum rendering, write-time verification, encrypted inner archives, and later `BackupVerifier` checks automatically.

### Document structure

The document is a complete UTF-8 HTML page with `lang="en"`, UTF-8 and viewport metadata, `color-scheme` metadata, a `<title>` of `FFXIV Mod Inventory`, and one embedded `<style>` block. The body contains:

1. An `<h1>` heading and a summary list with the same values as Markdown:
   - Generated timestamp using `yyyy-MM-dd HH:mm:ss` with invariant culture.
   - Total mod folders.
   - Warning count.
   - Orphaned Penumbra entries, showing `N (excluded)` when `includeOrphans` is false.
2. A mods section with a semantic `<table>` and `<thead>`/`<th scope="col">` headers: Name, Exact Folder, Author, Version, Description, Website, Penumbra Collections, Status.
   - Empty metadata renders as an empty cell.
   - Multi-line descriptions/warnings keep line breaks as `<br>` after escaping.
   - Collections use the same readable format as Markdown: `Collection (On, Prio N)`, joined with `; `, with the priority formatted invariantly.
   - Status shows `Status` without a warning and `Status: Warning text` when a warning is present.
3. When `includeOrphans && inventory.Orphans.Count > 0`, an orphaned-entries section with the same explanatory sentence as Markdown and a table of Exact Folder / Penumbra Collections. The section is omitted when the flag is false or there are no orphans.

All dynamic text is escaped for `&`, `<`, `>`, `"`, and `'` before inserting line breaks; attributes use the same escaping without `<br>` conversion. No metadata is inserted into CSS or script contexts.

### Safe website links

- Trim surrounding whitespace and accept only values that parse as an absolute URI with scheme `http` or `https` (case-insensitive) and a non-empty host; reject control characters.
- Render accepted URLs as `<a href="...">` with the HTML-escaped URI, the escaped display text, `target="_blank"`, and `rel="noopener noreferrer"`.
- Render every other non-empty value as escaped plain text with no anchor; empty values remain empty cells. This rejects `javascript:`, `data:`, `file:`, `ftp:`, protocol-relative, relative, and malformed URLs.

### Self-contained styling and accessibility

- Embed all CSS in a `<style>` element using system font stacks, no `url(...)`, no `@import`, and no external assets.
- Provide readable light and dark palettes with `@media (prefers-color-scheme: dark)`, accessible link/status contrast, visible focus styling, and responsive table wrappers with horizontal scrolling on narrow screens.
- Use semantic headings, a summary list, table headers with `scope="col"`, and print-friendly rules. No script elements are emitted.

### Determinism and culture independence

- Use the existing invariant timestamp formatter for generated timestamps.
- Format all counts and priorities with `CultureInfo.InvariantCulture`; fixed labels/headings remain constant English strings.
- Output depends only on the inventory values, `includeOrphans`, and generated timestamp; no current culture, time zone, random state, or environment-dependent assets affect the markup.

### Verification and fixtures

- Add tests for:
  - Full metadata rendering and HTML escaping in text/attribute contexts, including description and warnings.
  - Safe `http`/`https` link creation and rejection of unsafe/malformed schemes, attribute escaping in URLs, and plain-text fallback.
  - Orphan section on/off behavior and summary exclusion text.
  - Culture independence across cultures (for example `th-TH` and `de-DE`).
  - Self-contained output with no scripts, external links/assets, `url(...)`, or `@import`.
  - Archive fixture output: `manifest/mods.html` is present, represented in the checksum manifest, has matching length/SHA-256, and matches the new expected `mods.html` fixture after normalizing the generated timestamp.
- Update `ArchiveFixtureTests` expected ZIP entry and checksum lists to include `manifest/mods.html`; keep `mods.md`, `mods.json`, and `backup-report.txt` assertions unchanged.
- Assert regular and encrypted service archives contain and checksum the new entry; existing legacy archive verification tests continue to pass unchanged because legacy checks do not require a specific manifest set.
- Update `RestoreGuide.md` and its expected fixture to mention `manifest/mods.html`; update `docs/user-guide.md`, `README.md`, `docs/development.md`, `docs/backlog.md`, and the app's mod-manifest option detail. Existing `mods.md`, `mods.json`, and `backup-report.txt` expected fixtures stay byte-for-byte unchanged.
