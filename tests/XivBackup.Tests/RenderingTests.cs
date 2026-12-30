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
}
