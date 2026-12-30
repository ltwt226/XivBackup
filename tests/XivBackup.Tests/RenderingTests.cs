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
}
