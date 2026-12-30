using System.Text.Json;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class CompareTests
{
    static CollectionEntry[] Cols(params (string Name, bool Enabled, int Priority)[] values) =>
        values.Select(v => new CollectionEntry(v.Name, v.Enabled, v.Priority)).ToArray();

    static ModEntry Mod(string folder, string name, string author, string version, string description = "",
        string website = "", CollectionEntry[]? collections = null, string status = "OK", string warning = "") =>
        new(folder, name, author, version, description, website, collections ?? [], status, warning);

    static string Manifest(params ModEntry[] mods) =>
        ManifestRenderer.Json(new Inventory(mods, [], mods.Length, mods.Count(m => m.Warning.Length > 0)),
            new DateTime(2026, 12, 30, 12, 0, 0), false);

    static void WriteCurrentMod(string modsDir, string folder, string name, string author, string version,
        string description = "", string website = "")
    {
        var dir = Path.Combine(modsDir, folder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "meta.json"), JsonSerializer.Serialize(new
        {
            Name = name, Author = author, Version = version, Description = description, Website = website
        }));
    }

    static void WriteCollection(string launcherDir, string fileName, string name, params (string Mod, bool Enabled, int Priority)[] settings)
    {
        var dir = Path.Combine(launcherDir, "pluginConfigs", "Penumbra", "collections");
        Directory.CreateDirectory(dir);
        var dict = settings.ToDictionary(s => s.Mod, s => new { Enabled = s.Enabled, Priority = s.Priority });
        File.WriteAllText(Path.Combine(dir, fileName), JsonSerializer.Serialize(new { Name = name, Settings = dict }));
    }

    static void AssertThrows(bool threw, string name)
    {
        if (!threw) throw new Exception($"Expected {name}");
    }

    public static Task MappingMapsPenumbraAndDalamudAndRejectsUnsafeOrDuplicateEntries()
    {
        var scope = RestorePathMapper.Map([
            "penumbra/Penumbra.json",
            "penumbra/Penumbra/collections/a.json",
            "dalamud/dalamudConfig.json",
            "manifest/mods.json",
            "RESTORE.md",
            "justbackup/old.zip"
        ]);
        Assert.True(scope.Errors.Count == 0);
        Assert.Equal(3, scope.Files.Count);
        Assert.Equal(2, scope.PenumbraFileCount);
        Assert.True(scope.IncludesDalamud);
        Assert.True(scope.IsRestorable);
        Assert.Equal("penumbra/Penumbra.json", scope.Files[0].EntryName);
        Assert.Equal("pluginConfigs/Penumbra.json", scope.Files[0].TargetRelativePath);
        Assert.Equal(RestoreComponent.Penumbra, scope.Files[0].Component);
        Assert.Equal("penumbra/Penumbra/collections/a.json", scope.Files[1].EntryName);
        Assert.Equal("pluginConfigs/Penumbra/collections/a.json", scope.Files[1].TargetRelativePath);
        Assert.Equal("dalamud/dalamudConfig.json", scope.Files[2].EntryName);
        Assert.Equal("dalamudConfig.json", scope.Files[2].TargetRelativePath);
        Assert.Equal(RestoreComponent.Dalamud, scope.Files[2].Component);

        string[] invalidEntries =
        [
            "penumbra/notes.txt",
            "penumbra/Penumbra/../escape.json",
            "penumbra/Penumbra//x.json",
            "penumbra/Penumbra/a\\b.json",
            "penumbra/Penumbra/",
            "penumbra/Penumbra/C:/x.json"
        ];
        foreach (var entry in invalidEntries)
        {
            var invalid = RestorePathMapper.Map([entry]);
            Assert.True(invalid.Errors.Count > 0);
            Assert.True(!invalid.IsRestorable);
        }

        var duplicate = RestorePathMapper.Map(["penumbra/Penumbra/collections/a.json", "penumbra/Penumbra/collections/A.json"]);
        Assert.True(duplicate.Errors.Count > 0);
        Assert.True(!duplicate.IsRestorable);

        var empty = RestorePathMapper.Map([]);
        Assert.Equal(0, empty.Files.Count);
        Assert.True(empty.Errors.Count == 0);
        Assert.True(!empty.IsRestorable);
        Assert.Equal(0, empty.PenumbraFileCount);
        Assert.True(!empty.IncludesDalamud);

        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        Assert.Equal(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json"),
            RestorePathMapper.ResolveTarget(launcher, "pluginConfigs/Penumbra/collections/a.json"));
        bool escaped = false;
        try { RestorePathMapper.ResolveTarget(launcher, "../outside.json"); }
        catch (InvalidOperationException) { escaped = true; }
        Assert.True(escaped);
        return Task.CompletedTask;
    }

    public static Task ManifestParserReadsRenderedInventoryAndRejectsInvalid()
    {
        var rendered = Manifest(Mod("Folder", "Name", "Author", "1.0", "Desc", "https://example.com",
            Cols(("Default", true, 10))));
        Assert.True(BackupModManifest.TryParse(rendered, out var mods, out var error));
        Assert.Equal("", error);
        Assert.Equal(1, mods.Count);
        Assert.Equal("Folder", mods[0].FolderName);
        Assert.Equal("Name", mods[0].Name);
        Assert.Equal(10, mods[0].Collections.Single().Priority);

        string[] invalid =
        [
            "not json",
            "[]",
            """{"schemaVersion":2,"mods":[]}""",
            """{"mods":[{"Name":"x"}]}""",
            """{"mods":[{"FolderName":""}]}""",
            """{"mods":[{"FolderName":"A"},{"FolderName":"A"}]}""",
            """{"mods":[{"FolderName":"A","Collections":[{"Collection":"C","Enabled":"yes","Priority":1}]}]}""",
            """{"mods":[{"FolderName":"A","Collections":[{"Collection":"C","Enabled":true,"Priority":"high"}]}]}""",
            """{"mods":[{"FolderName":"A","Collections":[{"Enabled":true,"Priority":1}]}]}"""
        ];
        foreach (var json in invalid)
        {
            Assert.True(!BackupModManifest.TryParse(json, out _, out string problem));
            Assert.True(problem.Length > 0);
        }
        return Task.CompletedTask;
    }

    public static async Task CompareReportsAddedRemovedMetadataAndCollectionChanges()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        var backup = Manifest(
            Mod("Keep", "Keep Mod", "A", "1.0", "Old desc", "https://old", Cols(
                ("Default", true, 10), ("RemovedColl", true, 1), ("ChangedColl", true, 5))),
            Mod("Removed", "Removed Mod", "R", "1.0", "", "", Cols(("Default", true, 2))));
        WriteCurrentMod(modsDir, "Keep", "Keep Mod", "A", "1.1", "New desc", "https://new");
        WriteCurrentMod(modsDir, "Added", "Added Mod", "B", "1.0");
        WriteCollection(launcher, "default.json", "Default",
            ("Keep", false, 0), ("Added", true, 3));
        WriteCollection(launcher, "other.json", "AddedColl", ("Keep", true, 7));
        WriteCollection(launcher, "changed.json", "ChangedColl", ("Keep", false, 5));
        string path = Path.Combine(temp.Path, "backup.zip");
        await TestBackups.WriteAsync(path, TestBackups.Text("manifest/mods.json", backup),
            TestBackups.Text("penumbra/Penumbra.json", "{}"),
            TestBackups.Text("penumbra/Penumbra/collections/default.json", "{}"),
            TestBackups.Text("dalamud/dalamudConfig.json", "{}"));
        using var archive = await BackupArchiveReader.OpenAsync(path, null, default);
        var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);

        Assert.Equal(ModManifestState.Available, comparison.ManifestState);
        Assert.Equal(0, comparison.Warnings.Count);
        Assert.Equal("Added", comparison.Added.Single().FolderName);
        Assert.Equal("Removed", comparison.Removed.Single().FolderName);
        Assert.Equal(0, comparison.Renamed.Count);
        var keep = comparison.Changed.Single();
        Assert.Equal("Keep", keep.FolderName);
        Assert.Equal("Version,Description,Website", string.Join(",", keep.Metadata.Select(m => m.Field)));
        Assert.Equal(("1.0", "1.1"), (keep.Metadata[0].Before, keep.Metadata[0].After));
        Assert.Equal(("Old desc", "New desc"), (keep.Metadata[1].Before, keep.Metadata[1].After));
        Assert.Equal(("https://old", "https://new"), (keep.Metadata[2].Before, keep.Metadata[2].After));
        Assert.Equal("AddedColl,ChangedColl,Default,RemovedColl",
            string.Join(",", keep.Collections.Select(c => c.Collection)));
        var addedColl = keep.Collections[0];
        Assert.Equal(CollectionChangeKind.Added, addedColl.Kind);
        Assert.True(addedColl.BeforeEnabled is null && addedColl.AfterEnabled == true && addedColl.AfterPriority == 7);
        var changedColl = keep.Collections[1];
        Assert.Equal(CollectionChangeKind.Updated, changedColl.Kind);
        Assert.Equal((true, false, 5, 5),
            (changedColl.BeforeEnabled, changedColl.AfterEnabled, changedColl.BeforePriority, changedColl.AfterPriority));
        var defaultColl = keep.Collections[2];
        Assert.Equal((true, false, 10, 0),
            (defaultColl.BeforeEnabled, defaultColl.AfterEnabled, defaultColl.BeforePriority, defaultColl.AfterPriority));
        var removedColl = keep.Collections[3];
        Assert.Equal(CollectionChangeKind.Removed, removedColl.Kind);
        Assert.True(removedColl.BeforeEnabled == true && removedColl.BeforePriority == 1 && removedColl.AfterEnabled is null);
        Assert.True(comparison.RestoreAvailable);
        Assert.Equal(2, comparison.Scope.PenumbraFileCount);
        Assert.True(comparison.Scope.IncludesDalamud);
    }

    public static async Task RenamesPairExactThenPossibleAndRejectAmbiguousOrSparse()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        var backup = Manifest(
            Mod("ExactOld", "Exact Mod", "Exact Author", "1.0", "", "https://exact", Cols(("Default", true, 1))),
            Mod("PossibleOld", "Possible Mod", "Possible Author", "1.0", "", "https://possible", Cols(("Default", true, 3))),
            Mod("AmbiguousOld", "Shared", "Same", "1.0"),
            Mod("SparseOld", "Sparse", "", "", ""),
            Mod("WarnedOld", "Warned", "Author", "1.0", "", "", null, "Warning", "bad meta"));
        WriteCurrentMod(modsDir, "ExactNew", "Exact Mod", "Exact Author", "1.0", "", "https://exact");
        WriteCurrentMod(modsDir, "PossibleNew", "Possible Mod", "Possible Author", "2.0", "", "https://possible");
        WriteCurrentMod(modsDir, "AmbiguousNew1", "Shared", "Same", "1.0");
        WriteCurrentMod(modsDir, "AmbiguousNew2", "Shared", "Same", "1.0");
        WriteCurrentMod(modsDir, "SparseNew", "Sparse", "", "", "");
        WriteCurrentMod(modsDir, "WarnedNew", "Warned", "Author", "1.0", "", "");
        WriteCollection(launcher, "default.json", "Default",
            ("ExactNew", false, 2), ("PossibleNew", true, 9));
        string path = Path.Combine(temp.Path, "backup.zip");
        await TestBackups.WriteAsync(path, TestBackups.Text("manifest/mods.json", backup));
        using var archive = await BackupArchiveReader.OpenAsync(path, null, default);
        var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);

        Assert.Equal("AmbiguousNew1,AmbiguousNew2,SparseNew,WarnedNew",
            string.Join(",", comparison.Added.Select(m => m.FolderName)));
        Assert.Equal("AmbiguousOld,SparseOld,WarnedOld",
            string.Join(",", comparison.Removed.Select(m => m.FolderName)));
        Assert.Equal(2, comparison.Renamed.Count);
        var exact = comparison.Renamed.Single(r => r.OldFolderName == "ExactOld");
        Assert.Equal("ExactNew", exact.NewFolderName);
        Assert.True(!exact.Possible);
        Assert.Equal(0, exact.Metadata.Count);
        var exactColl = exact.Collections.Single();
        Assert.Equal(CollectionChangeKind.Updated, exactColl.Kind);
        Assert.Equal((true, false, 1, 2),
            (exactColl.BeforeEnabled, exactColl.AfterEnabled, exactColl.BeforePriority, exactColl.AfterPriority));
        var possible = comparison.Renamed.Single(r => r.OldFolderName == "PossibleOld");
        Assert.Equal("PossibleNew", possible.NewFolderName);
        Assert.True(possible.Possible);
        Assert.Equal("Version", possible.Metadata.Single().Field);
        Assert.Equal(("1.0", "2.0"), (possible.Metadata[0].Before, possible.Metadata[0].After));
        var possibleColl = possible.Collections.Single();
        Assert.Equal((true, true, 3, 9),
            (possibleColl.BeforeEnabled, possibleColl.AfterEnabled, possibleColl.BeforePriority, possibleColl.AfterPriority));
        Assert.True(comparison.Changed.Count == 0);
    }

    public static async Task MissingManifestOrMalformedManifestStillReturnsRestoreScope()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        string missingPath = Path.Combine(temp.Path, "missing-manifest.zip");
        await TestBackups.WriteAsync(missingPath,
            TestBackups.Text("penumbra/Penumbra.json", "{}"),
            TestBackups.Text("penumbra/Penumbra/collections/a.json", "{}"),
            TestBackups.Text("dalamud/dalamudConfig.json", "{}"));
        using (var archive = await BackupArchiveReader.OpenAsync(missingPath, null, default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);
            Assert.Equal(ModManifestState.Missing, comparison.ManifestState);
            Assert.True(comparison.Warnings.Any(w => w.Contains("manifest/mods.json")));
            Assert.Equal(0, comparison.Added.Count + comparison.Removed.Count + comparison.Renamed.Count + comparison.Changed.Count);
            Assert.True(comparison.RestoreAvailable);
            Assert.Equal(2, comparison.Scope.PenumbraFileCount);
            Assert.True(comparison.Scope.IncludesDalamud);
        }

        string invalidPath = Path.Combine(temp.Path, "invalid-manifest.zip");
        await TestBackups.WriteAsync(invalidPath,
            TestBackups.Text("manifest/mods.json", "{bad"),
            TestBackups.Text("penumbra/Penumbra.json", "{}"));
        using (var archive = await BackupArchiveReader.OpenAsync(invalidPath, null, default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);
            Assert.Equal(ModManifestState.Invalid, comparison.ManifestState);
            Assert.True(comparison.Warnings.Any(w => w.Contains("manifest/mods.json")));
            Assert.True(comparison.RestoreAvailable);
        }

        string schemaPath = Path.Combine(temp.Path, "schema-manifest.zip");
        await TestBackups.WriteAsync(schemaPath,
            TestBackups.Text("manifest/mods.json", """{"schemaVersion":2,"mods":[]}"""));
        using (var archive = await BackupArchiveReader.OpenAsync(schemaPath, null, default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);
            Assert.Equal(ModManifestState.Invalid, comparison.ManifestState);
            Assert.True(comparison.Warnings.Any(w => w.Contains("schema", StringComparison.OrdinalIgnoreCase)));
        }
    }

    public static async Task MappingErrorsKeepModDiffButDisableRestore()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        WriteCurrentMod(modsDir, "Current", "Current Mod", "A", "1.0");
        string backup = Manifest(Mod("Old", "Old Mod", "A", "1.0"));
        string path = Path.Combine(temp.Path, "backup.zip");
        await TestBackups.WriteAsync(path, TestBackups.Text("manifest/mods.json", backup),
            TestBackups.Text("penumbra/Penumbra.json", "{}"),
            TestBackups.Text("penumbra/notes.txt", "unsupported"));
        using var archive = await BackupArchiveReader.OpenAsync(path, null, default);
        var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);
        Assert.Equal(ModManifestState.Available, comparison.ManifestState);
        Assert.Equal("Current", comparison.Added.Single().FolderName);
        Assert.Equal("Old", comparison.Removed.Single().FolderName);
        Assert.True(!comparison.RestoreAvailable);
        Assert.True(comparison.Scope.Errors.Any(e => e.Contains("penumbra/notes.txt")));
        Assert.Equal(1, comparison.Scope.PenumbraFileCount);
    }

    public static async Task MissingCurrentFoldersWarnAndCompareAgainstEmpty()
    {
        using var temp = new TempDirectory();
        string missingMods = Path.Combine(temp.Path, "no-mods"), missingLauncher = Path.Combine(temp.Path, "no-launcher");
        var backup = Manifest(Mod("Keep", "Keep", "A", "1.0", "", "", Cols(("Default", true, 10))));
        string path = Path.Combine(temp.Path, "backup.zip");
        await TestBackups.WriteAsync(path, TestBackups.Text("manifest/mods.json", backup));
        using (var archive = await BackupArchiveReader.OpenAsync(path, null, default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, missingMods, missingLauncher, default);
            Assert.Equal("Keep", comparison.Removed.Single().FolderName);
            Assert.True(comparison.Warnings.Any(w => w.Contains("Mods folder not found")));
            Assert.True(comparison.Warnings.Any(w => w.Contains("XIVLauncher folder not found")));
        }

        string modsDir = Path.Combine(temp.Path, "mods");
        WriteCurrentMod(modsDir, "Keep", "Keep", "A", "1.0");
        using (var archive = await BackupArchiveReader.OpenAsync(path, null, default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, modsDir, missingLauncher, default);
            Assert.True(comparison.Warnings.Any(w => w.Contains("XIVLauncher folder not found")));
            var change = comparison.Changed.Single();
            Assert.Equal(CollectionChangeKind.Removed, change.Collections.Single().Kind);
            Assert.Equal((true, 10), (change.Collections[0].BeforeEnabled, change.Collections[0].BeforePriority));
        }
    }

    public static async Task CompareHonorsCancellationAndOpensEncryptedArchive()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        WriteCurrentMod(modsDir, "Current", "Current Mod", "A", "1.0");
        WriteCollection(launcher, "default.json", "Default", ("Current", true, 1));
        string backup = Manifest(Mod("Old", "Old Mod", "A", "1.0", "", "", Cols(("Default", true, 1))));
        string path = Path.Combine(temp.Path, "encrypted.zip");
        await TestBackups.WriteEncryptedAsync(path, "secret-pass",
            TestBackups.Text("manifest/mods.json", backup),
            TestBackups.Text("penumbra/Penumbra.json", "{}"));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using (var archive = await BackupArchiveReader.OpenAsync(path, "secret-pass", default))
        {
            var comparison = await BackupComparer.CompareAsync(archive, modsDir, launcher, default);
            Assert.Equal("Current", comparison.Added.Single().FolderName);
            Assert.Equal("Old", comparison.Removed.Single().FolderName);
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                BackupComparer.CompareAsync(archive, modsDir, launcher, canceled.Token));
        }
        await Assert.ThrowsAsync<BackupPasswordRequiredException>(() =>
            BackupArchiveReader.OpenAsync(path, null, default));
        await Assert.ThrowsAsync<BackupPasswordException>(() =>
            BackupArchiveReader.OpenAsync(path, "wrong-password", default));
    }
}
