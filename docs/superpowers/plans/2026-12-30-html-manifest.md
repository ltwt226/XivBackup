# HTML/clickable manifest Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a self-contained, static `manifest/mods.html` to every backup with a mod manifest, with clickable safe website links and full HTML escaping.

**Architecture:** `ManifestRenderer` gains a partial HTML renderer that emits one deterministic document with embedded CSS and semantic tables. `BackupService` queues it alongside `mods.md` and `mods.json`, so the existing verified ZIP writer, checksum manifest, and encryption pipeline include and verify it automatically.

**Tech Stack:** .NET 10, C# 14, System.Text, System.Globalization, xUnit-free custom console test runner.

**Spec:** `docs/superpowers/specs/2026-12-30-html-manifest-design.md`

## Global Constraints

- No new packages; `XivBackup.Core` stays UI-free.
- `manifest/mods.md`, `manifest/mods.json`, `manifest/backup-report.txt`, checksums format, encryption format, compare/restore, history, themes, zoom, and motion are unchanged.
- No JavaScript, external stylesheets/fonts/images, `url(...)`, `@import`, or network requests in the HTML.
- Escape every dynamic metadata value in text and attributes; link only absolute `http`/`https` URLs with a host and no control characters.
- Orphan section only when `includeOrphans && inventory.Orphans.Count > 0`; summary shows `(excluded)` when the flag is false.
- Use invariant formatting for timestamps, counts, and priorities; test under `th-TH` and `de-DE`.
- Tests use temp synthetic data only; register every new test in `tests/XivBackup.Tests/Program.cs`.
- Intentional fixture changes only: new `Fixtures/Expected/mods.html`, updated `Fixtures/Expected/RESTORE.md`, and archive fixture ZIP/checksum lists. `mods.md`, `mods.json`, and `backup-report.txt` fixtures stay unchanged.
- Verify with `dotnet build XivBackup.slnx -c Release` (0 warnings/errors) and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.

## Review Focus

- Leading/trailing spaces, uppercase schemes, query `&` characters, and quotes in website values: safe `http`/`https` URLs must be trimmed and attribute-escaped; everything else must remain plain escaped text.
- Metadata containing `<`, `>`, `&`, quotes, or CRLF in every field (including folder, author, version, description, collection labels, warnings, and orphans): all text must be escaped and only text nodes preserve line breaks as `<br>`.
- Malformed or non-web URLs (`https://`, `http:///path`, embedded control characters, relative/protocol-relative, `javascript:`, `data:`, `file:`, `ftp:`): no anchor may be emitted.
- `includeOrphans` false with existing orphans and true with zero orphans: no orphan section, while the summary still reports the count or `(excluded)` correctly.
- Non-Latin/non-Gregorian cultures and numeric priorities: output must be identical and use invariant decimal digits.

---

### Task 1: Static HTML renderer and rendering tests

**Files:**
- Modify: `src/XivBackup.Core/ManifestRenderer.cs` (make class `partial`; leave `Markdown` and `Json` untouched)
- Create: `src/XivBackup.Core/ManifestRenderer.Html.cs`
- Modify: `tests/XivBackup.Tests/RenderingTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `Inventory`, `ModEntry`, `OrphanEntry`, `CollectionEntry`, existing `ManifestRenderer.Stamp(DateTime)`.
- Produces: `public static string ManifestRenderer.Html(Inventory inventory, DateTime generatedAt, bool includeOrphans)`.

- [ ] **Step 1: Write failing rendering tests**

Add these five methods to `RenderingTests.cs`:

```csharp
public static Task ManifestHtmlRendersAndEscapesMetadata()
{
    var inv = new Inventory(
        [new("Folder <script>alert(1)</script>", "<b>Name</b> & \"Co\"", "<i>Author</i>", "1.0 'x'",
            "Line 1\r\nLine 2 <img src=x onerror=alert(1)>", "javascript:alert('x')",
            [new("Default <b>&</b>", true, 1234), new("Other 'q'", false, 0)], "Warning", "Bad <tag> & \"quote\"")],
        [new("<img src=x onerror=alert(1)>", [new("Orphan <b>", false, 7)])], 1, 1);
    var html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), true);
    Assert.True(html.Contains("<td>&lt;b&gt;Name&lt;/b&gt; &amp; &quot;Co&quot;</td>"));
    Assert.True(html.Contains("<td>Folder &lt;script&gt;alert(1)&lt;/script&gt;</td>"));
    Assert.True(html.Contains("<td>&lt;i&gt;Author&lt;/i&gt;</td>"));
    Assert.True(html.Contains("<td>1.0 &#39;x&#39;</td>"));
    Assert.True(html.Contains("<td>Line 1<br>Line 2 &lt;img src=x onerror=alert(1)&gt;</td>"));
    Assert.True(html.Contains("Default &lt;b&gt;&amp;&lt;/b&gt; (On, Prio 1234); Other &#39;q&#39; (Off, Prio 0)"));
    Assert.True(html.Contains("<td class=\"status-warning\">Warning: Bad &lt;tag&gt; &amp; &quot;quote&quot;</td>"));
    Assert.True(html.Contains("<td>&lt;img src=x onerror=alert(1)&gt;</td>"));
    Assert.True(html.Contains("Orphan &lt;b&gt; (Off, Prio 7)"));
    Assert.True(html.Contains("Generated</dt><dd>2026-01-02 03:04:05</dd>"));
    Assert.True(!html.Contains("<script>") && !html.Contains("<img") && !html.Contains("<b>") && !html.Contains("<i>"));
    return Task.CompletedTask;
}

public static Task ManifestHtmlLinksOnlySafeHttpUrls()
{
    var date = new DateTime(2026, 1, 2, 3, 4, 5);
    string Render(string website) => ManifestRenderer.Html(
        new Inventory([new("Folder", "Name", "Author", "1", "Desc", website, [], "OK", "")], [], 1, 0), date, false);

    string safe = Render("https://example.com/path?a=1&b=2");
    Assert.True(safe.Contains("<a href=\"https://example.com/path?a=1&amp;b=2\" target=\"_blank\" rel=\"noopener noreferrer\">https://example.com/path?a=1&amp;b=2</a>"));
    string upper = Render("  HTTP://EXAMPLE.COM/Path  ");
    Assert.True(upper.Contains("<a href=\"HTTP://EXAMPLE.COM/Path\" target=\"_blank\" rel=\"noopener noreferrer\">HTTP://EXAMPLE.COM/Path</a>"));
    Assert.True(!upper.Contains("  HTTP"));
    foreach (var unsafeUrl in new[]
    {
        "javascript:alert(1)", "JaVaScRiPt:alert(1)", "data:text/html,<script>alert(1)</script>",
        "file:///C:/secret.txt", "ftp://example.com/a", "//example.com/a", "example.com/a",
        "https://", "http:///path", "http://exa\nmple.com", "   "
    })
    {
        string html = Render(unsafeUrl);
        Assert.True(!html.Contains("<a href=", StringComparison.Ordinal));
        if (unsafeUrl == "javascript:alert(1)") Assert.True(html.Contains("<td>javascript:alert(1)</td>"));
        if (unsafeUrl.StartsWith("data:", StringComparison.Ordinal))
            Assert.True(html.Contains("&lt;script&gt;alert(1)&lt;/script&gt;"));
        if (unsafeUrl.Contains('\n')) Assert.True(html.Contains("http://exa<br>mple.com"));
    }
    Assert.True(Render("   ").Contains("<td></td>"));
    return Task.CompletedTask;
}

public static Task ManifestHtmlOrphanSectionHonorsFlag()
{
    var date = new DateTime(2026, 1, 2, 3, 4, 5);
    var mod = new ModEntry("Folder", "Name", "Author", "1", "Desc", "", [], "OK", "");
    var withOrphan = new Inventory([mod], [new("Gone", [new("Default", false, 0)])], 1, 0);
    string included = ManifestRenderer.Html(withOrphan, date, true);
    Assert.True(included.Contains("<h2 id=\"orphans-heading\">Orphaned Penumbra Entries</h2>"));
    Assert.True(included.Contains("<td>Gone</td>") && included.Contains("<td>Default (Off, Prio 0)</td>"));
    Assert.True(included.Contains("<dt>Orphaned Penumbra entries</dt><dd>1</dd>"));
    string excluded = ManifestRenderer.Html(withOrphan, date, false);
    Assert.True(!excluded.Contains("id=\"orphans-heading\"") && !excluded.Contains("<td>Gone</td>"));
    Assert.True(excluded.Contains("<dt>Orphaned Penumbra entries</dt><dd>1 (excluded)</dd>"));
    Assert.True(!ManifestRenderer.Html(new Inventory([mod], [], 1, 0), date, true).Contains("id=\"orphans-heading\""));
    return Task.CompletedTask;
}

public static Task ManifestHtmlIsCultureInvariant()
{
    var oldCulture = CultureInfo.CurrentCulture;
    var oldUiCulture = CultureInfo.CurrentUICulture;
    try
    {
        var inventory = new Inventory(
            [new("Folder", "Name", "Author", "1", "Desc", "https://example.com",
                [new("Default", true, 1234)], "OK", "")],
            [new("Gone", [new("Default", false, 0)])], 1, 0);
        var date = new DateTime(2026, 1, 2, 3, 4, 5);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("th-TH");
        string thai = ManifestRenderer.Html(inventory, date, true);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
        string german = ManifestRenderer.Html(inventory, date, true);
        Assert.Equal(thai, german);
        Assert.True(thai.Contains("2026-01-02 03:04:05"));
        Assert.True(thai.Contains("Default (On, Prio 1234)"));
        Assert.Equal(thai, ManifestRenderer.Html(inventory, date, true));
    }
    finally
    {
        CultureInfo.CurrentCulture = oldCulture;
        CultureInfo.CurrentUICulture = oldUiCulture;
    }
    return Task.CompletedTask;
}

public static Task ManifestHtmlIsSelfContained()
{
    var inventory = new Inventory(
        [new("Folder", "Name", "Author", "1", "Desc", "https://example.com",
            [new("Default", true, 10)], "OK", "")], [], 1, 0);
    string html = ManifestRenderer.Html(inventory, new DateTime(2026, 1, 2, 3, 4, 5), false);
    Assert.True(html.StartsWith("<!DOCTYPE html>", StringComparison.Ordinal));
    Assert.True(html.Contains("<meta charset=\"utf-8\">"));
    Assert.True(html.Contains("<style>") && html.Contains("</style>"));
    int body = html.IndexOf("<body>", StringComparison.Ordinal);
    Assert.True(body > 0 && !html[..body].Contains("http", StringComparison.OrdinalIgnoreCase));
    foreach (string forbidden in new[]
             { "<script", "<link", "@import", "url(", "src=", "<img", "<iframe", "<object", "<embed" })
        Assert.True(!html.Contains(forbidden, StringComparison.OrdinalIgnoreCase));
    return Task.CompletedTask;
}
```

Register them in `Program.cs` beside the existing manifest rendering tests:

```csharp
("Manifest HTML renders and escapes metadata", RenderingTests.ManifestHtmlRendersAndEscapesMetadata),
("Manifest HTML links only safe HTTP URLs", RenderingTests.ManifestHtmlLinksOnlySafeHttpUrls),
("Manifest HTML orphan section follows flag", RenderingTests.ManifestHtmlOrphanSectionHonorsFlag),
("Manifest HTML is culture invariant", RenderingTests.ManifestHtmlIsCultureInvariant),
("Manifest HTML is self-contained", RenderingTests.ManifestHtmlIsSelfContained),
```

- [ ] **Step 2: Run the build/tests to verify the new tests fail**

Run: `dotnet build XivBackup.slnx -c Release`
Expected: build fails with `ManifestRenderer` lacking `Html`.

- [ ] **Step 3: Implement `ManifestRenderer.Html`**

Make `ManifestRenderer` `public static partial class ManifestRenderer` and create `ManifestRenderer.Html.cs` with:

- Private helpers:
  - `Escape(string? value)`: ordinal replacements `&`→`&amp;`, `<`→`&lt;`, `>`→`&gt;`, `"`→`&quot;`, `'`→`&#39;` in that order.
  - `Text(string? value)`: `Escape(value)` then replace CRLF, CR, LF with `<br>`.
  - `Invariant(int value)`: `value.ToString(CultureInfo.InvariantCulture)`.
  - `HtmlCollections(IReadOnlyList<CollectionEntry> entries)`: join `Collection (On|Off, Prio N)` with `; `, priority via invariant formatting.
  - `WebsiteCell(string? website)`: trim; if non-empty and contains no control characters, parses as `UriKind.Absolute`, scheme is `http` or `https` (ordinal ignore-case), and `uri.Host` is non-empty, emit `<a href="{Escape(value)}" target="_blank" rel="noopener noreferrer">{Text(value)}</a>`; otherwise emit `Text(value)` (empty for blank).
- `Html(Inventory, DateTime, bool)` writing this document shape with `AppendLine`:
  - `<!DOCTYPE html>`, `<html lang="en">`, head with UTF-8/viewport/`color-scheme` metadata, `<title>FFXIV Mod Inventory</title>`, embedded `<style>`.
  - Stylesheet uses CSS variables for light palette (`--bg #f7f7f5`, `--surface #fff`, `--ink #1f2328`, `--muted #57606a`, `--line #d0d7de`, `--header #eef1f4`, `--stripe #f4f6f8`, `--link #0b5cad`, `--warning #9a3412`), a `@media (prefers-color-scheme: dark)` palette (`#16181c`, `#1f2329`, `#e6edf3`, `#9da7b3`, `#3a414b`, `#272c33`, `#242931`, `#7cb7ff`, `#ffb37a`), system font stack, `.summary` responsive grid, `.table-wrap` horizontal scroll, `.mods-table { min-width: 72rem; }`, table/header/cell borders and wrapping, link/focus states, `.status-warning`, and print rules. Do not use `url(...)` or `@import`.
  - Body: `<main><header><h1>FFXIV Mod Inventory</h1><dl class="summary">` with one line per entry: `<div><dt>Generated</dt><dd>{Stamp(...)}</dd></div>`, Total mod folders (invariant), Warnings (invariant), Orphaned Penumbra entries (`{count} (excluded)` when flag false, otherwise `{count}`).
  - Mods `<section aria-labelledby="mods-heading">`, `<h2 id="mods-heading">Mods</h2>`, `.table-wrap`, `<table class="mods-table">`, `<thead>` with `<tr>` and `<th scope="col">` for Name, Exact Folder, Author, Version, Description, Website, Penumbra Collections, Status. Each body row uses one `<td>` per line: escaped Name, FolderName, Author, Version, Description (`Text`), `WebsiteCell`, escaped `HtmlCollections`, and status cell (`Text(Status)` or `<td class="status-warning">{Text(Status)}: {Text(Warning)}</td>` when warning non-empty).
  - When `includeOrphans && inventory.Orphans.Count > 0`, orphan `<section aria-labelledby="orphans-heading">` with `<h2 id="orphans-heading">Orphaned Penumbra Entries</h2>`, the paragraph `These folder names appear in Penumbra collection JSONs but were not found on disk:`, and a `.table-wrap` table with exact columns Exact Folder and Penumbra Collections using `Text`.
  - Close `</main></body></html>`.

- [ ] **Step 4: Run tests to verify the task passes**

Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build 0 warnings/errors; all tests including the five new tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/ManifestRenderer.cs src/XivBackup.Core/ManifestRenderer.Html.cs tests/XivBackup.Tests/RenderingTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add static HTML mod manifest renderer"
```

---

### Task 2: Archive integration, checksum coverage, encryption coverage, and HTML fixture

**Files:**
- Modify: `src/XivBackup.Core/BackupFormat.cs`
- Modify: `src/XivBackup.Core/BackupService.cs`
- Modify: `tests/XivBackup.Tests/ArchiveFixtureTests.cs`
- Create: `tests/XivBackup.Tests/Fixtures/Expected/mods.html`
- Modify: `tests/XivBackup.Tests/BackupTests.cs`
- Modify: `tests/XivBackup.Tests/EncryptionTests.cs`

**Interfaces:**
- Consumes: `ManifestRenderer.Html(Inventory, DateTime, bool)` from Task 1.
- Produces: `BackupFormat.ModsHtmlEntry = "manifest/mods.html"` and archive emission.

- [ ] **Step 1: Update integration tests and create the expected fixture**

Update `ArchiveFixtureTests.cs`:
- Add `using System.Text.RegularExpressions;`.
- Add `"manifest/mods.html"` to the expected ZIP entry array.
- Update expected checksum names to include `manifest/mods.html` (ordinal sorted: after `manifest/backup-report.txt`, before `manifest/mods.json`).
- Add after the Markdown assertion:

```csharp
static string Html(string text) => Regex.Replace(Normalize(text),
    @"(<dt>Generated</dt><dd>)[^<]*(</dd>)", "$1<generated>$2");
Assert.Equal(Html(Expected("mods.html")), Html(await Read(zip, "manifest/mods.html")));
```

Create `tests/XivBackup.Tests/Fixtures/Expected/mods.html`:

```html
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="color-scheme" content="light dark">
<title>FFXIV Mod Inventory</title>
<style>
:root {
  color-scheme: light dark;
  --bg: #f7f7f5;
  --surface: #fff;
  --ink: #1f2328;
  --muted: #57606a;
  --line: #d0d7de;
  --header: #eef1f4;
  --stripe: #f4f6f8;
  --link: #0b5cad;
  --warning: #9a3412;
}
@media (prefers-color-scheme: dark) {
  :root {
    --bg: #16181c;
    --surface: #1f2329;
    --ink: #e6edf3;
    --muted: #9da7b3;
    --line: #3a414b;
    --header: #272c33;
    --stripe: #242931;
    --link: #7cb7ff;
    --warning: #ffb37a;
  }
}
* { box-sizing: border-box; }
body { margin: 0; padding: 2rem; background: var(--bg); color: var(--ink); font-family: system-ui, -apple-system, "Segoe UI", sans-serif; line-height: 1.45; }
main { max-width: 1500px; margin: 0 auto; }
h1 { margin: 0 0 1rem; font-size: 1.75rem; line-height: 1.2; }
h2 { margin: 2rem 0 0.5rem; font-size: 1.25rem; }
p { margin: 0.5rem 0 1rem; }
.summary { display: grid; grid-template-columns: repeat(auto-fit, minmax(13rem, 1fr)); gap: 0.75rem 1.5rem; margin: 0 0 1.5rem; padding: 1rem; background: var(--surface); border: 1px solid var(--line); border-radius: 0.5rem; }
.summary dt { color: var(--muted); font-size: 0.8rem; font-weight: 600; text-transform: uppercase; letter-spacing: 0.04em; }
.summary dd { margin: 0.15rem 0 0; font-weight: 600; overflow-wrap: anywhere; }
.table-wrap { overflow-x: auto; background: var(--surface); border: 1px solid var(--line); border-radius: 0.5rem; }
table { width: 100%; border-collapse: collapse; font-size: 0.925rem; }
.mods-table { min-width: 72rem; }
th, td { padding: 0.55rem 0.7rem; border-bottom: 1px solid var(--line); text-align: left; vertical-align: top; overflow-wrap: anywhere; }
thead th { background: var(--header); font-size: 0.8rem; letter-spacing: 0.02em; white-space: nowrap; }
tbody tr:nth-child(even) { background: var(--stripe); }
tbody tr:last-child td { border-bottom: 0; }
a { color: var(--link); text-underline-offset: 0.15em; }
a:hover { text-decoration-thickness: 2px; }
a:focus-visible { outline: 2px solid var(--link); outline-offset: 2px; }
.status-warning { color: var(--warning); font-weight: 600; }
@media print {
  body { padding: 0; background: #fff; color: #000; }
  .table-wrap { overflow: visible; border-color: #999; }
  .mods-table { min-width: 0; }
  thead { display: table-header-group; }
  tbody tr:nth-child(even) { background: transparent; }
}
</style>
</head>
<body>
<main>
<header>
<h1>FFXIV Mod Inventory</h1>
<dl class="summary">
<div><dt>Generated</dt><dd>2000-01-02 03:04:05</dd></div>
<div><dt>Total mod folders</dt><dd>1</dd></div>
<div><dt>Warnings</dt><dd>0</dd></div>
<div><dt>Orphaned Penumbra entries</dt><dd>1</dd></div>
</dl>
</header>
<section aria-labelledby="mods-heading">
<h2 id="mods-heading">Mods</h2>
<div class="table-wrap">
<table class="mods-table">
<thead>
<tr>
<th scope="col">Name</th>
<th scope="col">Exact Folder</th>
<th scope="col">Author</th>
<th scope="col">Version</th>
<th scope="col">Description</th>
<th scope="col">Website</th>
<th scope="col">Penumbra Collections</th>
<th scope="col">Status</th>
</tr>
</thead>
<tbody>
<tr>
<td>Example | Mod</td>
<td>[猫] Mod</td>
<td>Author</td>
<td>1.0</td>
<td>Fixture</td>
<td><a href="https://example.com" target="_blank" rel="noopener noreferrer">https://example.com</a></td>
<td>Default (On, Prio 10)</td>
<td>OK</td>
</tr>
</tbody>
</table>
</div>
</section>
<section aria-labelledby="orphans-heading">
<h2 id="orphans-heading">Orphaned Penumbra Entries</h2>
<p>These folder names appear in Penumbra collection JSONs but were not found on disk:</p>
<div class="table-wrap">
<table>
<thead>
<tr>
<th scope="col">Exact Folder</th>
<th scope="col">Penumbra Collections</th>
</tr>
</thead>
<tbody>
<tr>
<td>Gone</td>
<td>Default (Off, Prio 0)</td>
</tr>
</tbody>
</table>
</div>
</section>
</main>
</body>
</html>
```

Update `BackupTests.ServiceEndToEnd` to assert `zip.GetEntry(BackupFormat.ModsHtmlEntry) != null`.

Update `EncryptionTests.ServiceEncryptsAndLogsWithoutPassword` inside the opened encrypted archive block to assert:
- `archive.EntryNames.Contains(BackupFormat.ModsHtmlEntry)`
- `ReadText(archive.Zip, BackupFormat.ModsHtmlEntry).Contains("<h1>FFXIV Mod Inventory</h1>")`
- Checksum manifest parses and includes an entry named `BackupFormat.ModsHtmlEntry`.

- [ ] **Step 2: Run tests to verify the integration tests fail**

Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: fixture assertion fails because `manifest/mods.html` is missing from the archive; service assertions fail until integration is added.

- [ ] **Step 3: Wire the HTML entry into the archive pipeline**

- In `BackupFormat.cs`, add `public const string ModsHtmlEntry = "manifest/mods.html";`.
- In `BackupService.cs`, after queuing `manifest/mods.json`, add:
  `Text(BackupFormat.ModsHtmlEntry, ManifestRenderer.Html(inventory, generated, config.IncludeOrphans));`
- Do not change the Markdown/JSON/report lines.

- [ ] **Step 4: Run tests to verify all tests pass**

Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build 0 warnings/errors; all tests pass, including fixture, encrypted service, and legacy CRC tests.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupFormat.cs src/XivBackup.Core/BackupService.cs tests/XivBackup.Tests/ArchiveFixtureTests.cs tests/XivBackup.Tests/Fixtures/Expected/mods.html tests/XivBackup.Tests/BackupTests.cs tests/XivBackup.Tests/EncryptionTests.cs
git commit -m "include HTML manifest in backups"
```

---

### Task 3: Restore guide, docs, app copy, and guide fixture

**Files:**
- Modify: `tests/XivBackup.Tests/RenderingTests.cs` (guide assertion)
- Modify: `src/XivBackup.Core/RestoreGuide.md`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`
- Modify: `docs/user-guide.md`
- Modify: `README.md`
- Modify: `docs/development.md`
- Modify: `docs/backlog.md`
- Modify: `src/XivBackup.App/MainForm.cs`

**Interfaces:**
- Consumes: `BackupFormat.ModsHtmlEntry` and the renderer/archive behavior from Tasks 1-2.
- Produces: user-facing documentation mentioning `manifest/mods.html`; no runtime interface changes.

- [ ] **Step 1: Add failing guide assertion**

In `RenderingTests.EncryptedReportAndRestoreGuide`, add:

```csharp
Assert.True(guide.Contains("manifest/mods.html"));
```

Run tests to confirm the assertion fails because the embedded guide does not mention the HTML manifest yet.

- [ ] **Step 2: Update guide and documentation**

- `RestoreGuide.md` section 5: mention opening `manifest/mods.html` (self-contained, clickable website links), `manifest/mods.md`, or `manifest/mods.json`; update the exact-folder sentence to name `manifest/mods.md` or `manifest/mods.html`.
- Update `Fixtures/Expected/RESTORE.md` to match the embedded guide exactly.
- `docs/user-guide.md`: mention `manifest/mods.html` in the Mod manifest row and manual restore step 4; describe it as self-contained with clickable website links.
- `README.md`: mention `manifest/mods.html` when describing backup contents.
- `docs/development.md`: add a short HTML manifest note covering `ManifestRenderer.Html`, safe URL rule, escaping, unchanged md/json, and the new fixture.
- `docs/backlog.md`: mark item 4 implemented with a link to `superpowers/specs/2026-12-30-html-manifest-design.md`.
- `src/XivBackup.App/MainForm.cs`: change the Mod manifest option detail from `mods.md and mods.json` to `mods.md, mods.json and mods.html`.

- [ ] **Step 3: Run full verification**

Run:
- `dotnet build XivBackup.slnx -c Release`
- `dotnet run --project tests/XivBackup.Tests -c Release --no-build`

Expected: 0 warnings/errors; all tests pass. Confirm `git diff main -- tests/XivBackup.Tests/Fixtures/Expected/mods.md tests/XivBackup.Tests/Fixtures/Expected/mods.json tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt` is empty.

- [ ] **Step 4: Commit**

```bash
git add tests/XivBackup.Tests/RenderingTests.cs src/XivBackup.Core/RestoreGuide.md tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md docs/user-guide.md README.md docs/development.md docs/backlog.md src/XivBackup.App/MainForm.cs
git commit -m "document HTML mod manifest"
```
