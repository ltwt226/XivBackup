using System.Text.Json;
using System.Globalization;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class RenderingTests
{
    public static Task ManifestCompatibility()
    {
        var inv = new Inventory([new("Folder", "A|B", "Author", "1", "Desc", "", [new("Default", true, 10)], "OK", "")],
            [new("Gone", [])], 1, 0);
        var date = new DateTime(2026, 1, 2, 3, 4, 5);
        using var json = JsonDocument.Parse(ManifestRenderer.Json(inv, date, false));
        var root = json.RootElement;
        Assert.Equal("2026-01-02 03:04:05", root.GetProperty("generatedAt").GetString());
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(0, root.GetProperty("orphans").GetArrayLength());
        Assert.Equal(1, root.GetProperty("orphanCount").GetInt32());
        Assert.Equal(10, root.GetProperty("mods")[0].GetProperty("Collections")[0].GetProperty("Priority").GetInt32());
        var md = ManifestRenderer.Markdown(inv, date, true);
        Assert.True(md.Contains("A\\|B") && md.Contains("Default (On, Prio 10)") && md.Contains("## Orphaned Penumbra Entries"));
        Assert.True(!ManifestRenderer.Markdown(inv, date, false).Contains("## Orphaned Penumbra Entries"));
        return Task.CompletedTask;
    }

    public static Task ArrayShapesAndCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            foreach (int count in new[] { 0, 1, 3 })
            {
                var collections = Enumerable.Range(0, count).Select(i => new CollectionEntry($"Collection {i}", true, i)).ToArray();
                var mod = new ModEntry("Folder", "Name", "", "", "", "", collections, "OK", "");
                var inventory = new Inventory(Enumerable.Repeat(mod, count).ToArray(), [], count, 0);
                using var json = JsonDocument.Parse(ManifestRenderer.Json(inventory, new DateTime(2026, 1, 2, 3, 4, 5), true));
                var root = json.RootElement;
                Assert.Equal("2026-01-02 03:04:05", root.GetProperty("generatedAt").GetString());
                Assert.Equal(count, root.GetProperty("mods").GetArrayLength());
                Assert.Equal(0, root.GetProperty("orphans").GetArrayLength());
                if (count > 0) Assert.Equal(count, root.GetProperty("mods")[0].GetProperty("Collections").GetArrayLength());
            }
        }
        finally { CultureInfo.CurrentCulture = old; }
        return Task.CompletedTask;
    }

    public static Task ReportFormattingIsCultureIndependent()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            var report = new BackupReport(new DateTime(2026, 1, 2, 3, 4, 5), "mods", "launcher", "out.zip",
                1, 0, 0, 0, false, null, [], [], 1.234);
            foreach (var culture in new[] { "th-TH", "de-DE" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var text = ReportRenderer.Render(report);
                Assert.True(text.Contains("Generated: 2026-01-02 03:04:05"));
                Assert.True(text.Contains("Duration (before final zip verification): 1.23s"));
                Assert.True(text.Contains("Checksum manifest: manifest/checksums.json (SHA-256)"));
                Assert.True(text.Contains("Encryption: None"));
                Assert.True(text.Contains("Re-verify this backup against manifest/checksums.json"));
                Assert.True(!text.Contains("2569"));
            }
        }
        finally { CultureInfo.CurrentCulture = old; }
        return Task.CompletedTask;
    }

    public static Task EncryptedReportAndRestoreGuide()
    {
        var report = new BackupReport(new DateTime(2026, 1, 2, 3, 4, 5), "mods", "launcher", "out.zip",
            1, 0, 0, 0, false, null, [], [], 1.234, Encrypted: true);
        string text = ReportRenderer.Render(report);
        Assert.True(text.Contains("Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)"));
        Assert.True(!text.Contains("Encryption: None"));
        string guide = ReportRenderer.EncryptedRestoreGuide();
        Assert.True(guide.Contains("This backup is encrypted"));
        Assert.True(guide.Contains("payload.enc"));
        Assert.True(guide.Contains("## 1. Guided restore (Penumbra and Dalamud)"));
        Assert.True(guide.Contains("## 2. Restore FFXIV Game Settings & Plugin Configs (JustBackup)"));
        Assert.True(guide.Contains("## 6. Verify a backup"));
        Assert.True(guide.Contains("manifest/mods.html"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlIsEscaped()
    {
        var inv = new Inventory(
            [new("Folder", "<b>Name</b> & Co", "Author", "1", "Desc", "https://x/?a=1&b=2",
                [new("<i>Default</i>", true, 1)], "OK", "")],
            [new("<script>x</script>", [new("C\r\nD", false, 0)])], 1, 0);
        var md = ManifestRenderer.Markdown(inv, new DateTime(2026, 1, 2, 3, 4, 5), true);
        Assert.True(md.Contains("&lt;b&gt;Name&lt;/b&gt; &amp; Co"));
        Assert.True(md.Contains("https://x/?a=1&amp;b=2"));
        Assert.True(md.Contains("&lt;i&gt;Default&lt;/i&gt; (On, Prio 1)"));
        Assert.True(md.Contains("C<br>D"));
        Assert.True(!md.Contains("<b>") && !md.Contains("<i>") && !md.Contains("<script>"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlRendersAndEscapesMetadata()
    {
        var inv = new Inventory(
            [new("Folder <script>alert(1)</script>", "<b>Name</b> & \"Co\"", "<i>Author</i>", "1.0 'x'",
                "Line 1\r\nLine 2 <img src=x onerror=alert(1)>", "javascript:alert('x')",
                [new("Default <b>&</b>", true, 1234), new("Other 'q'", false, 0)], "Warning", "Bad <tag> & \"quote\"")],
            [new("<img src=x onerror=alert(1)>", [new("Orphan <b>", false, 7)])], 1, 1);
        var html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), true);
        Assert.True(html.Contains("<main>"));
        Assert.True(html.Contains("<h1>FFXIV Mod Inventory</h1>"));
        Assert.True(html.Contains("<ol id=\"mod-list\" class=\"mod-list\">"));
        Assert.True(html.Contains("<article class=\"mod-entry\">"));
        Assert.True(html.Contains("<h3>&lt;b&gt;Name&lt;/b&gt; &amp; &quot;Co&quot;</h3>"));
        Assert.True(html.Contains("<dl class=\"fields\">"));
        foreach (string label in new[] { "Exact Folder", "Author", "Version", "Website", "Description", "Penumbra Collections" })
            Assert.True(html.Contains($"<dt>{label}</dt>"));
        Assert.True(html.Contains("<dd><code>Folder &lt;script&gt;alert(1)&lt;/script&gt;</code></dd>"));
        Assert.True(html.Contains("<div class=\"field field--author\"><dt>Author</dt><dd>&lt;i&gt;Author&lt;/i&gt;</dd></div>"));
        Assert.True(html.Contains("<dd><code>1.0 &#39;x&#39;</code></dd>"));
        Assert.True(html.Contains("<dd>Line 1<br>Line 2 &lt;img src=x onerror=alert(1)&gt;</dd>"));
        Assert.True(html.Contains("Default &lt;b&gt;&amp;&lt;/b&gt; (On, Prio 1234)"));
        Assert.True(html.Contains("Other &#39;q&#39; (Off, Prio 0)"));
        Assert.True(html.Contains("<li class=\"collection-chip collection-chip--on\">"));
        Assert.True(html.Contains("<li class=\"collection-chip collection-chip--off\">"));
        Assert.True(html.Contains("<span class=\"badge badge--warning\">Warning</span>"));
        Assert.True(html.Contains("<p class=\"entry-warning\"><strong>Warning:</strong> Bad &lt;tag&gt; &amp; &quot;quote&quot;</p>"));
        Assert.True(html.Contains("<code>&lt;img src=x onerror=alert(1)&gt;</code>"));
        Assert.True(html.Contains("Orphan &lt;b&gt; (Off, Prio 7)"));
        Assert.True(html.Contains("<dt>Generated</dt><dd>2026-01-02 03:04:05</dd>"));
        Assert.True(!html.Contains("<table") && !html.Contains("<script>alert(1)") && !html.Contains("<img") && !html.Contains("<b>") && !html.Contains("<i>"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlLinksOnlySafeHttpUrls()
    {
        var date = new DateTime(2026, 1, 2, 3, 4, 5);
        string Render(string website) => ManifestRenderer.Html(
            new Inventory([new("Folder", "Name", "Author", "1", "Desc", website, [], "OK", "")], [], 1, 0), date, false);

        string safe = Render("https://example.com/path?a=1&b=2");
        Assert.True(safe.Contains("<a class=\"website-link\" href=\"https://example.com/path?a=1&amp;b=2\" target=\"_blank\" rel=\"noopener noreferrer\">https://example.com/path?a=1&amp;b=2</a>"));
        string upper = Render("  HTTP://EXAMPLE.COM/Path  ");
        Assert.True(upper.Contains("<a class=\"website-link\" href=\"HTTP://EXAMPLE.COM/Path\" target=\"_blank\" rel=\"noopener noreferrer\">HTTP://EXAMPLE.COM/Path</a>"));
        Assert.True(!upper.Contains("  HTTP"));
        foreach (var unsafeUrl in new[]
        {
            "javascript:alert(1)", "JaVaScRiPt:alert(1)", "data:text/html,<script>alert(1)</script>",
            "file:///C:/secret.txt", "ftp://example.com/a", "//example.com/a", "example.com/a",
            "https://", "http:///path", "http://exa\nmple.com", "   "
        })
        {
            string html = Render(unsafeUrl);
            Assert.True(!html.Contains("<a ", StringComparison.Ordinal));
            if (unsafeUrl == "javascript:alert(1)") Assert.True(html.Contains(">javascript:alert(1)</dd>"));
            if (unsafeUrl.StartsWith("data:", StringComparison.Ordinal))
                Assert.True(html.Contains("&lt;script&gt;alert(1)&lt;/script&gt;"));
            if (unsafeUrl.Contains('\n')) Assert.True(html.Contains("http://exa<br>mple.com"));
        }
        Assert.True(Render("   ").Contains("<dt>Website</dt><dd><span class=\"empty\">Not provided</span></dd>"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlOrphanSectionHonorsFlag()
    {
        var date = new DateTime(2026, 1, 2, 3, 4, 5);
        var mod = new ModEntry("Folder", "Name", "Author", "1", "Desc", "", [], "OK", "");
        var withOrphan = new Inventory([mod], [new("Gone", [new("Default", false, 0)])], 1, 0);
        string included = ManifestRenderer.Html(withOrphan, date, true);
        Assert.True(included.Contains("<h2 id=\"orphans-heading\">Orphaned Penumbra Entries</h2>"));
        Assert.True(included.Contains("<ul id=\"orphan-list\" class=\"orphan-list\">"));
        Assert.True(included.Contains("<li class=\"orphan-item\">"));
        Assert.True(included.Contains("<code>Gone</code>") && included.Contains("Default (Off, Prio 0)"));
        Assert.True(included.Contains("<dt>Orphaned Penumbra entries</dt><dd>1</dd>"));
        string excluded = ManifestRenderer.Html(withOrphan, date, false);
        Assert.True(!excluded.Contains("id=\"orphans-heading\"") && !excluded.Contains("id=\"orphan-list\"") && !excluded.Contains("<code>Gone</code>"));
        Assert.True(excluded.Contains("<dt>Orphaned Penumbra entries</dt><dd>1 (excluded)</dd>"));
        Assert.True(!ManifestRenderer.Html(new Inventory([mod], [], 1, 0), date, true).Contains("id=\"orphans-heading\""));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlLedgerStructureAndOrder()
    {
        var inv = new Inventory(
            [new("Folder A", "First Mod", "A", "1", "Desc A", "", [new("Default", true, 10)], "OK", ""),
             new("Folder B", "Second Mod", "B", "2", "Desc B", "", [], "Warning", "Bad metadata")], [], 2, 1);
        string html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), false);
        Assert.True(html.Contains("<h2 id=\"mods-heading\">Mods</h2>"));
        int first = html.IndexOf("<h3>First Mod</h3>", StringComparison.Ordinal);
        int second = html.IndexOf("<h3>Second Mod</h3>", StringComparison.Ordinal);
        Assert.True(first > 0 && second > first);
        Assert.True(html.Contains("<span class=\"badge badge--ok\">OK</span>"));
        Assert.True(html.Contains("<span class=\"badge badge--warning\">Warning</span>"));
        Assert.True(html.Contains("<dt>Total mod folders</dt><dd>2</dd>"));
        Assert.True(html.Contains("<dt>Warnings</dt><dd>1</dd>"));
        Assert.True(html.Contains("<p class=\"entry-warning\"><strong>Warning:</strong> Bad metadata</p>"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlStatusBadgesAndPlaceholders()
    {
        string longStatus = "Needs review " + new string('!', 120);
        var inv = new Inventory(
            [new("", "", "", "", "", "", [], "Statusless", ""),
             new("Folder", "Blank Status", "Auth", "1", "D", "", [], "", ""),
             new("Folder 2", "Lower ok", "Auth", "1", "D", "", [], "ok", ""),
             new("Folder 3", "Review", "Auth", "1", "", "", [], "Needs review", ""),
             new("Folder 4", "Warned review", "Auth", "1", "D", "", [], longStatus, "Broken metadata")], [], 4, 1);
        string html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), true);
        Assert.True(html.Contains("<h3><span class=\"empty\">Unnamed mod</span></h3>"));
        Assert.True(html.Contains("<dd><code><span class=\"empty\">Not provided</span></code></dd>"));
        Assert.True(html.Contains("<dt>Author</dt><dd><span class=\"empty\">Not provided</span></dd>"));
        Assert.True(html.Contains("<dt>Description</dt><dd><span class=\"empty\">No description</span></dd>"));
        Assert.True(html.Contains("<dt>Website</dt><dd><span class=\"empty\">Not provided</span></dd>"));
        Assert.True(html.Contains("<span class=\"empty\">Not in any Penumbra collection</span>"));
        Assert.True(html.Contains("<span class=\"badge badge--ok\">ok</span>"));
        Assert.True(html.Contains("<span class=\"badge badge--neutral\">Needs review</span>"));
        Assert.True(html.Contains("<span class=\"badge badge--neutral\">Statusless</span>"));
        Assert.True(html.Contains("<span class=\"badge badge--warning\">" + longStatus + "</span>"));
        Assert.True(html.Contains("<p class=\"entry-warning\"><strong>Warning:</strong> Broken metadata</p>"));
        Assert.True(html.Contains("<span class=\"empty\">Not provided</span></span>"));
        string empty = ManifestRenderer.Html(new Inventory([], [], 0, 0), new DateTime(2026, 1, 2, 3, 4, 5), true);
        Assert.True(empty.Contains("<p class=\"empty-state\">No mod folders were found in this backup.</p>"));
        Assert.True(!empty.Contains("id=\"mod-list\"") && !empty.Contains("id=\"orphans-heading\"") && !empty.Contains("class=\"orphan-list\""));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlThemeAccessibilityContract()
    {
        var inv = new Inventory(
            [new("Folder", "Name", "Author", "1", "Desc", "https://example.com", [new("Default", true, 10)], "OK", "")], [], 1, 0);
        string html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), false);
        string css = html[(html.IndexOf("<style>", StringComparison.Ordinal) + 7)..html.IndexOf("</style>", StringComparison.Ordinal)];
        Assert.True(css.Contains("#6F3A78", StringComparison.OrdinalIgnoreCase));
        Assert.True(css.Contains("#DCA8E8", StringComparison.OrdinalIgnoreCase));
        Assert.True(css.Contains("@media (prefers-color-scheme: dark)"));
        Assert.True(css.Contains("@media (max-width: 48rem)"));
        Assert.True(css.Contains("@media print"));
        Assert.True(css.Contains(":focus-visible"));
        Assert.True(css.Contains("overflow-wrap: anywhere"));
        Assert.True(css.Contains("--content-width: 72rem") && css.Contains("max-width: var(--content-width)"));
        Assert.True(!css.Contains("min-width: 72rem"));
        Assert.True(!css.Contains("!important"));
        Assert.True(css.Contains(".filter-bar") && css.Contains(".search-input") && css.Contains(".clear-button"));
        Assert.True(css.Contains(".status-wrap { flex: 0 1 auto; min-width: 0; max-width: 100%; }"));
        Assert.True(css.Contains("white-space: normal;"));
        var (light, dark) = HtmlTokens(html);
        foreach (var (tokens, theme) in new[] { (light, "light"), (dark, "dark") })
        {
            AssertContrast(tokens, "ink", "bg", 4.5, theme);
            AssertContrast(tokens, "ink", "surface", 4.5, theme);
            AssertContrast(tokens, "ink", "well", 4.5, theme);
            AssertContrast(tokens, "ink", "neutral-bg", 4.5, theme);
            AssertContrast(tokens, "muted", "bg", 4.5, theme);
            AssertContrast(tokens, "muted", "surface", 4.5, theme);
            AssertContrast(tokens, "muted", "well", 4.5, theme);
            AssertContrast(tokens, "accent", "surface", 4.5, theme);
            AssertContrast(tokens, "accent", "bg", 4.5, theme);
            AssertContrast(tokens, "accent-hover", "surface", 4.5, theme);
            AssertContrast(tokens, "primary-text", "accent", 4.5, theme);
            AssertContrast(tokens, "ok-text", "ok-bg", 4.5, theme);
            AssertContrast(tokens, "warn-text", "warn-bg", 4.5, theme);
            AssertContrast(tokens, "warn-text", "surface", 4.5, theme);
            AssertContrast(tokens, "border-strong", "surface", 3.0, theme);
            AssertContrast(tokens, "muted", "ok-bg", 4.5, theme);
        }
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlFilterAndScriptContract()
    {
        const string sentinel = "SENTINEL_SCRIPT_</script>_42";
        var inv = new Inventory(
            [new("Folder", "Plain Mod", "Author", "1", "Desc", "https://example.com", [new("Default", true, 10)], "OK", ""),
             new("Warn Folder", "Warn Mod", "Author", "2", sentinel, "", [new("Other", false, 0)], "Warning", "Bad " + sentinel)],
            [new("Gone", [new("Default", false, 0)])], 2, 1);
        string html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), true);
        string css = StyleOf(html);
        string script = ScriptOf(html);
        Assert.True(html.Contains("<div class=\"filter-bar\" role=\"search\" aria-label=\"Filter inventory\">"));
        Assert.True(html.Contains("<label for=\"inventory-search\">Search mods</label>"));
        Assert.True(html.Contains("<input type=\"search\" id=\"inventory-search\""));
        Assert.True(html.Contains("autocomplete=\"off\"") && html.Contains("spellcheck=\"false\""));
        Assert.True(html.Contains("placeholder=\"Name, folder, author, collection…\""));
        Assert.True(html.Contains("<input type=\"checkbox\" id=\"warnings-only\""));
        Assert.True(html.Contains("<label for=\"warnings-only\">Warnings only</label>"));
        Assert.True(html.Contains("<button type=\"button\" class=\"clear-button\" id=\"clear-filters\" aria-label=\"Clear search and filters\">Clear</button>"));
        Assert.True(html.Contains("<p class=\"filter-status\" id=\"filter-status\" role=\"status\" aria-live=\"polite\" aria-atomic=\"true\"></p>"));
        Assert.True(html.Contains("<p class=\"filter-empty\" id=\"filter-empty\" hidden>No entries match the current filters.</p>"));
        Assert.True(css.Contains(".filter-bar { display: none; }"));
        Assert.True(css.Contains("html.js .filter-bar { display: block; }"));
        const string itemHiddenRule = ".mod-list > li[hidden], .orphan-list > li[hidden] { display: none; }";
        Assert.True(css.Contains(itemHiddenRule));
        Assert.True(css.IndexOf(itemHiddenRule, StringComparison.Ordinal) < css.IndexOf("@media print", StringComparison.Ordinal));
        Assert.True(html.Contains("<li class=\"mod-item\" data-warning=\"false\">"));
        Assert.True(html.Contains("<li class=\"mod-item\" data-warning=\"true\">"));
        Assert.True(html.Contains("<section id=\"orphans-section\" class=\"orphans\" aria-labelledby=\"orphans-heading\">"));
        foreach (string expected in new[]
                 {
                     "classList.add('js')", "'inventory-search'", "'warnings-only'", "'clear-filters'", "'filter-status'", "'filter-empty'",
                     ".hidden", "textContent", "addEventListener", "Escape", "data-warning"
                 })
            Assert.True(script.Contains(expected));
        foreach (string banned in new[]
                 {
                     "innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "eval", "Function", "fetch",
                     "XMLHttpRequest", "WebSocket", "localStorage", "sessionStorage", "document.cookie", "location"
                 })
            Assert.True(!script.Contains(banned));
        Assert.True(!script.Contains(sentinel) && !script.Contains("Warn Mod") && !script.Contains("Gone"));
        Assert.Equal(1, CountOf(html, "<script>"));
        Assert.True(html.IndexOf("<script>", StringComparison.Ordinal) > html.IndexOf("</main>", StringComparison.Ordinal));
        Assert.True(css.Contains(".filter-bar, .filter-status, .filter-empty { display: none; }"));
        Assert.True(css.Contains(".mod-list > li[hidden], .orphan-list > li[hidden], .orphans[hidden] { display: block; }"));
        return Task.CompletedTask;
    }

    public static Task ManifestHtmlMotionHonorsReducedMotion()
    {
        var inv = new Inventory(
            [new("Folder", "Name", "Author", "1", "Desc", "https://example.com", [new("Default", true, 10)], "OK", "")], [], 1, 0);
        string html = ManifestRenderer.Html(inv, new DateTime(2026, 1, 2, 3, 4, 5), false);
        string css = StyleOf(html);
        const string marker = "@media (prefers-reduced-motion: no-preference)";
        int start = css.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0);
        string block = CssBlockAt(css, start);
        Assert.True(block.Contains("transition:"));
        Assert.True(block.Contains("animation:"));
        Assert.True(block.Contains("@keyframes entry-in"));
        Assert.True(!block.Contains("outline"));
        string outside = css.Remove(start, block.Length);
        Assert.True(!outside.Contains("transition:") && !outside.Contains("@keyframes"));
        Assert.True(css.Contains("--motion-fast: 140ms"));
        Assert.True(css.Contains("--motion-slow: 180ms"));
        Assert.True(css.Contains("--ease: cubic-bezier(0.2, 0, 0, 1)"));
        Assert.True(css.Contains(".mod-entry, .orphan-item { animation: none; }"));
        Assert.True(!outside.Replace(".mod-entry, .orphan-item { animation: none; }", "", StringComparison.Ordinal).Contains("animation:"));
        Assert.True(!css.Contains("!important"));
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
            Assert.True(!thai.Contains("<table"));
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
        Assert.True(html.Contains("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'\">"));
        Assert.Equal(1, CountOf(html, "<style>"));
        Assert.True(html.Contains("</style>"));
        Assert.Equal(1, CountOf(html, "<script>"));
        Assert.True(html.Contains("</script>"));
        Assert.True(!html.Contains("<script ", StringComparison.OrdinalIgnoreCase));
        Assert.True(!html.Contains("type=\"module\"", StringComparison.OrdinalIgnoreCase));
        int body = html.IndexOf("<body>", StringComparison.Ordinal);
        Assert.True(body > 0 && !html[..body].Contains("http://", StringComparison.OrdinalIgnoreCase)
            && !html[..body].Contains("https://", StringComparison.OrdinalIgnoreCase));
        foreach (string forbidden in new[]
                 { "<link", "@import", "url(", "src=", "<img", "<iframe", "<object", "<embed" })
            Assert.True(!html.Contains(forbidden, StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    }

    static string StyleOf(string html) =>
        html[(html.IndexOf("<style>", StringComparison.Ordinal) + 7)..html.IndexOf("</style>", StringComparison.Ordinal)];

    static string ScriptOf(string html)
    {
        int start = html.IndexOf("<script>", StringComparison.Ordinal) + 8;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        Assert.True(start > 7 && end > start);
        return html[start..end];
    }

    static int CountOf(string text, string token)
    {
        int count = 0, index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0) { count++; index += token.Length; }
        return count;
    }

    static string CssBlockAt(string css, int start)
    {
        int open = css.IndexOf('{', start);
        Assert.True(open > start);
        int depth = 0;
        for (int i = open; i < css.Length; i++)
        {
            if (css[i] == '{') depth++;
            else if (css[i] == '}' && --depth == 0) return css[start..(i + 1)];
        }
        throw new Exception("Unclosed CSS block");
    }

    static (Dictionary<string, string> Light, Dictionary<string, string> Dark) HtmlTokens(string html)
    {
        string css = StyleOf(html);
        var lightMatch = System.Text.RegularExpressions.Regex.Match(css, @":root\s*\{(?<body>[^}]*)\}", System.Text.RegularExpressions.RegexOptions.Singleline);
        var darkMatch = System.Text.RegularExpressions.Regex.Match(css, @"@media \(prefers-color-scheme: dark\)\s*\{\s*:root\s*\{(?<body>[^}]*)\}", System.Text.RegularExpressions.RegexOptions.Singleline);
        static Dictionary<string, string> Parse(string body) => System.Text.RegularExpressions.Regex
            .Matches(body, @"--([a-z0-9-]+):\s*(#[0-9A-Fa-f]{6})")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);
        return (Parse(lightMatch.Groups["body"].Value), Parse(darkMatch.Groups["body"].Value));
    }

    static void AssertContrast(IReadOnlyDictionary<string, string> tokens, string foreground, string background, double minimum, string theme)
    {
        double foregroundLum = Luminance(tokens[foreground]), backgroundLum = Luminance(tokens[background]);
        double ratio = (Math.Max(foregroundLum, backgroundLum) + 0.05) / (Math.Min(foregroundLum, backgroundLum) + 0.05);
        Assert.True(ratio >= minimum);
    }

    static double Luminance(string hex)
    {
        string value = hex.TrimStart('#');
        double[] channels = new double[3];
        for (int i = 0; i < 3; i++)
        {
            double channel = int.Parse(value.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            channels[i] = channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2];
    }
}
