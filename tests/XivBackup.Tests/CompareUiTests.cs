using System.Globalization;
using System.IO.Compression;
using System.Text;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class CompareUiTests
{
    static ModEntry Mod(string folder, string name = "", string author = "", string version = "",
        params CollectionEntry[] collections) =>
        new(folder, name.Length == 0 ? folder : name, author, version, "", "", collections, "OK", "");

    static RestoreScope Scope(int penumbra = 2, bool dalamud = true, params string[] errors) =>
        new([.. Enumerable.Range(0, penumbra).Select(i => new RestoreSourceFile($"penumbra/Penumbra/f{i}.json",
                $"pluginConfigs/Penumbra/f{i}.json", RestoreComponent.Penumbra)),
            .. dalamud ? new[] { new RestoreSourceFile("dalamud/dalamudConfig.json", "dalamudConfig.json", RestoreComponent.Dalamud) } : []],
            errors);

    public static Task FormatterShowsAllComparisonSectionsAndEmptyStates()
    {
        var comparison = new BackupComparison(ModManifestState.Available, ["scan warning"],
            [Mod("AddedFolder", "Added Name", "Author", "1.0")],
            [Mod("RemovedFolder", "Removed Name", "Author", "1.0")],
            [
                new ModRename("ExactOld", "ExactNew", false, Mod("ExactOld"), Mod("ExactNew"), [],
                    [new CollectionChange("Default", CollectionChangeKind.Updated, true, false, 1, 2)]),
                new ModRename("PossibleOld", "PossibleNew", true, Mod("PossibleOld"), Mod("PossibleNew"),
                    [new MetadataChange("Version", "1.0", "2.0")],
                    [new CollectionChange("Default", CollectionChangeKind.Updated, true, true, 3, 9)])
            ],
            [
                new ModChange("ChangedFolder",
                    [new MetadataChange("Name", "Old Name", "New Name"), new MetadataChange("Version", "1.0", "1.1")],
                    [
                        new CollectionChange("AddedColl", CollectionChangeKind.Added, null, true, null, 7),
                        new CollectionChange("RemovedColl", CollectionChangeKind.Removed, true, null, 1, null),
                        new CollectionChange("UpdatedColl", CollectionChangeKind.Updated, true, false, 10, 0)
                    ])
            ], Scope(2, true));
        var text = CompareTextFormatter.FormatComparison(comparison, "FFXIV-Backup-2026-12-30_120000.zip");
        Assert.True(text.Contains("FFXIV-Backup-2026-12-30_120000.zip"));
        Assert.True(text.Contains("Warnings (1)") && text.Contains("! scan warning"));
        Assert.True(text.Contains("Summary: 1 added, 1 removed, 2 renamed, 1 changed"));
        Assert.True(text.Contains("Added (1)") && text.Contains("+ AddedFolder"));
        Assert.True(text.Contains("Removed (1)") && text.Contains("- RemovedFolder"));
        Assert.True(text.Contains("Renamed (2)"));
        Assert.True(text.Contains("~ ExactOld -> ExactNew"));
        Assert.True(text.Contains("? PossibleOld -> PossibleNew (possible rename)"));
        Assert.True(text.Contains("Version: \"1.0\" -> \"2.0\""));
        Assert.True(text.Contains("Collection Default: Enabled On -> Off; Priority 1 -> 2"));
        Assert.True(text.Contains("Collection Default: Priority 3 -> 9"));
        Assert.True(text.Contains("Changed (1)") && text.Contains("ChangedFolder"));
        Assert.True(text.Contains("Name: \"Old Name\" -> \"New Name\""));
        Assert.True(text.Contains("Collection AddedColl: Added (On, Priority 7)"));
        Assert.True(text.Contains("Collection RemovedColl: Removed (On, Priority 1)"));
        Assert.True(text.Contains("Collection UpdatedColl: Enabled On -> Off; Priority 10 -> 0"));
        Assert.True(text.Contains("Restore contents:"));
        Assert.True(text.Contains("Penumbra files: 2"));
        Assert.True(text.Contains("Dalamud config: included"));
        Assert.True(text.Contains("Restore available: yes"));

        var noDiff = new BackupComparison(ModManifestState.Available, [], [], [], [], [], Scope(1, false));
        string empty = CompareTextFormatter.FormatComparison(noDiff, "backup.zip");
        Assert.True(empty.Contains("No differences between the backup manifest and the current mods."));
        Assert.True(!empty.Contains("Added ("));
        Assert.True(empty.Contains("Dalamud config: not included"));

        var missing = new BackupComparison(ModManifestState.Missing, ["This backup has no manifest/mods.json."],
            [], [], [], [], Scope(1, false));
        string missingText = CompareTextFormatter.FormatComparison(missing, "missing.zip");
        Assert.True(missingText.Contains("Mod comparison unavailable."));
        Assert.True(missingText.Contains("This backup has no manifest/mods.json."));
        Assert.True(missingText.Contains("Penumbra files: 1"));

        var invalidRestore = new BackupComparison(ModManifestState.Missing, ["no manifest"],
            [], [], [], [], Scope(1, true, "Unsupported Penumbra entry: penumbra/notes.txt"));
        string invalidText = CompareTextFormatter.FormatComparison(invalidRestore, "invalid.zip");
        Assert.True(invalidText.Contains("Restore unavailable (1)"));
        Assert.True(invalidText.Contains("! Unsupported Penumbra entry: penumbra/notes.txt"));
        Assert.True(invalidText.Contains("Restore available: no"));
        return Task.CompletedTask;
    }

    public static Task FormatterShowsRestoreOutcomeAndRollback()
    {
        var success = new RestoreResult(RestoreOutcome.Success, 1, 2, 3, @"C:\data\snapshots\restore-2026-12-30_150405",
            false, true, [], [], "Restored 3 file(s).");
        string successText = CompareTextFormatter.FormatRestoreResult(success);
        Assert.True(successText.Contains("Restore complete."));
        Assert.True(successText.Contains("Files: 1 added, 2 overwritten, 3 unchanged."));
        Assert.True(successText.Contains(@"Safety snapshot: C:\data\snapshots\restore-2026-12-30_150405"));
        Assert.True(successText.Contains("Restored 3 file(s)."));
        Assert.True(!successText.Contains("Rollback:"));

        var failedRolledBack = new RestoreResult(RestoreOutcome.Failed, 0, 0, 0, @"C:\snap",
            true, true, ["apply failed"], ["warning"], "Restore failed; changes were rolled back.");
        string rolledBackText = CompareTextFormatter.FormatRestoreResult(failedRolledBack);
        Assert.True(rolledBackText.Contains("Restore failed."));
        Assert.True(rolledBackText.Contains("Rollback: complete"));
        Assert.True(rolledBackText.Contains(@"Safety snapshot: C:\snap"));
        Assert.True(rolledBackText.Contains("Errors (1)") && rolledBackText.Contains("! apply failed"));
        Assert.True(rolledBackText.Contains("Warnings (1)") && rolledBackText.Contains("! warning"));

        var failedPartial = new RestoreResult(RestoreOutcome.Failed, 0, 0, 0, @"C:\snap",
            true, false, ["apply failed", "rollback failed"], [], "Restore failed; rollback was incomplete.");
        string partialText = CompareTextFormatter.FormatRestoreResult(failedPartial);
        Assert.True(partialText.Contains("Rollback: incomplete"));
        Assert.True(partialText.Contains("! rollback failed"));
        Assert.True(partialText.Contains(@"Safety snapshot: C:\snap"));

        var canceled = new RestoreResult(RestoreOutcome.Canceled, 0, 0, 0, null, false, true, [], [], "Restore canceled.");
        string canceledText = CompareTextFormatter.FormatRestoreResult(canceled);
        Assert.True(canceledText.Contains("Restore canceled."));
        Assert.True(canceledText.Contains("Restore canceled."));
        return Task.CompletedTask;
    }

    public static async Task OpenArchiveAsyncPromptsRetriesAndHandlesCancel()
    {
        using var temp = new TempDirectory();
        string plain = Path.Combine(temp.Path, "plain.zip");
        await TestBackups.WriteAsync(plain, TestBackups.Text("penumbra/Penumbra.json", "{}"));
        int prompts = 0;
        using (var archive = await CompareRestoreFlow.OpenArchiveAsync(plain, (_, _) => { prompts++; return "unused"; }, default))
        {
            Assert.True(archive is not null && !archive.IsEncrypted);
        }
        Assert.Equal(0, prompts);

        string encrypted = Path.Combine(temp.Path, "encrypted.zip");
        await TestBackups.WriteEncryptedAsync(encrypted, "correct-pass",
            TestBackups.Text("penumbra/Penumbra.json", "{}"));
        var seenErrors = new List<string?>();
        int calls = 0;
        var opened = await CompareRestoreFlow.OpenArchiveAsync(encrypted, (path, error) =>
        {
            Assert.True(path == encrypted);
            seenErrors.Add(error);
            calls++;
            return calls == 1 ? "wrong-pass" : "correct-pass";
        }, default);
        Assert.True(opened is not null && opened.IsEncrypted);
        Assert.Equal(2, calls);
        Assert.True(seenErrors[0] is null);
        Assert.Equal("Incorrect password, or the encrypted header is damaged.", seenErrors[1]);
        string? tempPath = opened!.TemporaryPath;
        Assert.True(tempPath is not null && File.Exists(tempPath));
        opened.Dispose();
        Assert.True(tempPath is not null && !File.Exists(tempPath));

        bool prompted = false;
        var canceled = await CompareRestoreFlow.OpenArchiveAsync(encrypted, (_, _) => { prompted = true; return null; }, default);
        Assert.True(canceled is null);
        Assert.True(prompted);

        int invalidPrompts = 0;
        string invalid = Path.Combine(temp.Path, "invalid.zip");
        using (var zip = ZipFile.Open(invalid, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("payload.enc");
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes("not a valid wrapper"));
        }
        await Assert.ThrowsAsync<BackupEncryptedDataException>(() =>
            CompareRestoreFlow.OpenArchiveAsync(invalid, (_, _) => { invalidPrompts++; return "pass"; }, default));
        Assert.Equal(0, invalidPrompts);
    }
}
