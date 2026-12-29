using System.Text.Json;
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
}
