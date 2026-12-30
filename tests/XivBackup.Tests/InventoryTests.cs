using XivBackup.Core;

namespace XivBackup.Tests;

internal static class InventoryTests
{
    public static Task UnicodeFoldersAndOrphans()
    {
        using var temp = new TempDirectory();
        var mods = Path.Combine(temp.Path, "mods");
        var launcher = Path.Combine(temp.Path, "launcher");
        var col = Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections");
        Directory.CreateDirectory(col);
        Directory.CreateDirectory(Path.Combine(mods, "[猫] Mod"));
        File.WriteAllText(Path.Combine(mods, "[猫] Mod", "meta.json"), """{"Name":"Cat","Author":"A"}""");
        File.WriteAllText(Path.Combine(col, "a.json"), """{"Name":"Default","Settings":{"[猫] Mod":{"Enabled":true,"Priority":10},"Gone":{"Enabled":false,"Priority":0}}}""");
        File.WriteAllText(Path.Combine(col, "b.json"), """{"Name":"Alt","Settings":{"[猫] Mod":{"Enabled":false,"Priority":0}}}""");
        var warnings = new List<string>();
        var state = PenumbraReader.Read(launcher, warnings.Add);
        var result = ModInventory.Scan(mods, state, warnings.Add);
        Assert.Equal(1, result.Mods.Count);
        Assert.Equal("[猫] Mod", result.Mods[0].FolderName);
        Assert.Equal(2, result.Mods[0].Collections.Count);
        Assert.Equal(10, result.Mods[0].Collections.Single(c => c.Collection == "Default").Priority);
        Assert.Equal("Gone", result.Orphans.Single().FolderName);
        return Task.CompletedTask;
    }

    public static Task InvalidMetadataIsAnEntryWarning()
    {
        using var temp = new TempDirectory();
        foreach (var (name, json) in new (string, string?)[] { ("missing", null), ("empty", ""), ("bad", "{"), ("array", "[]"), ("null", "null") })
        {
            var dir = Directory.CreateDirectory(Path.Combine(temp.Path, name));
            if (json != null) File.WriteAllText(Path.Combine(dir.FullName, "meta.json"), json);
        }
        var warnings = new List<string>();
        var result = ModInventory.Scan(temp.Path, new PenumbraState(), warnings.Add);
        Assert.Equal(5, result.Mods.Count);
        Assert.Equal(5, result.WarningCount);
        Assert.True(result.Mods.All(m => m.Status == "Warning"));
        Assert.Equal(5, warnings.Count);
        return Task.CompletedTask;
    }

    public static Task ScansHonorCancellation()
    {
        using var temp = new TempDirectory();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool penumbraCanceled = false, modsCanceled = false;
        try { PenumbraReader.Read(temp.Path, _ => { }, canceled.Token); }
        catch (OperationCanceledException) { penumbraCanceled = true; }
        try { ModInventory.Scan(temp.Path, new PenumbraState(), _ => { }, canceled.Token); }
        catch (OperationCanceledException) { modsCanceled = true; }
        Assert.True(penumbraCanceled && modsCanceled);
        return Task.CompletedTask;
    }
}
