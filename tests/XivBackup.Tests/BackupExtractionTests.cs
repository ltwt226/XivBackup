using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class BackupExtractionTests
{
    static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T ex) { return ex; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    static Task WithoutContext(Func<Task> action)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        return Run();
        async Task Run()
        {
            try { await action(); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }
    }

    static void CleanupTempFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static Task ManifestExtractionWritesHtmlPathAndReplacesSafely() => WithoutContext(async () =>
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_120000.zip");
        await TestBackups.WriteAsync(zip, TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>one</html>"));
        string expected = Path.Combine(Path.GetTempPath(), "XivBackup", "manifests", "FFXIV-Backup-2026-12-30_120000", "mods.html");
        Assert.Equal(expected, BackupArchiveExtractor.ManifestTempPath(zip));
        string? extracted = null;
        try
        {
            extracted = await BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, null, default);
            Assert.Equal(expected, extracted);
            Assert.True(extracted.EndsWith(".html", StringComparison.Ordinal));
            Assert.Equal("<html>one</html>", File.ReadAllText(extracted, Encoding.UTF8));

            File.WriteAllText(extracted, "stale");
            string again = await BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, null, default);
            Assert.Equal(expected, again);
            Assert.Equal("<html>one</html>", File.ReadAllText(again, Encoding.UTF8));
            Assert.True(!Directory.EnumerateFiles(Path.GetDirectoryName(again)!, "*.tmp").Any());
        }
        finally { CleanupTempFile(extracted); }

        string invalid = BackupArchiveExtractor.ManifestTempPath(@"C:\x\bad:name?.zip");
        Assert.True(invalid.EndsWith(Path.Combine("mods.html"), StringComparison.Ordinal));
        string root = Path.Combine(Path.GetTempPath(), "XivBackup", "manifests");
        string inner = invalid[root.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string stem = inner.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)[0];
        Assert.True(stem.Length > 0 && stem.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    });

    public static Task ManifestExtractionEncryptedNeedsCorrectPassword() => WithoutContext(async () =>
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_120001.zip");
        await TestBackups.WriteEncryptedAsync(zip, "correct-pass",
            TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>secret</html>"));
        string expected = BackupArchiveExtractor.ManifestTempPath(zip);
        string? extracted = null;
        try
        {
            await ThrowsAsync<BackupPasswordRequiredException>(() =>
                BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, null, default));
            Assert.True(!File.Exists(expected));

            var wrong = await ThrowsAsync<BackupPasswordException>(() =>
                BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, "wrong-pass", default));
            Assert.Equal(BackupPasswordException.DefaultMessage, wrong.Message);
            Assert.True(!File.Exists(expected));

            extracted = await BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, "correct-pass", default);
            Assert.Equal(expected, extracted);
            Assert.Equal("<html>secret</html>", File.ReadAllText(extracted, Encoding.UTF8));
            Assert.True(!Directory.EnumerateFiles(Path.GetDirectoryName(extracted)!, "*.tmp").Any());
        }
        finally { CleanupTempFile(extracted); }
    });

    public static Task ManifestExtractionMissingEntryAndCorruptArchiveFailCleanly() => WithoutContext(async () =>
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_120002.zip");
        await TestBackups.WriteAsync(zip, TestBackups.Text("RESTORE.md", "restore"));
        string expected = BackupArchiveExtractor.ManifestTempPath(zip);
        string? directory = Path.GetDirectoryName(expected);
        try
        {
            var missing = await ThrowsAsync<InvalidDataException>(() =>
                BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(zip, null, default));
            Assert.Equal(BackupArchiveExtractor.MissingManifestMessage, missing.Message);
            Assert.True(!File.Exists(expected));
            Assert.True(directory is null || !Directory.Exists(directory));

            string bad = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_120003.zip");
            File.WriteAllText(bad, "not a zip");
            string badExpected = BackupArchiveExtractor.ManifestTempPath(bad);
            var corrupt = await ThrowsAsync<InvalidDataException>(() =>
                BackupArchiveExtractor.ExtractManifestHtmlToTempAsync(bad, null, default));
            Assert.True(corrupt.Message.StartsWith("Cannot open archive:", StringComparison.Ordinal));
            Assert.True(!File.Exists(badExpected));
            string? badDir = Path.GetDirectoryName(badExpected);
            Assert.True(badDir is null || !Directory.Exists(badDir));
        }
        finally
        {
            if (directory is not null) CleanupTempFile(expected);
        }
    });

    public static Task ManifestExtractionCancellationAndFailureCleanup() => WithoutContext(async () =>
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "source.zip");
        await TestBackups.WriteAsync(zip, TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>cancel</html>"));

        string dest = Path.Combine(temp.Path, "pre-canceled", "mods.html");
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                BackupArchiveExtractor.ExtractEntryToTempAsync(zip, BackupFormat.ModsHtmlEntry, null, dest,
                    BackupArchiveExtractor.MissingManifestMessage, canceled.Token));
            Assert.True(!File.Exists(dest));
        }

        string dest2 = Path.Combine(temp.Path, "mid-cancel", "mods.html");
        using (var cancel = new CancellationTokenSource())
        {
            var previous = BackupArchiveExtractor.TempFileCreatedForTests;
            try
            {
                BackupArchiveExtractor.TempFileCreatedForTests = _ => cancel.Cancel();
                await Assert.ThrowsAsync<OperationCanceledException>(() =>
                    BackupArchiveExtractor.ExtractEntryToTempAsync(zip, BackupFormat.ModsHtmlEntry, null, dest2,
                        BackupArchiveExtractor.MissingManifestMessage, cancel.Token));
            }
            finally { BackupArchiveExtractor.TempFileCreatedForTests = previous; }
            Assert.True(!File.Exists(dest2));
            string? dir2 = Path.GetDirectoryName(dest2);
            Assert.True(dir2 is null || !Directory.Exists(dir2) || !Directory.EnumerateFiles(dir2, "*.tmp").Any());
            if (dir2 is not null) CleanupTempFile(dest2);
        }

        string dest3 = Path.Combine(temp.Path, "move-failure", "mods.html");
        Directory.CreateDirectory(dest3);
        bool threw = false;
        try
        {
            await BackupArchiveExtractor.ExtractEntryToTempAsync(zip, BackupFormat.ModsHtmlEntry, null, dest3,
                BackupArchiveExtractor.MissingManifestMessage, default);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { threw = true; }
        Assert.True(threw);
        Assert.True(Directory.Exists(dest3));
        Assert.True(!Directory.EnumerateFiles(Path.GetDirectoryName(dest3)!, "*.tmp").Any());

        string destKeep = Path.Combine(temp.Path, "keep-existing", "mods.html");
        Directory.CreateDirectory(Path.GetDirectoryName(destKeep)!);
        File.WriteAllText(destKeep, "old");
        bool failed = false;
        using (var hold = new FileStream(destKeep, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            try
            {
                await BackupArchiveExtractor.ExtractEntryToTempAsync(zip, BackupFormat.ModsHtmlEntry, null, destKeep,
                    BackupArchiveExtractor.MissingManifestMessage, default);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        }
        Assert.True(failed);
        Assert.Equal("old", File.ReadAllText(destKeep, Encoding.UTF8));
        Assert.True(!Directory.EnumerateFiles(Path.GetDirectoryName(destKeep)!, "*.tmp").Any());
    });
}
