# HTML mod manifest ledger redesign design

## Intent

Make `manifest/mods.html` feel like a deliberately designed offline reference page instead of a wide spreadsheet. Someone restoring or auditing a backup should be able to scan mod names, exact folders, authors, versions, descriptions, websites, Penumbra collection state and warnings at laptop and narrow widths without horizontal scrolling, search or narrow the list quickly, and print a clean linear copy.

The user chose **the structured ledger layout** over a responsive table or a card grid. The page keeps XivBackup's neutral paper/graphite surfaces and plum accent (`#6F3A78` light, `#DCA8E8` dark), with a clear title block, summary metrics and one calm entry per mod. It remains a single self-contained HTML document with inline CSS and **one small inline vanilla-JS script** for live search and a **Warnings only** toggle. Without JavaScript every entry still displays and the filter controls stay hidden. Motion is limited to short CSS transitions and a subtle entry reveal, disabled under `prefers-reduced-motion`.

Design read: an offline backup reference for FFXIV mod users, read as a quiet technical ledger with editorial typography, neutral surfaces, a single plum signal and restrained motion.

## Goals

- Replace the 8-column, `72rem`-minimum table with a responsive structured ledger that never requires horizontal scrolling.
- Give the page a deliberate visual identity aligned with XivBackup: neutral paper/graphite palette, plum accent, typographic contrast between display/body text and monospace exact folders, versions and timestamps, and restrained status/warning/collection treatments.
- Preserve every existing value and section: every mod in the same order with Name, Exact Folder, Author, Version, Description, Website, Penumbra Collections and Status/warning; generated timestamp; summary counts; orphaned entries only when `includeOrphans` is true and orphans exist, with the `(excluded)` summary state when off.
- Add accessible live search over mods and orphan entries plus a **Warnings only** filter, implemented as progressive enhancement so the page remains fully readable without JavaScript.
- Add restrained CSS transitions/animations honoring `prefers-reduced-motion: reduce`.
- Keep all metadata HTML-escaped in text and attribute contexts, including line breaks in descriptions and warnings. Keep the safe-link rule unchanged: only absolute `http`/`https` URLs with a host become links; everything else remains escaped plain text. Keep `target="_blank"` and `rel="noopener noreferrer"`.
- Keep the generated HTML deterministic and culture-invariant. Add tests for the new structure, content, security, filter hooks, accessibility-oriented styling and self-contained contract.
- Support light/dark via `prefers-color-scheme`, narrow widths, print, visible keyboard focus and WCAG 2.2 AA contrast.

## Non-goals

- No changes to `ManifestRenderer.Html(Inventory inventory, DateTime generatedAt, bool includeOrphans)`, `BackupService`, `BackupFormat.ModsHtmlEntry` (`manifest/mods.html`), checksum coverage, verification, encryption, compare/restore, retention or UI motion.
- No changes to `manifest/mods.md`, `manifest/mods.json` or `manifest/backup-report.txt` content or fixtures.
- No external scripts, script files, libraries, fonts, images, icons, network requests, `@import`, `url(...)`, `<link>`, `<img>`, `<iframe>`, `<object>` or `<embed>`.
- No JavaScript beyond search/filter/clear/status behavior: no sorting, editing, persistence, analytics, cookies, `localStorage`, history manipulation, network calls, `eval`, `innerHTML`, or dynamic HTML generation from metadata.
- No changes to `XivBackup.Core`'s public API or new dependencies.
- No unrelated app/UI redesign, screenshots or backlog work.
- No automatic rewriting of older backups.

## Anti-goals

- A blue GitHub-style table, a wide horizontal-scroll wrapper, or a table-to-card CSS trick with hidden headers.
- Dense wall-of-text output where metadata fields run together without labels.
- Decorative gradients, glass effects, stock imagery, emoji icons, heavy shadows or distracting animation.
- Color as the only way to distinguish status, warning, enabled/disabled collections or excluded orphan state.
- Removing or truncating any existing mod metadata to fit a layout.
- Hiding content or showing non-functional controls when JavaScript is disabled or fails.
- Building DOM from metadata strings or putting untrusted text into attributes/CSS/scripts.

## Constraints

- `src/XivBackup.Core` remains UI-free, .NET 10 built-ins only, no new packages.
- The renderer keeps the existing signature and archive entry name. `BackupService` continues writing it as a required payload entry, so checksum coverage/verification and encrypted inner archives automatically include the final bytes.
- All dynamic values come from the `Inventory` and `generatedAt`; static labels, CSS and the inline script are fixed strings. No current culture, timezone, random state, environment probe or generated identifiers from user data affect output.
- Escaping uses the existing HTML escape rules (`&`, `<`, `>`, `"`, `'`) with `\r\n`, `\r` and `\n` as `<br>` only in text contexts. Attributes never receive `<br>`. Dynamic metadata is never interpolated into the script, CSS, `class` names or IDs.
- The single inline script is static and deterministic. The CSP meta tag permits only inline styles/scripts and blocks all network/other loads: `default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'`.
- Only intentional fixture changes: `tests/XivBackup.Tests/Fixtures/Expected/mods.html`; and `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md` only if `RestoreGuide.md` wording changes for the HTML manifest. Keep other expected manifests/reports untouched.
- Tests use the custom console runner in `tests/XivBackup.Tests`; register any new test in `tests/XivBackup.Tests/Program.cs`. Synthetic data only. Automated tests verify the JS contract statically; JavaScript behavior is checked manually in a browser during verification.

## Approaches

- **Chosen: structured ledger with inline CSS and one progressive-enhancement inline script.** A header with brand lockup, title, tagline and summary, a filter bar, then a semantic ordered list of mod entries. Each entry has a heading and status badge, a labeled field grid (Exact Folder, Author, Version, Website, Description, Penumbra Collections) and an optional warning callout. The tiny inline script filters entries by text and warning state, updates a polite result count and clears filters. Entries stack naturally on narrow screens, wrap long values and print in source order. This satisfies scannability, density for hundreds of mods, self-containment and deterministic fixture output.
- **Rejected: responsive semantic table.** A consolidated table can stay tabular on desktop and convert rows to labeled cards below a breakpoint, but it remains tighter at laptop widths, depends on CSS `data-label`/pseudo-content for narrow screens, and would keep the old table structure that the redesign is meant to move away from.
- **Rejected: two-column card grid.** Visually strong for short entries, but long descriptions create uneven rows, reading order zig-zags, and large inventories become slower to scan than a single linear ledger.
- **Rejected: no script (original manifest design).** The user explicitly asked for search/filter in this redesign. A small inline script offers live filtering while keeping the no-script fallback fully readable.
- **Rejected: external filter script or framework.** Adds resource/dependency/network surface, breaks single-file offline use and would require the self-contained contract to allow external resources.

## Design

### Document structure

Emit a complete UTF-8 document with: `lang="en"`, `<meta charset="utf-8">`, viewport, `color-scheme` (`light dark`), the CSP meta tag above, `<title>FFXIV Mod Inventory</title>`, one inline `<style>` block, and one inline `<script>` at the end of `<body>` (no `src`, no `type="module"`). No inline `style` attributes, event-handler attributes, other scripts or external references.

Body landmarks and outline:

1. `<header class="page-header">`
   - A compact brand lockup: a pure-CSS square brand mark containing `XB` with `aria-hidden="true"`, beside the eyebrow text `XivBackup`.
   - `<h1>FFXIV Mod Inventory</h1>` (exact text preserved) and a short static tagline: `A self-contained reference for the mod folders and Penumbra collections in this backup.`
   - `<dl class="summary">` with four items in the existing order and exact labels/values:
     - `Generated` -> timestamp via existing `Stamp(generatedAt)` (`yyyy-MM-dd HH:mm:ss`, invariant). Keep the literal `<dt>Generated</dt><dd>...</dd>` structure so the current fixture normalizer continues to work.
     - `Total mod folders` -> `inventory.TotalFolders`
     - `Warnings` -> `inventory.WarningCount`
     - `Orphaned Penumbra entries` -> `inventory.Orphans.Count`, with ` (excluded)` when `includeOrphans` is false.
   - Add deterministic state classes on summary items where helpful (for example a non-zero warning count and an excluded orphan count); text remains the source of truth.
2. `<main>` wrapping the header, filter bar and content sections (one `<main>` landmark).
3. **Filter bar** between the summary and the Mods section, hidden without JS (details below).
4. Mods `<section aria-labelledby="mods-heading">` with `<h2 id="mods-heading">Mods</h2>`.
   - If there are mods: an ordered list `<ol class="mod-list" id="mod-list">` (order preserved), one `<li>` per mod containing `<article class="mod-entry">`.
   - If there are no mods: a visible empty-state paragraph such as `No mod folders were found in this backup.` instead of an empty list.
5. Orphans section, emitted only when `includeOrphans && inventory.Orphans.Count > 0`: `<section aria-labelledby="orphans-heading">` with the same `<h2>Orphaned Penumbra Entries</h2>` and introductory sentence as today, followed by a semantic `<ul class="orphan-list">` of compact ledger rows (exact folder in monospace + collection chips). No `<table>` held over from the old design.

Headings descend `h1` -> `h2` -> per-mod `h3`; no heading levels are skipped.

### Mod entry anatomy

Each mod entry is a flat surface card/row with generous internal rhythm, not nested cards:

- **Heading row**: `<h3>` containing the mod name (placeholder `Unnamed mod` when blank), and a status badge aligned at the end. The badge is a small bordered tag showing the exact `Status` text (placeholder `Not provided` when blank); prefix with visually hidden `Status: ` for screen readers.
  - Badge tone is deterministic: warning tone when `Warning` is non-empty; success tone when `Warning` is empty and `Status` is `OK` (ordinal ignore case); neutral tone for any other status. Tone never replaces the status text. Add a deterministic `data-warning="true"` attribute on entries with warnings (or an equivalent static class hook) for the Warnings only filter; the script must not infer warnings from untrusted text.
- **Warning callout** (only when `Warning` is non-empty): placed directly after the heading row so it is visible before scanning details. Shows a `Warning:` label followed by the escaped warning text, preserving line breaks and ordinary wrapping.
- **Fields** in one `<dl class="fields">`, each wrapped in a `<div class="field field--...">` with `<dt>` label and `<dd>` value:
  - `Exact Folder` — monospace, wraps long folder names (`overflow-wrap: anywhere`); preserves exact value.
  - `Author` — ordinary text.
  - `Version` — monospace; preserves exact value.
  - `Website` — safe link or escaped plain text per the safe-link rule; long URLs wrap. Links use `<a class="website-link" href="..." target="_blank" rel="noopener noreferrer">...</a>` with the trimmed URL as display text, matching today's safe-link behavior.
  - `Description` — full-width block below the compact facts; preserves line breaks as `<br>` and wraps long text/words. Line length is visually constrained for readability.
  - `Penumbra Collections` — full-width block of compact chips. Each collection is a `<li>` containing the collection name, enabled state `On`/`Off` and `Prio N` with the exact readable wording `Name (On, Prio N)` / `Name (Off, Prio N)` (priority invariant). Chips wrap in a list; large collection sets grow vertically instead of causing horizontal scroll. Use separate inner spans/classes for state if useful for restrained styling, while keeping punctuation and readable text intact, plus a deterministic state class (`On` vs `Off`). An empty collection list shows a clear placeholder (`Not in any Penumbra collection`).
- **Placeholders**: blank values render visible, accessibility-safe text rather than empty elements: `Unnamed mod` for blank Name, `No description` for blank Description, and `Not provided` for blank Author, Version, Website or Status. Exact Folder always comes from inventory but falls back to `Not provided` if blank. Placeholders use a muted `.empty` style and are not styled like real values.
- **Collections/orphans**: use the same collection-chip renderer for mods and orphan entries so enabled/priority display is consistent. Each orphan row shows the exact folder in monospace and its collection chips; an orphan with no collections shows the collection placeholder. The orphan section remains entirely absent when the flag is off or there are no orphans.

### Search and filter behavior

The filter bar is a `<div class="filter-bar" role="search" aria-label="Filter inventory">` (not a `<form>`, so Enter cannot reload the file) containing:

- Visible `<label for="inventory-search">Search mods</label>` and `<input type="search" id="inventory-search" class="search-input" autocomplete="off" spellcheck="false">` with a helpful placeholder (for example `Name, folder, author, collection…`). No metadata is placed in attributes beyond static UI copy.
- A native checkbox `<input type="checkbox" id="warnings-only" class="filter-checkbox">` with visible `<label for="warnings-only">Warnings only</label>`.
- A real `<button type="button" class="clear-button" id="clear-filters">Clear</button>` (accessible name `Clear search and filters`).
- A visible result status `<p class="filter-status" id="filter-status" role="status" aria-live="polite" aria-atomic="true"></p>`.
- A hidden empty-state paragraph `<p class="filter-empty" id="filter-empty" hidden>No entries match the current filters.</p>` placed after the filter bar (or inside the content area) so it is announced/visible when zero entries match.

Progressive enhancement:

- CSS hides `.filter-bar` by default (`.filter-bar { display: none; }`) and shows it only after the inline script adds `class="js"` to `<html>` (`html.js .filter-bar { display: block; }`). No-JS users see the full manifest with no dead controls. The script runs at the end of `<body>`, adds the class and wires listeners immediately.
- Search matching: trim and split the query on whitespace into terms; a mod/orphan matches when **every** term appears as a case-insensitive substring across its searchable values (entry heading name, Exact Folder, Author, Version, Website display text, Description, collection names/states/priorities, status and warning text). Empty query matches all. Build a lowercased search index once per entry from DOM text nodes of those fields; never use `innerHTML`.
- Warnings only: shows only mod entries with a non-empty warning (`data-warning="true"`); non-warning mods and all orphan entries/orphan section are hidden while the toggle is on. Search and Warnings only combine with AND. Summary counts remain unchanged (they describe the whole backup, not the filtered view).
- DOM behavior: filter results by toggling the `hidden` attribute/property on each `<li>` (mods and orphans) and hiding the orphan section when it has no visible entries under the active filters. Use `hidden` rather than only opacity/CSS classes so screen readers and keyboard navigation skip filtered-out entries. Show the filter empty-state only when zero mods and zero orphans match; when there are no mods at all (zero-mod inventory), the normal zero-mod empty state remains. When search is active and the orphan section has visible matches, keep the orphans section visible even if all mods are filtered out, and vice versa.
- Result status copy (set with `textContent`, no HTML): concise, grammatical counts. Default unfiltered text reports the full visible totals (for example `Showing all 142 mods and 5 orphaned entries`; omit orphans when the section is absent/excluded or empty). Filtered text reports visible out of total (for example `Showing 4 of 142 mods and 1 of 5 orphaned entries`; omit orphan counts when no orphan section exists). Default initial text is set on load. The live region announces updates as the user types/toggles.
- Clear button resets the search value and unchecks Warnings only, re-applies the filter and status, and returns focus to the search input. Pressing `Escape` inside the search input clears the search text (keeping Warnings only unchanged) and re-applies filters; focus stays in the input. `Clear` remains enabled (safe no-op when already empty) so focus is never stranded on a disabled control.
- Print always prints the complete unfiltered manifest: `@media print` hides the filter bar, filter status and filter empty state, and overrides `[hidden]` on mod/orphan list items so filtered-out entries print too.

Script safety contract:

- One inline `<script>` in the generated document, no `src`, no imports, no external calls. Use only DOM APIs: `getElementById`, `querySelectorAll`, `addEventListener`, `textContent`, `hidden`, `classList`, `value`, `checked`, `test`. No `innerHTML`, `outerHTML`, `insertAdjacentHTML`, `document.write`, `eval`, `Function`, `fetch`, `XMLHttpRequest`, `WebSocket`, `localStorage`, `sessionStorage`, `document.cookie` or `location` changes.
- Script text is a static C# raw string constant emitted verbatim (with invariant line endings via existing `StringBuilder.AppendLine`); no metadata or runtime values are interpolated, so output stays deterministic and culture-invariant.

### Visual direction and CSS tokens

Use inline CSS driven by custom properties. All color, typography, spacing, radius, motion and layout values should come from a small token set rather than repeated literals. Use no `!important`, no inline styles, no unused selectors, and no component selectors deeper than a compact component boundary.

**Palette** (aligned with the app's `ThemePalette`, plus derived semantic badge/callout surfaces):

| Token | Light | Dark | Use |
| --- | --- | --- | --- |
| `--bg` | `#F5F4F1` | `#161615` | Page canvas |
| `--surface` | `#FFFFFF` | `#1E1E1C` | Summary strip, filter bar and mod/orphan entries |
| `--well` | `#FAF9F7` | `#252422` | Code/collection chips, search input and subtle inset fills |
| `--ink` | `#1C1B19` | `#F3F1EC` | Primary text |
| `--muted` | `#636059` | `#B4AFA6` | Labels, placeholders, secondary text |
| `--border` | `#E2DFD9` | `#302E2B` | Hairline dividers and card outlines |
| `--border-strong` | `#8A857B` | `#888379` | Badge/chip/input/button outlines |
| `--accent` | `#6F3A78` | `#DCA8E8` | Brand mark, links, focus ring, checked controls, section accent |
| `--primary-text` | `#FFFFFF` | `#1C1020` | Text on accent fill |
| `--accent-hover` | `#5E3065` | `#E8C2F2` | Link hover/focus accent |
| `--ok-text` / `--ok-bg` / `--ok-border` | `#1E6B47` / `#EEF6F1` / `#B7D9C8` | `#84D6A7` / `#17271F` / `#2F5C44` | OK badge |
| `--warn-text` / `--warn-bg` / `--warn-border` | `#7A5200` / `#FBF4E3` / `#E2CDA0` | `#EDCF7B` / `#2B2416` / `#6B5525` | Warning badge/callout |
| `--neutral-bg` | `#EFECE7` | `#2B2A27` | Neutral status badge fill |

Dark values are set inside `@media (prefers-color-scheme: dark)` on `:root`. Text pairs must meet WCAG AA (4.5:1 body text including muted/placeholders, badges, links, input text, clear button text and warning text; 3:1 for focus rings and meaningful UI outlines). Verified pairs include light ink/bg 15.65:1, muted/surface 6.27:1, accent/surface 8.23:1, ok/ok-bg 5.87:1, warn/warn-bg 6.31:1; dark ink/surface 14.79:1, muted/surface 7.65:1, accent/surface 8.59:1, ok/ok-bg 9.03:1, warn/warn-bg 10.11:1; accent focus rings exceed 7:1 in both themes. Inputs use `--well` with `--ink` text and a `--border-strong` outline; placeholder text uses `--muted` on `--well` (light 5.96:1, dark 7.11:1). Do not rely on `--border` for focus or essential control boundaries.

**Typography**:

- System sans stack: `"Segoe UI Variable Display"`/`"Segoe UI Variable Text"` with `"Segoe UI", system-ui, -apple-system, sans-serif` fallbacks, matching the app's native Windows character. No external font loads.
- Monospace stack: `"Cascadia Mono", "Consolas", ui-monospace, "SFMono-Regular", Menlo, monospace` for exact folders, versions, timestamp and small technical labels.
- One clear scale: bold display title (`clamp(2rem, 4vw, 3rem)`, tight line-height), modest section headings, 0.7–0.8rem uppercase letter-spaced field labels, readable 0.95–1rem body text with line-height ~1.5–1.6, and smaller tabular numerals for metrics. Limit description line length to roughly 65–75 characters with `max-width`.

**Layout and surfaces**:

- `body` uses `--bg`, `--ink` and fluid padding; `main` is centered with `max-width` around `72rem` and comfortable vertical spacing.
- Header is on the page canvas (not a boxed hero): brand lockup, title, tagline, then a single flat summary strip divided by hairlines into four metric cells. The strip is responsive (four columns on desktop, two on medium/narrow, one or two at very small widths) and wraps timestamps/counts without overflow.
- Filter bar is a single flat `--surface` strip with hairline border, matching the summary strip. Desktop: label + search input, Warnings only checkbox, Clear button and result status arranged in a compact wrapping row/grid; narrow: controls stack with full-width search input. No sticky positioning. Controls use visible labels, 2px accent focus rings, at least 24px target height (search input/button ~40px), and clear checked/unchecked/disabled-free states.
- Mods use a single-column ledger of flat `--surface` entries with 1px `--border`, modest radius (about 8–10px), and consistent spacing — no shadows, gradients or nested cards. Mod entries are separated by vertical gaps (or an equivalent hairline ledger rhythm), not stripe colors.
- Entry fields use CSS grid areas: desktop row 1 has Exact Folder (widest), Author and Version; Website spans the full row below; Description and Penumbra Collections span full width. Below the single tablet/narrow breakpoint (around 48rem), all fields stack to one column in logical order. Chips and long values wrap; no element has a fixed width that can cause page overflow.
- Use CSS-only long-text defenses (`min-width: 0`, `overflow-wrap: anywhere`, `word-break` only if needed) so long folder names, URLs, collection names, warnings and CJK/emoji text never widen the page.

**Motion** (all gated behind `@media (prefers-reduced-motion: no-preference)`):

- Tokenized short durations/easing (for example `--motion-fast: 140ms`, `--motion-slow: 180ms`, `--ease: cubic-bezier(0.2, 0, 0, 1)`).
- Interactive transitions (~140ms) for link color/underline, chip border/background, input/button border/background and focus ring color. No layout/height animations.
- One subtle entry reveal on initial render and when filtering reveals entries: opacity 0 → 1 plus translateY 2px → 0 over ~180ms using transform/opacity only. No stagger, looping, bounce or attention-seeking animation.
- Under `prefers-reduced-motion: reduce`, none of these rules apply (no transitions/animations). Print disables animations. No CSS `scroll-behavior` animation.

**Focus, links and controls**:

- Links are always underlined (not color alone), use `--accent`, get a visible hover emphasis, and have a 2px `:focus-visible` outline in `--accent` with at least 2px offset. Link hit areas meet at least 24px height.
- Search input, checkbox and Clear button are native controls with visible labels, focus-visible outlines, and `accent-color: var(--accent)` on the checkbox. The search input's placeholder is supplementary; the label is always present, not placeholder-only. No custom ARIA widgets are needed.

### Responsive and print behavior

- One documented responsive breakpoint (about `48rem`) switches the summary, filter bar and field grids to compact layouts; no component-specific magic breakpoints. The page must work down to 320px CSS width and at 200% zoom without horizontal page scroll.
- `@media print` comes last and prints a clean white paper version independent of color scheme: white background, black ink, dark muted text, black/neutral borders, transparent badge/callout fills with visible borders, black underlined links, no brand-mark decoration if it wastes ink (or black-on-white equivalent), no page shadow/max-width constraints, and no filter controls/status/empty-state message. Override `[hidden]` for mod/orphan list items so every entry prints regardless of the current filter. All actual content — header, summary, every mod entry and orphans — prints; nothing else is hidden. Use `@page` margins, sensible print type sizes, `break-inside: avoid` on short entries/badges/callouts, and `break-after: avoid` on headings so entries do not split awkwardly where avoidable. Long entries may still flow across pages rather than clipping.

### Accessibility requirements

- One `<h1>`, one `<main>`, named sections via `aria-labelledby`, proper `h2`/`h3` order, ordered list for mods, unordered lists for chips/orphans, and `<dl>/<dt>/<dd>` pairs for labeled fields.
- Status is conveyed by visible text (`OK`, `Warning`, `Not provided`, and the `Warning:` callout prefix), not color alone. Collection enabled state is visible as `On`/`Off` text. Orphan `(excluded)` is text in the summary.
- Decorative brand mark is `aria-hidden="true"`; no focusable noninteractive elements, no duplicated/empty link names, no `aria-hidden` on meaningful content.
- Search controls have programmatic labels; the search field is a native search input; the result status is a polite live region; filter changes use `hidden` so off-screen entries are removed from the accessibility tree; the empty state is plain visible text; Clear moves focus to search; Escape clears search without trapping focus.
- Focus-visible outline appears on every interactive control in both themes; colors meet the contrast table above.
- Page remains readable without CSS (semantic order still makes sense), without JavaScript (all entries visible, controls hidden) and in forced-colors mode: use borders/text rather than backgrounds alone for status/callouts and ensure native controls remain visible.

### Security, escaping and determinism

- Reuse the existing escaping helpers for every dynamic value. Metadata must never break out of text, attribute, class or comment contexts; dynamic metadata is never interpolated into CSS, JavaScript, `class` names or IDs. CSP further blocks network/external loads.
- Keep the exact safe-link parser: trim surrounding whitespace; reject control characters; require absolute URI with `http`/`https` scheme and non-empty host; emit escaped trimmed URL in both `href` and text with `target="_blank"` and `rel="noopener noreferrer"`; otherwise render escaped plain text using the line-break-preserving text helper. Empty website renders the placeholder, not an empty link.
- Counts, priorities and timestamp use invariant formatting. No GUIDs, random values, current time or culture-dependent casing/order. Static IDs are limited to fixed anchors/controls (`mods-heading`, `orphans-heading`, `inventory-search`, `warnings-only`, `clear-filters`, `filter-status`, `filter-empty`, `mod-list`); per-entry hooks are deterministic `data-warning` values/classes, never metadata text. If unique per-entry IDs become necessary they use the deterministic 1-based index.
- Output depends only on the public inputs and the code; identical inputs and cultures produce identical strings, including the static script text.

### Tests and fixtures

Extend `tests/XivBackup.Tests/RenderingTests.cs` (and register new tests in `Program.cs`):

- **Structure and hierarchy**: output contains `<title>FFXIV Mod Inventory</title>`, exact `<h1>FFXIV Mod Inventory</h1>`, `<main>`, both section headings when applicable, `<ol class="mod-list"` with per-mod `<article class="mod-entry">`, `<dl class="fields">` labels (`Exact Folder`, `Author`, `Version`, `Website`, `Description`, `Penumbra Collections`), status badge, and deterministic order for multiple mods. Assert no `<table`, no `72rem` min-width table wrapper, no inline style attributes and no event-handler attributes.
- **Summary data**: exact Generated timestamp, Total mod folders, Warnings and Orphaned Penumbra entries values (including `N (excluded)` when `includeOrphans` false and `N` when true); counts and labels present once as summary metrics.
- **Escaping**: update existing metadata test for the ledger markup; assert every malicious string appears only escaped in its field/badge/warning/collection/orphan position, descriptions and warnings keep `<br>`, and no injected tags/attributes/scripts appear. Include quotes, `&`, `<`, `>`, `'`, newline and unsafe website payloads. Include a malicious value containing `</script>` and confirm it cannot break out/inject into the inline script (metadata is never inside script).
- **Safe links**: update anchor expectations for the new class/markup; assert valid trimmed `http`/`https` links with `target="_blank" rel="noopener noreferrer"` and escaped `&`; assert all unsafe/malformed/whitespace URLs and control characters render plain escaped text with no website anchor; empty website shows placeholder. Note the page has no other `<a href>` elements, so tests can continue asserting zero anchors for unsafe URLs.
- **Collections and placeholders**: exact `Name (On, Prio N)` / `Name (Off, Prio N)` wording for multiple collections, `On`/`Off` text present, state classes, empty collection placeholder, blank Author/Version/Website/Description/Name placeholders, and empty-inventory state with no orphan section.
- **Orphans**: section/heading/intro/list only when both flag true and orphans exist; orphan folder and collection chips escaped; summary `(excluded)` when flag off; absent when no orphans even with flag on.
- **Filter contract**: filter bar is present with role/search label, search input + `Search mods` label, Warnings only checkbox + label, Clear button, polite status live region and hidden empty state; entries with warnings carry `data-warning="true"` and entries without warnings do not (or `"false"`). CSS hides `.filter-bar` by default and shows it under `html.js .filter-bar`. Inline script is exactly one `<script>` with no `src`/`type="module"`, adds the `js` class, and contains the expected hooks/behaviors (search id, warnings-only id, clear id, status id, hidden-based filtering) while containing none of the banned sinks (`innerHTML`, `outerHTML`, `insertAdjacentHTML`, `document.write`, `eval`, `Function`, `fetch`, `XMLHttpRequest`, `WebSocket`, `localStorage`, `sessionStorage`, `document.cookie`, `location`). Verify print CSS re-shows filtered list items and hides filter controls/status/empty state.
- **Culture invariance and determinism**: th-TH and de-DE produce identical HTML; repeated calls produce identical output; timestamp format and large priority/count remain invariant (no localized digits).
- **Self-contained**: intentionally update the old no-script assertion to allow exactly one inline `<script>`; keep forbidding any external/network/resource tokens (`<link`, `@import`, `url(`, `src=`, `<img`, `<iframe`, `<object`, `<embed`, additional `<script` tags). Assert the CSP meta tag is present with `default-src 'none'`, no external/network references in head or CSS resources, and safe links are the only http(s) strings in the body.
- **Theme/accessibility contract**: assert CSS includes light tokens (`#6F3A78`), dark `prefers-color-scheme` overrides (`#DCA8E8`), responsive and print media queries, visible `:focus-visible` outline, motion gated by `prefers-reduced-motion` (no top-level `transition`/`animation`/`@keyframes` outside the no-preference media block), and contrast ratios for the defined text/background token pairs meet WCAG AA (compute from parsed CSS tokens or an equivalent test-owned palette table kept in sync with the spec).
- **Archive fixture**: update `tests/XivBackup.Tests/Fixtures/Expected/mods.html` intentionally (generated from the renderer, normalized timestamp). Keep `ArchiveFixtureTests` normalizing the generated timestamp (the `<dt>Generated</dt><dd>...</dd>` substring remains stable); `mods.md`, `mods.json`, `backup-report.txt` assertions/fixtures stay unchanged. `RESTORE.md` fixture changes only if its "Exact Folder column" wording is refreshed. Keep encryption/archive coverage assertions; `manifest/mods.html` continues to be checksummed and included in encrypted inner archives (`EncryptionTests` `<h1>` assertion still passes if unchanged).

### Documentation

- `docs/development.md` HTML manifest section: describe the structured ledger, inline search + Warnings only progressive enhancement, CSP, light/dark/print CSS and the single-inline-script self-contained contract instead of "responsive semantic tables".
- `docs/user-guide.md` and `README.md`: refresh the HTML manifest wording to mention that `manifest/mods.html` opens offline with a search box and Warnings only filter alongside clickable website links.
- `src/XivBackup.Core/RestoreGuide.md`: update only the wording that calls the HTML manifest's field an "Exact Folder column" (for example, "`Exact Folder` column in `manifest/mods.md` or `Exact folder` field in `manifest/mods.html`"); refresh `Fixtures/Expected/RESTORE.md` to match if changed. Do not claim search exists inside `RESTORE.md` unless it reads naturally in the existing sentence.

## Verification

- `dotnet build XivBackup.slnx -c Release` with 0 warnings and 0 errors.
- `dotnet run --project tests/XivBackup.Tests -c Release --no-build` with all tests passing.
- Generate a representative `manifest/mods.html` (fixture plus a synthetic multi-mod inventory with warnings, empty fields, long text/URLs and many collection chips) and inspect it in a browser: light and dark mode, desktop (~1280/1440px), laptop (~1024px), narrow mobile (~360px), 200% zoom/no horizontal scroll, keyboard Tab focus on search/checkbox/Clear/links, and print preview (all entries print even when filtered; content readable, no clipped fields, sensible page breaks). Confirm no network requests occur (console/network check; CSP should block any).
- Exercise search (single/multiple terms, case-insensitivity, matching descriptions/folders/collections/orphans, zero matches empty state), Warnings only, combined filters, Clear, Escape, live status announcements, no-JS fallback (controls hidden, all entries visible) and reduced-motion emulation (no transitions/animations).
- Verify `manifest/mods.html` in a generated backup ZIP still matches checksum entries and is present in encrypted backup payloads through the existing tests.
