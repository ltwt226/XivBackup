using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class RestoreTests
{
    sealed class FakeProbe : IPreflightProbe
    {
        public bool Writable { get; set; } = true;
        public bool RejectWritable { get; set; }
        public List<string> Processes { get; } = [];
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public void CreateDirectory(string path) => Directory.CreateDirectory(path);
        public bool CanWriteDirectory(string path) => Writable && !RejectWritable && Directory.Exists(path);
        public long? AvailableBytes(string path) => 1024L * 1024 * 1024;
        public IReadOnlyList<string> RunningProcessNames() => Processes;
    }

    static string WriteTempFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    static string ReadTempFile(string path) => File.ReadAllText(path, Encoding.UTF8);

    static string Sha256Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    static string Sha256Hex(string text) => Sha256Hex(Encoding.UTF8.GetBytes(text));

    static async Task<string> WriteBackupAsync(string path, params (string Entry, string Content)[] files)
    {
        var items = files.Select(f => TestBackups.Text(f.Entry, f.Content)).ToArray();
        return await TestBackups.WriteAsync(path, items);
    }

    static async Task<string> WriteLegacyBackupAsync(string path, params (string Entry, string Content)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false, Encoding.UTF8);
        foreach (var (entry, content) in files)
        {
            var zipEntry = zip.CreateEntry(entry, CompressionLevel.Optimal);
            await using var output = zipEntry.Open();
            await output.WriteAsync(Encoding.UTF8.GetBytes(content));
        }
        return path;
    }

    static void AssertNoRestoreTemps(string root)
    {
        if (!Directory.Exists(root)) return;
        var leftovers = Directory.EnumerateFiles(root, ".xivbackup-restore-*.tmp", SearchOption.AllDirectories).ToList();
        Assert.True(leftovers.Count == 0);
    }

    static async Task<RestoreResult> RestoreAsync(RestoreService service, string backupPath, string launcher,
        string dataDir, FakeProbe probe, CancellationToken token = default, List<RestoreProgress>? progress = null)
    {
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, token);
        return await service.RestoreAsync(archive, backupPath, launcher, dataDir, progress is null ? null : new SyncProgress(progress), token);
    }

    sealed class SyncProgress(List<RestoreProgress> messages) : IProgress<RestoreProgress>
    {
        public void Report(RestoreProgress value) => messages.Add(value);
    }

    sealed class CancelingProgress(Action<string> onMessage) : IProgress<RestoreProgress>
    {
        public void Report(RestoreProgress value) => onMessage(value.Message);
    }

    static int SnapshotFolderCount(string dataDir)
    {
        string root = Path.Combine(dataDir, "snapshots");
        return Directory.Exists(root) ? Directory.GetDirectories(root).Length : 0;
    }

    public static async Task RestoreOverwritesAddsOnlyAndPreservesExtraFiles()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string oldPenumbra = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json"), """{"old":true}""");
        string oldCollection = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json"), """{"old":"a"}""");
        string stray = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "stray.txt"), "keep me");
        string oldDalamud = WriteTempFile(Path.Combine(launcher, "dalamudConfig.json"), """{"oldDalamud":true}""");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra.json", """{"new":true}"""),
            ("penumbra/Penumbra/collections/a.json", """{"new":"a"}"""),
            ("penumbra/Penumbra/collections/new.json", """{"newFile":true}"""),
            ("dalamud/dalamudConfig.json", """{"newDalamud":true}"""));
        var fixedTime = new DateTime(2026, 12, 30, 15, 4, 5);
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = fixedTime };
        var progress = new List<RestoreProgress>();
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe, progress: progress);
        Assert.Equal(RestoreOutcome.Success, result.Outcome);
        Assert.Equal(1, result.FilesAdded);
        Assert.Equal(3, result.FilesOverwritten);
        Assert.Equal(0, result.FilesUnchanged);
        Assert.True(!result.RollbackAttempted && result.RollbackSucceeded);
        Assert.Equal(0, result.Errors.Count);
        Assert.Equal("""{"new":true}""", ReadTempFile(oldPenumbra));
        Assert.Equal("""{"new":"a"}""", ReadTempFile(oldCollection));
        Assert.Equal("""{"newFile":true}""", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "new.json")));
        Assert.Equal("""{"newDalamud":true}""", ReadTempFile(oldDalamud));
        Assert.Equal("keep me", ReadTempFile(stray));
        AssertNoRestoreTemps(launcher);

        string expectedSnapshot = Path.Combine(dataDir, "snapshots", "restore-2026-12-30_150405");
        Assert.Equal(Path.GetFullPath(expectedSnapshot), result.SnapshotPath);
        Assert.True(Directory.Exists(expectedSnapshot));
        Assert.Equal("""{"old":true}""", ReadTempFile(Path.Combine(expectedSnapshot, "pluginConfigs", "Penumbra.json")));
        Assert.Equal("""{"old":"a"}""", ReadTempFile(Path.Combine(expectedSnapshot, "pluginConfigs", "Penumbra", "collections", "a.json")));
        Assert.Equal("keep me", ReadTempFile(Path.Combine(expectedSnapshot, "pluginConfigs", "Penumbra", "stray.txt")));
        Assert.Equal("""{"oldDalamud":true}""", ReadTempFile(Path.Combine(expectedSnapshot, "dalamudConfig.json")));

        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(expectedSnapshot, "snapshot.json")));
        var root = manifest.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("2026-12-30 15:04:05", root.GetProperty("createdAt").GetString());
        Assert.Equal(Path.GetFullPath(backupPath), root.GetProperty("sourceBackup").GetString());
        Assert.Equal(Path.GetFullPath(launcher), root.GetProperty("targetXIVLauncherDir").GetString());
        var files = root.GetProperty("files").EnumerateArray().ToList();
        string[] expectedPaths =
        [
            "dalamudConfig.json",
            "pluginConfigs/Penumbra.json",
            "pluginConfigs/Penumbra/collections/a.json",
            "pluginConfigs/Penumbra/stray.txt"
        ];
        Assert.Equal(expectedPaths.Length + 1, Directory.GetFiles(expectedSnapshot, "*", SearchOption.AllDirectories).Length);
        Assert.Equal(string.Join("|", expectedPaths), string.Join("|", files.Select(f => f.GetProperty("path").GetString())));
        foreach (var file in files)
        {
            string relative = file.GetProperty("path").GetString()!;
            string diskPath = Path.Combine(expectedSnapshot, Path.Combine(relative.Split('/')));
            byte[] bytes = File.ReadAllBytes(diskPath);
            Assert.Equal((long)bytes.Length, file.GetProperty("length").GetInt64());
            Assert.Equal(Sha256Hex(bytes), file.GetProperty("sha256").GetString());
        }
        string messages = string.Join("|", progress.Select(p => p.Message));
        Assert.True(messages.Contains("Verifying", StringComparison.OrdinalIgnoreCase));
        Assert.True(messages.Contains("snapshot", StringComparison.OrdinalIgnoreCase));
        Assert.True(messages.Contains("Staging", StringComparison.OrdinalIgnoreCase));
        Assert.True(messages.Contains("Applying", StringComparison.OrdinalIgnoreCase));
        using (var reopen = await BackupArchiveReader.OpenAsync(backupPath, null, default))
        {
            var preflight = service.CheckPreflight(reopen, launcher, dataDir);
            Assert.True(preflight.CanRestore);
        }
    }

    public static async Task RestoreSkipsUnchangedAndReportsNothingToDo()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json"), """{"same":true}""");
        WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json"), """{"same":"a"}""");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra.json", """{"same":true}"""),
            ("penumbra/Penumbra/collections/a.json", """{"same":"a"}"""));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Success, result.Outcome);
        Assert.Equal(0, result.FilesAdded);
        Assert.Equal(0, result.FilesOverwritten);
        Assert.Equal(2, result.FilesUnchanged);
        Assert.True(result.SnapshotPath is null);
        Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RestorePreflightRejectsInvalidRequestsAndRunningProcesses()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(dataDir);
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/collections/a.json", "{}"));
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        var probe = new FakeProbe();
        var service = new RestoreService(probe);

        var missing = service.CheckPreflight(archive, Path.Combine(temp.Path, "missing-launcher"), dataDir);
        Assert.True(!missing.CanRestore && missing.FatalReason!.Contains("not found"));
        var blank = service.CheckPreflight(archive, " ", dataDir);
        Assert.True(!blank.CanRestore && blank.FatalReason!.Contains("empty"));
        var readOnly = service.CheckPreflight(archive, launcher, dataDir);
        Assert.True(readOnly.CanRestore);
        var unwritable = new RestoreService(new FakeProbe { Writable = false }).CheckPreflight(archive, launcher, dataDir);
        Assert.True(!unwritable.CanRestore && unwritable.FatalReason!.Contains("writable"));

        string noContentPath = Path.Combine(temp.Path, "no-content.zip");
        await WriteBackupAsync(noContentPath, ("manifest/mods.json", "{}"));
        using (var noContent = await BackupArchiveReader.OpenAsync(noContentPath, null, default))
        {
            var none = service.CheckPreflight(noContent, launcher, dataDir);
            Assert.True(!none.CanRestore && none.FatalReason!.Contains("no Penumbra or Dalamud", StringComparison.OrdinalIgnoreCase));
        }

        string blockedData = Path.Combine(temp.Path, "blocked-data");
        Directory.CreateDirectory(blockedData);
        File.WriteAllText(Path.Combine(blockedData, "snapshots"), "not a directory");
        var blocked = service.CheckPreflight(archive, launcher, blockedData);
        Assert.True(!blocked.CanRestore);
        var blockedResult = await RestoreAsync(service, backupPath, launcher, blockedData, probe);
        Assert.Equal(RestoreOutcome.Failed, blockedResult.Outcome);
        Assert.True(!Directory.Exists(Path.Combine(launcher, "pluginConfigs")));

        foreach (string process in new[] { "ffxiv_dx11", "XIVLAUNCHER" })
        {
            var runningProbe = new FakeProbe();
            runningProbe.Processes.Add(process);
            var runningService = new RestoreService(runningProbe);
            var preflight = runningService.CheckPreflight(archive, launcher, dataDir);
            Assert.True(!preflight.CanRestore);
            Assert.True(preflight.FatalReason!.Contains("Close FINAL FANTASY XIV and XIVLauncher"));
            var result = await RestoreAsync(runningService, backupPath, launcher, dataDir, runningProbe);
            Assert.Equal(RestoreOutcome.Failed, result.Outcome);
            Assert.True(result.Errors.Any(e => e.Contains("Close FINAL FANTASY XIV and XIVLauncher")));
            Assert.True(!Directory.Exists(Path.Combine(launcher, "pluginConfigs")));
            Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        }

        string outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        WriteTempFile(Path.Combine(outside, "escape.json"), "secret");
        string penumbraDir = Path.Combine(launcher, "pluginConfigs", "Penumbra");
        Directory.CreateDirectory(Path.GetDirectoryName(penumbraDir)!);
        var mklink = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", penumbraDir, outside },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        string linkError = mklink.StandardError.ReadToEnd();
        mklink.WaitForExit();
        if (mklink.ExitCode != 0) throw new Exception("Could not create test junction: " + linkError);
        try
        {
            string linkBackupPath = Path.Combine(temp.Path, "link-backup.zip");
            await WriteBackupAsync(linkBackupPath, ("penumbra/Penumbra/escape.json", "overwrite"));
            using (var linkArchive = await BackupArchiveReader.OpenAsync(linkBackupPath, null, default))
            {
                var linkPreflight = service.CheckPreflight(linkArchive, launcher, dataDir);
                Assert.True(!linkPreflight.CanRestore);
                Assert.True(linkPreflight.FatalReason!.Contains("link or junction", StringComparison.OrdinalIgnoreCase));
                var linkResult = await service.RestoreAsync(linkArchive, linkBackupPath, launcher, dataDir, null, default);
                Assert.Equal(RestoreOutcome.Failed, linkResult.Outcome);
                Assert.Equal("secret", ReadTempFile(Path.Combine(outside, "escape.json")));
            }
            Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        }
        finally { Directory.Delete(penumbraDir); }
    }

    public static async Task RestoreVerificationFailureBlocksBeforeSnapshotOrWrites()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json"), "original");
        string backupPath = Path.Combine(temp.Path, "bad-checksums.zip");
        const string newContent = "new-content";
        string wrongHash = new('0', 64);
        string manifest = ChecksumManifest.Render([
            new EntryDigest("penumbra/Penumbra/collections/a.json", Encoding.UTF8.GetByteCount(newContent), wrongHash),
            new EntryDigest("RESTORE.md", 7, Sha256Hex("restore")),
            new EntryDigest("manifest/backup-report.txt", 6, Sha256Hex("report"))
        ]);
        await using (var stream = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false, Encoding.UTF8))
        {
            foreach (var (name, content) in new[]
            {
                ("penumbra/Penumbra/collections/a.json", newContent),
                ("RESTORE.md", "restore"),
                ("manifest/backup-report.txt", "report"),
                ("manifest/checksums.json", manifest)
            })
            {
                var entry = zip.CreateEntry(name);
                await using var output = entry.Open();
                await output.WriteAsync(Encoding.UTF8.GetBytes(content));
            }
        }
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Failed, result.Outcome);
        Assert.True(result.Errors.Any(e => e.Contains("SHA-256 mismatch", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal("original", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json")));
        Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RestoreAcceptsLegacyVerifiedArchiveAndEncryptedArchive()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(dataDir);
        string legacyPath = Path.Combine(temp.Path, "legacy.zip");
        await WriteLegacyBackupAsync(legacyPath,
            ("RESTORE.md", "restore"),
            ("pluginConfigs/stray.txt", "not mapped"), // ignored top-level
            ("penumbra/Penumbra/collections/a.json", """{"legacy":true}"""));
        var probe = new FakeProbe();
        var service = new RestoreService(probe);
        var legacy = await RestoreAsync(service, legacyPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Success, legacy.Outcome);
        Assert.Equal("""{"legacy":true}""", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json")));
        Assert.True(Directory.Exists(legacy.SnapshotPath));

        string encryptedPath = Path.Combine(temp.Path, "encrypted.zip");
        await TestBackups.WriteEncryptedAsync(encryptedPath, "secret-pass",
            TestBackups.Text("penumbra/Penumbra.json", """{"encrypted":true}"""),
            TestBackups.Text("dalamud/dalamudConfig.json", """{"dalamud":true}"""));
        using (var archive = await BackupArchiveReader.OpenAsync(encryptedPath, "secret-pass", default))
        {
            var result = await service.RestoreAsync(archive, encryptedPath, launcher, dataDir, null, default);
            Assert.Equal(RestoreOutcome.Success, result.Outcome);
            Assert.Equal(2, result.FilesAdded);
            Assert.Equal("""{"encrypted":true}""", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json")));
            Assert.Equal("""{"dalamud":true}""", ReadTempFile(Path.Combine(launcher, "dalamudConfig.json")));
        }
        await Assert.ThrowsAsync<BackupPasswordException>(() => BackupArchiveReader.OpenAsync(encryptedPath, "wrong-pass", default));
        await Assert.ThrowsAsync<BackupPasswordRequiredException>(() => BackupArchiveReader.OpenAsync(encryptedPath, null, default));
    }

    public static async Task SnapshotManifestIsCultureInvariantAndUsesRelativePaths()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            using var temp = new TempDirectory();
            string launcher = Path.Combine(temp.Path, "launcher");
            string dataDir = Path.Combine(temp.Path, "data");
            Directory.CreateDirectory(dataDir);
            WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json"), "old");
            string backupPath = Path.Combine(temp.Path, "backup.zip");
            await WriteBackupAsync(backupPath, ("penumbra/Penumbra.json", "new"));
            var probe = new FakeProbe();
            var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
            var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
            Assert.Equal(RestoreOutcome.Success, result.Outcome);
            Assert.Equal(Path.Combine(dataDir, "snapshots", "restore-2026-12-30_150405"), result.SnapshotPath);
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(result.SnapshotPath!, "snapshot.json")));
            Assert.Equal("2026-12-30 15:04:05", doc.RootElement.GetProperty("createdAt").GetString());
            var file = doc.RootElement.GetProperty("files")[0];
            Assert.Equal("pluginConfigs/Penumbra.json", file.GetProperty("path").GetString());
            Assert.Equal(3L, file.GetProperty("length").GetInt64());
            Assert.Equal(Sha256Hex("old"), file.GetProperty("sha256").GetString());
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    public static async Task SnapshotCollisionUsesNextSuffix()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string target = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json"), "old");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra.json", "new"));
        var fixedTime = new DateTime(2026, 12, 30, 15, 4, 5);
        string baseFolder = Path.Combine(dataDir, "snapshots", "restore-2026-12-30_150405");
        Directory.CreateDirectory(Path.Combine(baseFolder, "pluginConfigs"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = fixedTime };
        var first = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(baseFolder + "-1", first.SnapshotPath);
        Assert.Equal("new", ReadTempFile(target));
        WriteTempFile(target, "old-again");
        var second = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(baseFolder + "-2", second.SnapshotPath);
        Assert.True(Directory.Exists(first.SnapshotPath) && Directory.Exists(second.SnapshotPath));
    }

    public static async Task RestoreHandlesTargetIoFailureBeforeAndDuringApply()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json"));
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/collections/a.json", "new"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var directoryResult = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Failed, directoryResult.Outcome);
        Assert.True(directoryResult.Errors.Any(e => e.Contains("folder", StringComparison.OrdinalIgnoreCase)));
        Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        AssertNoRestoreTemps(launcher);

        string lockedLauncher = Path.Combine(temp.Path, "locked-launcher");
        string lockedFile = WriteTempFile(Path.Combine(lockedLauncher, "pluginConfigs", "Penumbra", "collections", "a.json"), "old");
        using (var handle = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var lockedResult = await RestoreAsync(service, backupPath, lockedLauncher, dataDir, probe);
            Assert.Equal(RestoreOutcome.Failed, lockedResult.Outcome);
            Assert.True(lockedResult.Errors.Count > 0);
            Assert.True(!Directory.Exists(Path.Combine(dataDir, "snapshots")));
        }
        Assert.Equal("old", ReadTempFile(lockedFile));
        AssertNoRestoreTemps(lockedLauncher);
    }

    public static async Task RestoreAllChangedFilesAreAddedWhenTargetMissing()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(dataDir);
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/collections/a.json", """{"a":1}"""));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Success, result.Outcome);
        Assert.Equal(1, result.FilesAdded);
        Assert.Equal(0, result.FilesOverwritten);
        Assert.Equal("""{"a":1}""", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json")));
        Assert.True(Directory.Exists(result.SnapshotPath));
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(result.SnapshotPath!, "snapshot.json")));
        Assert.Equal(0, doc.RootElement.GetProperty("files").GetArrayLength());
        AssertNoRestoreTemps(launcher);
    }

    public static async Task MidApplyFailureRollsBackOverwrittenAndNewFiles()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string newFile = Path.Combine(launcher, "pluginConfigs", "Penumbra", "new.json");
        string aFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old-a");
        string bFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "b.json"), "old-b");
        string stray = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "stray.txt"), "stray");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra/new.json", "new-file"),
            ("penumbra/Penumbra/a.json", "new-a"),
            ("penumbra/Penumbra/b.json", "new-b"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeApplyFile = path => { if (path == bFile) throw new IOException("simulated apply failure"); }
        };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Failed, result.Outcome);
        Assert.True(result.RollbackAttempted);
        Assert.True(result.RollbackSucceeded);
        Assert.True(result.Errors.Any(e => e.Contains("simulated apply failure")));
        Assert.True(result.SnapshotPath is not null && Directory.Exists(result.SnapshotPath));
        Assert.True(!File.Exists(newFile));
        Assert.Equal("old-a", ReadTempFile(aFile));
        Assert.Equal("old-b", ReadTempFile(bFile));
        Assert.Equal("stray", ReadTempFile(stray));
        Assert.Equal("old-a", ReadTempFile(Path.Combine(result.SnapshotPath!, "pluginConfigs", "Penumbra", "a.json")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RollbackFailureIsReportedWithSnapshotPath()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string aFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old-a");
        string bFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "b.json"), "old-b");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra/a.json", "new-a"),
            ("penumbra/Penumbra/b.json", "new-b"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeApplyFile = path => { if (path == bFile) throw new IOException("simulated apply failure"); },
            BeforeRollbackFile = _ => throw new IOException("simulated rollback failure")
        };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Failed, result.Outcome);
        Assert.True(result.RollbackAttempted);
        Assert.True(!result.RollbackSucceeded);
        Assert.True(result.Errors.Any(e => e.Contains("simulated apply failure")));
        Assert.True(result.Errors.Any(e => e.Contains("simulated rollback failure")));
        Assert.True(result.SnapshotPath is not null && Directory.Exists(result.SnapshotPath));
        Assert.Equal("new-a", ReadTempFile(aFile));
        Assert.Equal("old-b", ReadTempFile(bFile));
        Assert.Equal("old-a", ReadTempFile(Path.Combine(result.SnapshotPath!, "pluginConfigs", "Penumbra", "a.json")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task CancellationBeforeApplyRemovesSnapshotAndTemps()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string aFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old-a");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra/new.json", "new-file"),
            ("penumbra/Penumbra/a.json", "new-a"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        using var cts = new CancellationTokenSource();
        var progress = new CancelingProgress(message => { if (message.StartsWith("Staging", StringComparison.Ordinal)) cts.Cancel(); });
        var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, progress, cts.Token);
        Assert.Equal(RestoreOutcome.Canceled, result.Outcome);
        Assert.True(!result.RollbackAttempted);
        Assert.True(result.SnapshotPath is null);
        Assert.Equal(0, SnapshotFolderCount(dataDir));
        Assert.Equal("old-a", ReadTempFile(aFile));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "new.json")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task CancellationDuringApplyRollsBack()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string newFile = Path.Combine(launcher, "pluginConfigs", "Penumbra", "new.json");
        string aFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old-a");
        string bFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "b.json"), "old-b");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra/new.json", "new-file"),
            ("penumbra/Penumbra/a.json", "new-a"),
            ("penumbra/Penumbra/b.json", "new-b"));
        var probe = new FakeProbe();
        using var cts = new CancellationTokenSource();
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeApplyFile = path => { if (path == bFile) cts.Cancel(); }
        };
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, cts.Token);
        Assert.Equal(RestoreOutcome.Canceled, result.Outcome);
        Assert.True(result.RollbackAttempted);
        Assert.True(result.RollbackSucceeded);
        Assert.True(result.SnapshotPath is not null && Directory.Exists(result.SnapshotPath));
        Assert.True(result.Summary.Contains("canceled", StringComparison.OrdinalIgnoreCase));
        Assert.True(result.Summary.Contains("rolled back", StringComparison.OrdinalIgnoreCase));
        Assert.True(!File.Exists(newFile));
        Assert.Equal("old-a", ReadTempFile(aFile));
        Assert.Equal("old-b", ReadTempFile(bFile));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task ApplyFailureOnFirstFileRemovesSnapshot()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/new.json", "new-file"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeApplyFile = _ => throw new IOException("first apply failure")
        };
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Failed, result.Outcome);
        Assert.True(!result.RollbackAttempted);
        Assert.True(result.SnapshotPath is null);
        Assert.Equal(0, SnapshotFolderCount(dataDir));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "new.json")));
        AssertNoRestoreTemps(launcher);
    }

    static void CreateJunction(string linkPath, string targetPath)
    {
        var start = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", linkPath, targetPath },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        string error = start.StandardError.ReadToEnd();
        start.WaitForExit();
        if (start.ExitCode != 0) throw new Exception("Could not create test junction: " + error);
    }

    public static async Task RestoreCreatesMissingDataFolder()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        Directory.CreateDirectory(launcher);
        string dataDir = Path.Combine(temp.Path, "missing-parent", "nested-data");
        Assert.True(!Directory.Exists(dataDir));
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/collections/a.json", "new"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe);
        var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Success, result.Outcome);
        Assert.True(result.SnapshotPath is not null && Directory.Exists(result.SnapshotPath));
        Assert.True(result.SnapshotPath!.StartsWith(Path.Combine(Path.GetFullPath(dataDir), "snapshots"),
            StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(result.SnapshotPath!, "snapshot.json")));
        Assert.Equal("new", ReadTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections", "a.json")));

        string blockedRoot = Path.Combine(temp.Path, "blocked-file");
        File.WriteAllText(blockedRoot, "not a folder");
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        var blocked = service.CheckPreflight(archive, launcher, Path.Combine(blockedRoot, "data"));
        Assert.True(!blocked.CanRestore);
        Assert.True(blocked.FatalReason!.Contains("data folder", StringComparison.OrdinalIgnoreCase));
    }

    public static async Task RestoreRejectsInvalidMappingArchiveWithoutWrites()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(dataDir);
        string backupPath = Path.Combine(temp.Path, "invalid-mapping.zip");
        await TestBackups.WriteAsync(backupPath,
            TestBackups.Text("penumbra/Penumbra/valid.json", "should-not-write"),
            TestBackups.Text("penumbra/notes.txt", "unsupported"),
            TestBackups.Text("penumbra/Penumbra/../escape.json", "traversal"),
            TestBackups.Text("penumbra/Penumbra/a.json", "a"),
            TestBackups.Text("penumbra/Penumbra/A.json", "A"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe);
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        var preflight = service.CheckPreflight(archive, launcher, dataDir);
        Assert.True(!preflight.CanRestore);
        Assert.True(preflight.FatalReason!.Contains("Unsupported Penumbra entry"));
        var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, default);
        Assert.Equal(RestoreOutcome.Failed, result.Outcome);
        Assert.True(result.Errors.Any(e => e.Contains("Unsupported Penumbra entry") || e.Contains("Unsafe Penumbra entry")));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "valid.json")));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json")));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "escape.json")));
        Assert.True(!File.Exists(Path.Combine(launcher, "escape.json")));
        Assert.Equal(0, SnapshotFolderCount(dataDir));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RestoreRejectsTargetFileReparsePoint()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        WriteTempFile(Path.Combine(outside, "keep.txt"), "outside");
        string penumbraDir = Path.Combine(launcher, "pluginConfigs", "Penumbra");
        Directory.CreateDirectory(penumbraDir);
        string targetJunction = Path.Combine(penumbraDir, "a.json");
        CreateJunction(targetJunction, outside);
        try
        {
            string backupPath = Path.Combine(temp.Path, "backup.zip");
            await WriteBackupAsync(backupPath, ("penumbra/Penumbra/a.json", "overwrite"));
            var probe = new FakeProbe();
            var service = new RestoreService(probe);
            using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
            var preflight = service.CheckPreflight(archive, launcher, dataDir);
            Assert.True(!preflight.CanRestore);
            Assert.True(preflight.FatalReason!.Contains("link or junction", StringComparison.OrdinalIgnoreCase));
            var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, default);
            Assert.Equal(RestoreOutcome.Failed, result.Outcome);
            Assert.Equal("outside", ReadTempFile(Path.Combine(outside, "keep.txt")));
            Assert.True(result.SnapshotPath is null);
            Assert.Equal(0, SnapshotFolderCount(dataDir));
        }
        finally
        {
            if (Directory.Exists(targetJunction)) Directory.Delete(targetJunction);
        }
    }

    public static async Task RestoreSnapshotCopyFailureLeavesTargetsUntouched()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string target = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old");
        string locked = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "stray.txt"), "locked");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/a.json", "new"));
        var probe = new FakeProbe();
        var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        using (var handle = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
            var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, default);
            Assert.Equal(RestoreOutcome.Failed, result.Outcome);
            Assert.True(result.SnapshotPath is null);
            Assert.Equal(0, SnapshotFolderCount(dataDir));
            Assert.Equal("old", ReadTempFile(target));
        }
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RestoreSnapshotsOnlyAffectedComponents()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra.json"), "old-penumbra");
        WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old-a");
        WriteTempFile(Path.Combine(launcher, "dalamudConfig.json"), "old-dalamud");
        string penumbraBackup = Path.Combine(temp.Path, "penumbra-backup.zip");
        await WriteBackupAsync(penumbraBackup, ("penumbra/Penumbra/a.json", "new-a"));
        var probe = new FakeProbe();
        var penumbraService = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var penumbraResult = await RestoreAsync(penumbraService, penumbraBackup, launcher, dataDir, probe);
        Assert.Equal(RestoreOutcome.Success, penumbraResult.Outcome);
        Assert.True(File.Exists(Path.Combine(penumbraResult.SnapshotPath!, "pluginConfigs", "Penumbra.json")));
        Assert.True(File.Exists(Path.Combine(penumbraResult.SnapshotPath!, "pluginConfigs", "Penumbra", "a.json")));
        Assert.True(!File.Exists(Path.Combine(penumbraResult.SnapshotPath!, "dalamudConfig.json")));

        string launcher2 = Path.Combine(temp.Path, "launcher2");
        string dataDir2 = Path.Combine(temp.Path, "data2");
        Directory.CreateDirectory(dataDir2);
        WriteTempFile(Path.Combine(launcher2, "pluginConfigs", "Penumbra.json"), "old-penumbra");
        WriteTempFile(Path.Combine(launcher2, "dalamudConfig.json"), "old-dalamud");
        string dalamudBackup = Path.Combine(temp.Path, "dalamud-backup.zip");
        await WriteBackupAsync(dalamudBackup, ("dalamud/dalamudConfig.json", "new-dalamud"));
        var dalamudService = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
        var dalamudResult = await RestoreAsync(dalamudService, dalamudBackup, launcher2, dataDir2, probe);
        Assert.Equal(RestoreOutcome.Success, dalamudResult.Outcome);
        Assert.True(File.Exists(Path.Combine(dalamudResult.SnapshotPath!, "dalamudConfig.json")));
        Assert.True(!File.Exists(Path.Combine(dalamudResult.SnapshotPath!, "pluginConfigs", "Penumbra.json")));
    }

    public static async Task RestoreCancellationMidStagingCleansPartialTemps()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(dataDir);
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath,
            ("penumbra/Penumbra/a.json", "new-a"),
            ("penumbra/Penumbra/b.json", "new-b"));
        var probe = new FakeProbe();
        using var cts = new CancellationTokenSource();
        bool staged = false;
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            AfterStageFile = _ => { staged = true; cts.Cancel(); }
        };
        using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
        var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, cts.Token);
        Assert.Equal(RestoreOutcome.Canceled, result.Outcome);
        Assert.True(staged);
        Assert.True(result.SnapshotPath is null);
        Assert.Equal(0, SnapshotFolderCount(dataDir));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json")));
        Assert.True(!File.Exists(Path.Combine(launcher, "pluginConfigs", "Penumbra", "b.json")));
        AssertNoRestoreTemps(launcher);
    }

    public static async Task RestoreRevalidatesTargetsBeforeStaging()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        WriteTempFile(Path.Combine(outside, "keep.txt"), "outside");
        string penumbraDir = Path.Combine(launcher, "pluginConfigs", "Penumbra");
        Directory.CreateDirectory(Path.GetDirectoryName(penumbraDir)!);
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/a.json", "new"));
        var probe = new FakeProbe();
        bool injected = false;
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeStaging = () =>
            {
                if (injected) return;
                injected = true;
                CreateJunction(penumbraDir, outside);
            }
        };
        try
        {
            using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
            var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, default);
            Assert.Equal(RestoreOutcome.Failed, result.Outcome);
            Assert.True(injected);
            Assert.True(result.SnapshotPath is null);
            Assert.True(result.Errors.Any(e => e.Contains("link or junction", StringComparison.OrdinalIgnoreCase)));
            Assert.Equal(0, SnapshotFolderCount(dataDir));
            Assert.True(!File.Exists(Path.Combine(outside, "a.json")));
            Assert.Equal("outside", ReadTempFile(Path.Combine(outside, "keep.txt")));
            AssertNoRestoreTemps(launcher);
        }
        finally { if (Directory.Exists(penumbraDir)) Directory.Delete(penumbraDir); }
    }

    public static async Task RestoreRevalidatesTargetBeforeApplyMove()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        string targetFile = WriteTempFile(Path.Combine(launcher, "pluginConfigs", "Penumbra", "a.json"), "old");
        string backupPath = Path.Combine(temp.Path, "backup.zip");
        await WriteBackupAsync(backupPath, ("penumbra/Penumbra/a.json", "new"));
        var probe = new FakeProbe();
        string? junction = null;
        var service = new RestoreService(probe)
        {
            SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5),
            BeforeApplyFile = path =>
            {
                File.Delete(path);
                junction = path;
                CreateJunction(path, outside);
            }
        };
        try
        {
            using var archive = await BackupArchiveReader.OpenAsync(backupPath, null, default);
            var result = await service.RestoreAsync(archive, backupPath, launcher, dataDir, null, default);
            Assert.Equal(RestoreOutcome.Failed, result.Outcome);
            Assert.True(result.Errors.Any(e => e.Contains("link or junction", StringComparison.OrdinalIgnoreCase)));
            Assert.True(!File.Exists(Path.Combine(outside, "a.json")));
            Assert.True(result.SnapshotPath is null);
            Assert.Equal(0, SnapshotFolderCount(dataDir));
            AssertNoRestoreTemps(launcher);
        }
        finally { if (junction is not null && Directory.Exists(junction)) Directory.Delete(junction); }
    }

    public static async Task SnapshotSkipsReparsePointDirectories()
    {
        using var temp = new TempDirectory();
        string launcher = Path.Combine(temp.Path, "launcher");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(dataDir);
        string outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        WriteTempFile(Path.Combine(outside, "secret.txt"), "secret");
        string penumbraDir = Path.Combine(launcher, "pluginConfigs", "Penumbra");
        Directory.CreateDirectory(penumbraDir);
        string linkDir = Path.Combine(penumbraDir, "linked");
        var mklink = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", linkDir, outside },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        string linkError = mklink.StandardError.ReadToEnd();
        mklink.WaitForExit();
        if (mklink.ExitCode != 0) throw new Exception("Could not create test junction: " + linkError);
        WriteTempFile(Path.Combine(penumbraDir, "normal.json"), "old");
        try
        {
            string backupPath = Path.Combine(temp.Path, "backup.zip");
            await WriteBackupAsync(backupPath, ("penumbra/Penumbra/normal.json", "new"));
            var probe = new FakeProbe();
            var service = new RestoreService(probe) { SnapshotTimestampOverride = new DateTime(2026, 12, 30, 15, 4, 5) };
            var result = await RestoreAsync(service, backupPath, launcher, dataDir, probe);
            Assert.Equal(RestoreOutcome.Success, result.Outcome);
            Assert.Equal("new", ReadTempFile(Path.Combine(penumbraDir, "normal.json")));
            Assert.True(File.Exists(Path.Combine(result.SnapshotPath!, "pluginConfigs", "Penumbra", "normal.json")));
            Assert.True(!File.Exists(Path.Combine(result.SnapshotPath!, "pluginConfigs", "Penumbra", "linked", "secret.txt")));
            Assert.Equal("secret", ReadTempFile(Path.Combine(outside, "secret.txt")));
        }
        finally { Directory.Delete(linkDir); }
    }
}
