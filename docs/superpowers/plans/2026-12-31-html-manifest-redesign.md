# HTML Mod Manifest Ledger Redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the wide HTML mod manifest table with a polished, responsive, self-contained ledger with accessible search and a Warnings only filter, preserving every existing value, security rule, and deterministic guarantee.

**Architecture:** Keep `ManifestRenderer.Html(Inventory, DateTime, bool)` and `BackupFormat.ModsHtmlEntry` unchanged. Rewrite `src/XivBackup.Core/ManifestRenderer.Html.cs` to emit a semantic header/summary, a progressive-enhancement filter bar, an ordered ledger of `<article>` mod entries with labeled fields/chips, and conditional orphan rows, styled by one inline CSS token set and one static inline JS script. Update intentional fixtures and docs, extend the custom console tests, and verify manually in a browser.

**Tech Stack:** C# 13 / .NET 10 (`System.Text.StringBuilder`, invariant culture), HTML5, CSS custom properties/media queries, one small vanilla-JS inline script. No packages or external assets.

**Spec:** `docs/superpowers/specs/2026-12-31-html-manifest-redesign-design.md`

## Global Constraints

- Keep `public static string Html(Inventory inventory, DateTime generatedAt, bool includeOrphans)` and `manifest/mods.html` unchanged.
- Do not touch backup behavior, encryption, compare/restore, UI motion, or `mods.md` / `mods.json` / `backup-report.txt` content or fixtures.
- No external resources or network requests: no external `<script src>`, `<link>`, `@import`, `url(...)`, `<img>`, `<iframe>`, `<object>`, `<embed>`, external fonts or images. Exactly one inline `<style>` and one inline `<script>`.
- Escape all dynamic metadata; safe-link rule unchanged: trimmed absolute `http`/`https` URL with non-empty host and no control chars only; `target="_blank" rel="noopener noreferrer"`; everything else escaped plain text.
- Deterministic, culture-invariant output; same timestamp format `yyyy-MM-dd HH:mm:ss` invariant; keep `<dt>Generated</dt><dd>...</dd>` substring stable for `ArchiveFixtureTests`.
- No JS sinks from metadata; script is a static C# raw string constant. CSP meta: `default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'`.
- Use only custom console tests registered in `tests/XivBackup.Tests/Program.cs`; no live FFXIV/mod folders.
- Commit after each task; final verification is `dotnet build XivBackup.slnx -c Release` (0 warnings/errors) and `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all pass), plus browser checks.

## Review Focus

- Malicious metadata containing `</script>`, quotes, `&`, angle brackets, newlines and unsafe URLs must stay escaped in its field and never reach script/CSS/attribute contexts; covered by `ManifestHtmlRendersAndEscapesMetadata`, `ManifestHtmlLinksOnlySafeHttpUrls`, and the script-safety assertions in `ManifestHtmlFilterAndScriptContract`.
- Odd status values (blank, lowercase `ok`, custom status with/without warning) must show the exact text with the deterministic badge tone, not drop status or infer warnings from text; covered by `ManifestHtmlStatusBadgesAndPlaceholders`.
- No-JS and filtered print paths must still show every entry while hiding dead controls; covered by static CSS/markup assertions in `ManifestHtmlFilterAndScriptContract` and browser checks.
- Long unbroken folders, URLs, collection names and warning text must wrap without horizontal overflow at 320px/200% zoom; covered by wrapping-token assertions in `ManifestHtmlThemeAccessibilityContract` and browser checks.
- Zero matches, orphan-only matches, and Warnings only hiding orphans/sections must not leave stale counts or lose entries; covered by script hooks/CSS assertions in `ManifestHtmlFilterAndScriptContract` and manual browser interaction checks.

---

### Task 1: Ledger markup, styling, escaping, placeholders, orphans and base fixture

**Files:**
- Modify: `src/XivBackup.Core/ManifestRenderer.Html.cs`
- Modify: `tests/XivBackup.Tests/RenderingTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/mods.html`

**Interfaces:**
- Consumes: existing `Inventory`, `ModEntry`, `CollectionEntry`, `OrphanEntry`, `ManifestRenderer.Stamp(DateTime)`.
- Produces: `ManifestRenderer.Html(Inventory, DateTime, bool)` returning the ledger document; internal helpers in `ManifestRenderer.Html.cs`: `Placeholder(string)`, `ScalarValue(string?, string)`, `CollectionList(IReadOnlyList<CollectionEntry>)`, `WebsiteValue(string?)`, `StatusBadge(ModEntry)`, `Field(string, string, string)`.

- [ ] **Step 1: Update/add failing renderer tests** in `tests/XivBackup.Tests/RenderingTests.cs` and register any new method in `Program.cs`.

  Replace old table-cell assertions with ledger assertions:
  - `ManifestHtmlRendersAndEscapesMetadata` asserts `<main>`, `<h1>FFXIV Mod Inventory</h1>`, `<ol class="mod-list"`, `<article class="mod-entry"`, `<h3>`, `<dl class="fields">`, labels `Exact Folder`/`Author`/`Version`/`Website`/`Description`/`Penumbra Collections`, exact escaped values (`&lt;b&gt;Name&lt;/b&gt; &amp; &quot;Co&quot;`, `1.0 &#39;x&#39;`, `Line 1<br>Line 2 &lt;img ...&gt;`), `class="badge badge--warning"` with `Warning`, warning callout `Warning: Bad &lt;tag&gt; &amp; &quot;quote&quot;`, collection text `Default &lt;b&gt;&amp;&lt;/b&gt; (On, Prio 1234)` and `Other &#39;q&#39; (Off, Prio 0)`, orphan folder/chip escaped, and no raw `<script>`/`<img`/`<b>`/`<i>`/`<table`.
  - `ManifestHtmlLinksOnlySafeHttpUrls` asserts the new anchor `<a class="website-link" href="https://example.com/path?a=1&amp;b=2" target="_blank" rel="noopener noreferrer">https://example.com/path?a=1&amp;b=2</a>`, trimmed `HTTP://EXAMPLE.COM/Path` anchor, unsafe/malformed URLs produce zero `<a href=` and escaped plain text (including `http://exa<br>mple.com`), and blank website renders `<span class="empty">Not provided</span>`.
  - `ManifestHtmlOrphanSectionHonorsFlag` asserts `<ul class="orphan-list">`, `<li class="orphan-item"`, orphan folder/chip text, summary `1` vs `1 (excluded)`, section/heading absent when flag off or no orphans.
  - `ManifestHtmlIsCultureInvariant` asserts identical th-TH/de-DE output, timestamp, `Default (On, Prio 1234)`, deterministic repeat, no `<table`.
  - New `ManifestHtmlLedgerStructureAndOrder` (register in `Program.cs`): two mods render in input order inside `<ol id="mod-list" class="mod-list">`; `<h2 id="mods-heading">Mods</h2>`; statuses `OK` -> `badge--ok`, warning -> `badge--warning`; digest/status text present.
  - New `ManifestHtmlStatusBadgesAndPlaceholders` (register): blank name -> `Unnamed mod`, blank description -> `No description`, blank author/version/website/status -> `Not provided`, lower-case `ok` -> `badge--ok`, custom status `Needs review` -> `badge--neutral`, empty collections -> `Not in any Penumbra collection`, and empty inventory shows `No mod folders were found in this backup.` with no mod list/orphan section.
  - New `ManifestHtmlThemeAccessibilityContract` (register): CSS contains `#6F3A78`, `#DCA8E8`, `@media (prefers-color-scheme: dark)`, `@media (max-width: 48rem)`, `@media print`, `:focus-visible`, `overflow-wrap: anywhere`, `max-width: 72rem` (or equivalent `72rem`), no `min-width: 72rem`, no `transition:`/`animation:`/`@keyframes` yet; parse light/dark token pairs from CSS and assert WCAG ratios: ink/bg & ink/surface & ink/well >= 4.5, muted/bg & muted/surface & muted/well >= 4.5, accent/surface & accent/bg >= 4.5, primaryText/accent >= 4.5, okText/okBg >= 4.5, warnText/warnBg >= 4.5, borderStrong/surface >= 3.
  - Keep `ManifestHtmlIsSelfContained` asserting no `<script` until Task 2.

- [ ] **Step 2: Run tests to verify red**

  Run: `dotnet run --project tests/XivBackup.Tests -c Release` (builds and runs all; no filter option).
  Expected: FAIL in updated/new manifest HTML tests because old table markup/CSS is still emitted.

- [ ] **Step 3: Implement the ledger renderer** in `src/XivBackup.Core/ManifestRenderer.Html.cs`.

  - Replace `Styles` with tokenized CSS: light `:root` palette per spec (`--bg:#F5F4F1`, `--surface:#FFFFFF`, `--well:#FAF9F7`, `--ink:#1C1B19`, `--muted:#636059`, `--border:#E2DFD9`, `--border-strong:#8A857B`, `--accent:#6F3A78`, `--primary-text:#FFFFFF`, `--accent-hover:#5E3065`, `--ok-text:#1E6B47`, `--ok-bg:#EEF6F1`, `--ok-border:#B7D9C8`, `--warn-text:#7A5200`, `--warn-bg:#FBF4E3`, `--warn-border:#E2CDA0`, `--neutral-bg:#EFECE7`), dark overrides in `@media (prefers-color-scheme: dark)` per spec (`#161615`, `#1E1E1C`, `#252422`, `#F3F1EC`, `#B4AFA6`, `#302E2B`, `#888379`, `#DCA8E8`, `#1C1020`, `#E8C2F2`, `#84D6A7`, `#17271F`, `#2F5C44`, `#EDCF7B`, `#2B2416`, `#6B5525`, `#2B2A27`), typography stacks, spacing/radius tokens, `.sr-only`, background/brand/header/summary strip, ledger entries, field grid areas (`folder author version`, website/description/collections full width), chip/badge/warning styles, `.empty`, `a.website-link` underline/focus ring/min-height, responsive `@media (max-width: 48rem)` stacking, `@media print` last (white/black, hide brand decoration, hide filter controls/status/empty, force hidden list items/sections visible, break rules). No tables; no motion yet.
  - Implement helpers:
    - `Placeholder(string text) => $"<span class=\"empty\">{text}</span>";`
    - `ScalarValue(string? value, string placeholder = "Not provided") => string.IsNullOrWhiteSpace(value) ? Placeholder(placeholder) : Text(value);` (do not trim nonblank values).
    - `CollectionList(IReadOnlyList<CollectionEntry>)`: empty -> `Placeholder("Not in any Penumbra collection")`; else `<ul class="collection-list">` with `<li class="collection-chip collection-chip--on|off"><span class="collection-name">{Text(name)}</span> <span class="collection-detail">(<span class="collection-state collection-state--on|off">On|Off</span>, <span>Prio {Invariant(priority)}</span>)</span></li>` so textContent is `Name (On, Prio N)`.
    - `WebsiteValue(string?)`: trim; empty -> placeholder; safe URL -> `<a class="website-link" href="{Escape(trimmed)}" target="_blank" rel="noopener noreferrer">{Text(trimmed)}</a>` using existing control-char/Uri/host/http(s) check; otherwise `Text(trimmed)`.
    - `StatusBadge(ModEntry)`: blank status placeholder; else badge class `badge--warning` when warning non-empty, `badge--ok` when status equals `OK` OrdinalIgnoreCase and no warning, else `badge--neutral`; output `<span class="status-wrap"><span class="sr-only">Status: </span><span class="badge ...">{Text(status)}</span></span>`.
    - `Field(string label, string modifier, string html) => $"<div class=\"field field--{modifier}\"><dt>{label}</dt><dd>{html}</dd></div>";`
  - Emit head: charset, viewport, color-scheme, title `FFXIV Mod Inventory`, inline style (leave CSP/script for Task 2). Emit `<main>` with `<header class="page-header">` containing brand mark (`<span class="brand-mark" aria-hidden="true">XB</span><span class="eyebrow">XivBackup</span>`), `<h1>FFXIV Mod Inventory</h1>`, tagline, and `<dl class="summary">` with exact `<div class="summary-item ..."><dt>Generated</dt><dd>{Stamp(generatedAt)}</dd></div>`, Total mod folders, Warnings (warning state class when >0), Orphaned Penumbra entries (`{count}` or `{count} (excluded)`).
  - Mods section: `<h2 id="mods-heading">Mods</h2>`; if mods exist `<ol id="mod-list" class="mod-list">`; each `<li class="mod-item" data-warning="true|false">` wraps `<article class="mod-entry">` with heading row `<h3>{ScalarValue(Name,"Unnamed mod")}</h3>` + `StatusBadge`, optional `<p class="entry-warning"><strong>Warning:</strong> {Text(Warning)}</p>` (only when `Warning` non-empty), and `<dl class="fields">` with `Exact Folder` (`<code>{ScalarValue(FolderName)}</code>`), `Author`, `Version` (`<code>...</code>`), `Website`, `Description` (placeholder `No description`; `Text` for `<br>`), `Penumbra Collections` (`CollectionList`). Empty inventory emits `<p class="empty-state">No mod folders were found in this backup.</p>`.
  - Orphans section only when `includeOrphans && Orphans.Count > 0`: `<section class="orphans" aria-labelledby="orphans-heading">` with h2, existing intro sentence, `<ul id="orphan-list" class="orphan-list">`, each `<li class="orphan-item">` showing label/folder `<code>` and `CollectionList`. (Task 2 adds `hidden` print hook if needed.)
  - Ensure `<dt>Generated</dt><dd>{Stamp}</dd>` adjacent literal remains intact.

- [ ] **Step 4: Regenerate the expected fixture**, run tests.

  Generate the fixture by running the test once and copying the actual normalized output (or run a temporary script calling `ManifestRenderer.Html` with the fixture inventory from `ArchiveFixtureTests` and timestamp `2000-01-02 03:04:05`, then normalize line endings/trim). Confirm `mods.html` contains the new ledger, summary `1`, timestamp placeholder; do not change `mods.md`, `mods.json`, `backup-report.txt`.
  Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
  Expected: 0 warnings/errors; all tests pass including `Archive matches the reference fixture`.

- [ ] **Step 5: Commit**

  `git add src/XivBackup.Core/ManifestRenderer.Html.cs tests/XivBackup.Tests/RenderingTests.cs tests/XivBackup.Tests/Program.cs tests/XivBackup.Tests/Fixtures/Expected/mods.html`
  `git commit -m "redesign HTML manifest as responsive ledger"`

---

### Task 2: Search/Warnings only progressive enhancement, CSP and motion

**Files:**
- Modify: `src/XivBackup.Core/ManifestRenderer.Html.cs`
- Modify: `tests/XivBackup.Tests/RenderingTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/mods.html`

**Interfaces:**
- Consumes: Task 1 document markup, helpers and CSS tokens; IDs `mods-heading`, `mod-list`, `orphans-heading`/`orphan-list`, `data-warning` hooks.
- Produces: filter bar markup, CSP meta, inline `Script` constant, motion/print/filter CSS; updated `Html` output.

- [ ] **Step 1: Write failing filter/script/motion/self-contained tests** in `RenderingTests.cs`; register new test methods in `Program.cs`.

  - Update `ManifestHtmlIsSelfContained`: intentionally allow exactly one `<script>` tag (assert count == 1, no `src=`, no `type="module"`), assert CSP meta `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'">`, still forbid `<link`, `@import`, `url(`, `src=`, second `<script`, `<img`, `<iframe`, `<object`, `<embed`, and assert no `http` in head.
  - New `ManifestHtmlFilterAndScriptContract` (register): markup contains `<div class="filter-bar" role="search" aria-label="Filter inventory">`, `<label for="inventory-search">Search mods</label>`, `<input type="search" id="inventory-search"`, `<input type="checkbox" id="warnings-only"`, `<label for="warnings-only">Warnings only</label>`, `<button type="button" ... id="clear-filters"`, `<p class="filter-status" id="filter-status" role="status" aria-live="polite" aria-atomic="true"`, `<p class="filter-empty" id="filter-empty" hidden>No entries match the current filters.</p>`, `.filter-bar { display: none; }` and `html.js .filter-bar { display: block; }`, `data-warning="true"`/`"false"` on mod items; script contains `classList.add('js')`, `'inventory-search'`, `'warnings-only'`, `'clear-filters'`, `'filter-status'`, `'filter-empty'`, `.hidden`, `textContent`, `addEventListener`, `Escape`; script does not contain any banned sink tokens (`innerHTML`, `outerHTML`, `insertAdjacentHTML`, `document.write`, `eval`, `Function`, `fetch`, `XMLHttpRequest`, `WebSocket`, `localStorage`, `sessionStorage`, `document.cookie`, `location`); script text contains no metadata sentinel when rendered with a mod containing a unique sentinel string / `</script>` (proves metadata never enters script); print CSS re-shows hidden entries/sections and hides `.filter-bar`/`.filter-status`/`.filter-empty`.
  - New `ManifestHtmlMotionHonorsReducedMotion` (register): CSS has `@media (prefers-reduced-motion: no-preference)` and inside it `transition:` and `animation:`/`@keyframes`; no `transition:` occurs outside that media block; no `!important`; motion tokens present; print resets animation.
  - Update `ManifestHtmlThemeAccessibilityContract` to allow motion rules inside the reduced-motion media block and assert search input/button tokens contrast.

- [ ] **Step 2: Run tests to verify red**

  Run: `dotnet run --project tests/XivBackup.Tests -c Release`.
  Expected: FAIL for new filter/script/CSP/motion assertions; self-contained test expects script/CSP absent.

- [ ] **Step 3: Implement CSP, script, filter bar and motion CSS** in `ManifestRenderer.Html.cs`.

  - Add CSP meta tag after color-scheme/title in head per spec.
  - Add static `const string Script = """ ... """` IIFE implementing spec behavior:
    - add `js` class to `document.documentElement`; read `inventory-search`, `warnings-only`, `clear-filters`, `filter-status`, `filter-empty`, `mod-list .mod-item`, `orphan-list .orphan-item`, `orphans-section`; no banned sinks.
    - For each mod item, read `data-warning === 'true'` and build lowercased haystack from `h3`, `.badge`, `.entry-warning`, `.field dd` text; for each orphan item build from `code` and `.collection-list` text.
    - Search query: trim, lower-case, split `/\s+/`, filter empty; every term must be substring (AND); Warnings only requires warning flag true for mods and hides all orphans. Toggle `li.hidden`; hide orphan section when zero orphan rows match; show `filter-empty` only when filters active, total visible 0, and source has at least one entry (so zero-mod inventory keeps its normal empty state); update `filter-status` text with grammatical counts: unfiltered `Showing all N mod(s)` + ` and M orphaned entr(y|ies)` when orphans > 0; filtered `Showing X of N mod(s)` + ` and Y of M orphaned entr(y|ies)` when orphan section exists; `textContent` only.
    - Listen to `input` on search, `change` on checkbox, `keydown` Escape on search (if value non-empty: preventDefault, clear search only, update), `click` on Clear (clear search + uncheck + update + `search.focus()`), call update on load.
  - Add filter bar markup after header summary before mods section with exact labels/ids/classes above, search input `autocomplete="off" spellcheck="false"` placeholder `Name, folder, author, collection…`, Clear button accessible name via `aria-label="Clear search and filters"` (visible text `Clear`), status paragraph, hidden empty-state paragraph after filter bar. Orphan section gets `id="orphans-section"`. Script tag `<script>{Script}</script>` before `</body>`; keep `Script` output exact/deterministic via `AppendLine(Script)` (trim trailing newline only if fixture records it).
  - Add filter CSS (flat surface strip, grid/wrap responsive, native controls focus rings, 24px+ targets, accent checkbox, hidden default/reveal under `html.js`, empty/filter status styling) and motion CSS under `@media (prefers-reduced-motion: no-preference)`: tokens `--motion-fast: 140ms`, `--motion-slow: 180ms`, `--ease: cubic-bezier(0.2, 0, 0, 1)`; transitions on links/chips/inputs/buttons/focus ring; entry reveal `@keyframes entry-in { from { opacity: 0; transform: translateY(2px); } to { opacity: 1; transform: none; } }` applied to `.mod-entry`/`.orphan-item` (or `.mod-item`); ensure no transition/animation rules outside the media block. Print overrides: `.filter-bar, .filter-status, .filter-empty { display: none; }`, `.mod-list > li[hidden], .orphan-list > li[hidden], .orphans[hidden] { display: block; }` (adjust for actual grid display as needed), `.mod-entry { animation: none; }`.

- [ ] **Step 4: Regenerate fixture and run full tests**

  Update `tests/XivBackup.Tests/Fixtures/Expected/mods.html` to the new deterministic output (timestamp normalized to fixture generated value); ensure ArchiveFixtureTests passes unchanged normalizer.
  Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
  Expected: 0 warnings/errors; all tests pass.

- [ ] **Step 5: Commit**

  `git add src/XivBackup.Core/ManifestRenderer.Html.cs tests/XivBackup.Tests/RenderingTests.cs tests/XivBackup.Tests/Program.cs tests/XivBackup.Tests/Fixtures/Expected/mods.html`
  `git commit -m "add HTML manifest search and filter"`

---

### Task 3: Documentation and restore-guide wording

**Files:**
- Modify: `docs/development.md`
- Modify: `docs/user-guide.md`
- Modify: `README.md`
- Modify: `src/XivBackup.Core/RestoreGuide.md`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`

**Interfaces:**
- Consumes: final feature behavior from Tasks 1–2.
- Produces: updated docs and intentional RESTORE.md fixture match.

- [ ] **Step 1: Update wording**

  - `docs/development.md` HTML mod manifest section: structured ledger, inline CSS light/dark/print, one inline script for search + Warnings only as progressive enhancement, CSP and single-inline-script self-contained contract; mention `mods.md`/`mods.json` unchanged, orphan rules, fixture/test coverage.
  - `docs/user-guide.md` Mod manifest row / manual restore step 4: note offline `manifest/mods.html` has search and Warnings only filter plus clickable safe website links.
  - `README.md` line 61: mention `manifest/mods.html` is self-contained browser-ready with search, Warnings only filter and clickable website links.
  - `src/XivBackup.Core/RestoreGuide.md` section 5: only replace "`Exact Folder` column ... `manifest/mods.html`" with "`Exact Folder` column in `manifest/mods.md` or `Exact folder` field in `manifest/mods.html`" (keep other wording).
  - Mirror the RestoreGuide sentence into `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md` exactly.

- [ ] **Step 2: Run tests**

  Run: `dotnet run --project tests/XivBackup.Tests -c Release` (builds changed embedded resource).
  Expected: all tests pass; `RESTORE.md` fixture matches.

- [ ] **Step 3: Commit**

  `git add docs/development.md docs/user-guide.md README.md src/XivBackup.Core/RestoreGuide.md tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`
  `git commit -m "document HTML manifest ledger and filters"`

---

### Task 4: Browser verification, polish and PR

**Files:**
- Create/remove scratch preview outside repo only (`C:\Users\TheEn\AppData\Local\Temp\opencode\manifest-preview`), no committed preview assets.
- Any fixes: touched source/test/fixture files as needed (test-first).

**Interfaces:**
- Consumes: final renderer/tests/docs.
- Produces: verified HTML in real browser and merged PR.

- [ ] **Step 1: Generate a rich preview HTML** in a scratch temp project referencing `src/XivBackup.Core/XivBackup.Core.csproj` (no repo changes) with multiple mods covering: OK/warning statuses, long names/folders/URLs/descriptions, empty fields, multiple collections On/Off, orphan entries; plus a zero-mod/zero-orphan sample and a fixture-like sample. Run it to write preview files outside the repo.

- [ ] **Step 2: Inspect in browser** (light/dark; 1280–1440px, 1024px, 360px; 200% zoom; keyboard Tab focus; print preview): no horizontal scroll/clipping, readable contrast/hierarchy, cards wrap nicely, chips/badges legible, search/Warnings only/Clear/Escape/status/empty state/combined filters/orphan filtering work, no-JS fallback hides controls and shows all entries, reduced-motion emulation removes transitions/animations, print prints complete unfiltered content even while filtered, network panel shows no external requests, console has no errors.

- [ ] **Step 3: Fix any defect test-first** (add/adjust failing console test or deterministic static assertion where applicable, implement, rerun tests), commit fix if changed.

- [ ] **Step 4: Final verification** from repo root: `dotnet build XivBackup.slnx -c Release` (0 warnings/errors), `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all pass), `git status` clean, inspect `git diff origin/main --stat` to confirm only intended files changed (`mods.md`/`mods.json`/`backup-report.txt` fixtures untouched).

- [ ] **Step 5: Push branch, open PR, wait for required CI checks, merge automatically** per `AGENTS.md` global preference (PR merged once checks are green unless user says otherwise). Remove scratch preview if desired; no repo artifacts.
