using System.Globalization;
using System.IO.Compression;
using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class HistoryTests
{
    static string Report(DateTime generated, int warnings, int errors) =>
        "XivBackup Report\n" +
        $"Generated: {generated.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\n" +
        $"Warnings ({warnings}):\n  (none)\n" +
        $"Errors ({errors}):\n  (none)\n";

    static async Task<string> CreateVerified(string directory, string fileName, string report)
    {
        var path = Path.Combine(directory, fileName);
        var result = await new VerifiedZipWriter().WriteAsync(path,
            [new("RESTORE.md", Content: [1], Required: true)], _ => report, default);
        return result.Path;
    }

    static string CreateLegacy(string directory, string fileName, string? report)
    {
        var path = Path.Combine(directory, fileName);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (report is not null)
        {
            var entry = zip.CreateEntry(BackupFormat.ReportEntry);
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes(report));
        }
        else
        {
            var entry = zip.CreateEntry("RESTORE.md");
            using var stream = entry.Open();
            stream.Write([1]);
        }
        return path;
    }

    public static Task BackupFileNamesMatchPatternAndSortCollisions()
    {
        Assert.True(BackupFileNames.IsBackupName("FFXIV-Backup-2026-12-29_091000.zip"));
        Assert.True(BackupFileNames.TryParse("FFXIV-Backup-2026-12-29_091000.zip", out var timestamp, out int collision));
        Assert.Equal(new DateTime(2026, 12, 29, 9, 10, 0), timestamp);
        Assert.Equal(0, collision);
        Assert.True(BackupFileNames.TryParse("FFXIV-Backup-2026-12-29_091000-2.zip", out _, out int collision2));
        Assert.Equal(2, collision2);
        foreach (var invalid in new[]
        {
            "FFXIV-Backup-x.zip",
            "other.zip",
            "FFXIV-Backup-2026-12-29_091000.zip.tmp",
            "FFXIV-Backup-2026-12-29_091000-0.zip",
            "FFXIV-Backup-2026-99-99_091000.zip",
            "dir/FFXIV-Backup-2026-12-29_091000.zip"
        })
        {
            Assert.True(!BackupFileNames.IsBackupName(invalid));
            Assert.True(!BackupFileNames.TryParse(invalid, out _, out _));
        }
        var names = new List<string>
        {
            "FFXIV-Backup-2026-12-28_100000.zip",
            "FFXIV-Backup-2026-12-29_091000.zip",
            "FFXIV-Backup-2026-12-29_091000-2.zip",
            "FFXIV-Backup-2026-12-29_091000-10.zip"
        };
        names.Sort(BackupFileNames.CompareNewestFirst);
        Assert.Equal("FFXIV-Backup-2026-12-29_091000-10.zip|FFXIV-Backup-2026-12-29_091000-2.zip|" +
            "FFXIV-Backup-2026-12-29_091000.zip|FFXIV-Backup-2026-12-28_100000.zip", string.Join("|", names));
        return Task.CompletedTask;
    }

    public static async Task HistoryScanReadsReportsAndChecksumState()
    {
        using var temp = new TempDirectory();
        var okPath = await CreateVerified(temp.Path, "FFXIV-Backup-2026-12-29_091000.zip",
            Report(new DateTime(2026, 12, 29, 9, 10, 0), 0, 0));
        CreateLegacy(temp.Path, "FFXIV-Backup-2026-12-28_203100.zip",
            Report(new DateTime(2026, 12, 28, 20, 31, 5), 2, 0));
        File.WriteAllBytes(Path.Combine(temp.Path, "FFXIV-Backup-2026-12-27_080000.zip"), [1, 2, 3, 4]);
        await CreateVerified(temp.Path, "FFXIV-Backup-2026-12-26_070000.zip",
            Report(new DateTime(2026, 12, 26, 7, 0, 0), 0, 1));
        CreateLegacy(temp.Path, "FFXIV-Backup-2026-12-25_080000.zip", null);
        File.WriteAllText(Path.Combine(temp.Path, "other.zip"), "not a backup");
        File.WriteAllText(Path.Combine(temp.Path, "notes.txt"), "notes");

        var entries = await BackupHistoryScanner.ScanAsync(temp.Path, default);
        Assert.Equal(5, entries.Count);
        Assert.Equal("FFXIV-Backup-2026-12-29_091000.zip|FFXIV-Backup-2026-12-28_203100.zip|" +
            "FFXIV-Backup-2026-12-27_080000.zip|FFXIV-Backup-2026-12-26_070000.zip|FFXIV-Backup-2026-12-25_080000.zip",
            string.Join("|", entries.Select(e => e.FileName)));

        var ok = entries[0];
        Assert.Equal(BackupReportStatus.Ok, ok.Status);
        Assert.Equal(BackupChecksumState.Sha256, ok.Checksums);
        Assert.Equal(new DateTime(2026, 12, 29, 9, 10, 0), ok.Timestamp);
        Assert.Equal(new FileInfo(okPath).Length, ok.SizeBytes);
        Assert.Equal(0, ok.WarningCount);
        Assert.Equal(0, ok.ErrorCount);

        var legacy = entries[1];
        Assert.Equal(BackupReportStatus.Warnings, legacy.Status);
        Assert.Equal(BackupChecksumState.Legacy, legacy.Checksums);
        Assert.Equal(2, legacy.WarningCount);
        Assert.Equal(0, legacy.ErrorCount);
        Assert.Equal(new DateTime(2026, 12, 28, 20, 31, 5), legacy.Timestamp);

        var corrupt = entries[2];
        Assert.Equal(BackupReportStatus.Unknown, corrupt.Status);
        Assert.Equal(BackupChecksumState.Unknown, corrupt.Checksums);
        Assert.True(!string.IsNullOrWhiteSpace(corrupt.Detail));

        var failed = entries[3];
        Assert.Equal(BackupReportStatus.Failed, failed.Status);
        Assert.Equal(BackupChecksumState.Sha256, failed.Checksums);
        Assert.Equal(1, failed.ErrorCount);

        var missingReport = entries[4];
        Assert.Equal(BackupReportStatus.Unknown, missingReport.Status);
        Assert.Equal(BackupChecksumState.Legacy, missingReport.Checksums);
        Assert.True(missingReport.Detail.Contains("missing", StringComparison.OrdinalIgnoreCase));
    }

    static void RewriteZip(string source, string destination, Action<Dictionary<string, byte[]>> mutate)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var zip = ZipFile.OpenRead(source))
        {
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                entries[entry.FullName] = memory.ToArray();
            }
        }
        mutate(entries);
        using var output = ZipFile.Open(destination, ZipArchiveMode.Create);
        foreach (var (name, bytes) in entries)
        {
            var entry = output.CreateEntry(name,
                name == BackupFormat.EncryptedPayloadEntry ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            using var stream = entry.Open();
            stream.Write(bytes);
        }
    }

    public static async Task HistoryScanMarksEncryptedArchives()
    {
        using var temp = new TempDirectory();
        string encrypted = (await new VerifiedZipWriter { EncryptionIterationsOverride = 1000 }.WriteAsync(
            Path.Combine(temp.Path, "FFXIV-Backup-2026-12-29_091000.zip"),
            [new("RESTORE.md", Content: Encoding.UTF8.GetBytes("restore"), Required: true)],
            _ => Report(new DateTime(2026, 12, 29, 9, 10, 0), 0, 0), default, new BackupEncryption("history-password"))).Path;
        string stripped = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-28_203100.zip");
        RewriteZip(encrypted, stripped, entries => entries.Remove(BackupFormat.EncryptionHeaderEntry));
        string badHeader = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-27_080000.zip");
        RewriteZip(encrypted, badHeader, entries => entries[BackupFormat.EncryptionHeaderEntry] = Encoding.UTF8.GetBytes("{"));
        CreateLegacy(temp.Path, "FFXIV-Backup-2026-12-26_070000.zip", Report(new DateTime(2026, 12, 26, 7, 0, 0), 0, 0));

        var entriesList = await BackupHistoryScanner.ScanAsync(temp.Path, default);
        Assert.Equal(4, entriesList.Count);

        var enc = entriesList[0];
        Assert.Equal(BackupReportStatus.Encrypted, enc.Status);
        Assert.Equal(BackupChecksumState.Encrypted, enc.Checksums);
        Assert.True(enc.Encrypted);
        Assert.Equal(new DateTime(2026, 12, 29, 9, 10, 0), enc.Timestamp);
        Assert.Equal(new FileInfo(encrypted).Length, enc.SizeBytes);
        Assert.Equal(0, enc.WarningCount);
        Assert.Equal(0, enc.ErrorCount);
        Assert.Equal("Password required", enc.Detail);

        var missingHeader = entriesList[1];
        Assert.Equal(BackupReportStatus.Unknown, missingHeader.Status);
        Assert.Equal(BackupChecksumState.Unknown, missingHeader.Checksums);
        Assert.True(!missingHeader.Encrypted);
        Assert.True(missingHeader.Detail.StartsWith("Invalid encrypted backup wrapper: "));

        var malformedHeader = entriesList[2];
        Assert.Equal(BackupReportStatus.Unknown, malformedHeader.Status);
        Assert.Equal(BackupChecksumState.Unknown, malformedHeader.Checksums);
        Assert.True(!malformedHeader.Encrypted);
        Assert.True(malformedHeader.Detail.StartsWith("Unsupported or invalid encrypted backup header: "));

        var legacy = entriesList[3];
        Assert.Equal(BackupChecksumState.Legacy, legacy.Checksums);
        Assert.True(!legacy.Encrypted);
    }

    public static async Task HistoryScanMissingFolderIsEmptyAndCancellationThrows()
    {
        using var temp = new TempDirectory();
        var missing = Path.Combine(temp.Path, "missing");
        var entries = await BackupHistoryScanner.ScanAsync(missing, default);
        Assert.Equal(0, entries.Count);
        Assert.True(!Directory.Exists(missing));
        Assert.Equal(0, (await BackupHistoryScanner.ScanAsync("", default)).Count);
        Assert.Equal(0, (await BackupHistoryScanner.ScanAsync(null, default)).Count);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => BackupHistoryScanner.ScanAsync(temp.Path, cancel.Token));
    }

    static string Touch(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, "synthetic backup");
        return Path.GetFullPath(path);
    }

    sealed class QuietProbe : IPreflightProbe
    {
        readonly WindowsPreflightProbe real = new();
        public bool DirectoryExists(string path) => real.DirectoryExists(path);
        public void CreateDirectory(string path) => real.CreateDirectory(path);
        public bool CanWriteDirectory(string path) => real.CanWriteDirectory(path);
        public long? AvailableBytes(string path) => real.AvailableBytes(path);
        public IReadOnlyList<string> RunningProcessNames() => [];
    }

    public static Task RetentionPlanKeepsNewestAndOrdersBySuffix()
    {
        using var temp = new TempDirectory();
        var a = Touch(temp.Path, "FFXIV-Backup-2026-12-28_100000.zip");
        var b = Touch(temp.Path, "FFXIV-Backup-2026-12-29_100000.zip");
        var c = Touch(temp.Path, "FFXIV-Backup-2026-12-29_100000-1.zip");
        Touch(temp.Path, "FFXIV-Backup-2026-12-29_100000-2.zip");
        Touch(temp.Path, "FFXIV-Backup-2026-12-30_090000.zip");
        var other = Touch(temp.Path, "other.zip");
        var log = Touch(temp.Path, "notes.txt");

        var plan = BackupRetention.Plan(temp.Path, 2);
        Assert.Equal(string.Join("|", new[] { a, b, c }), string.Join("|", plan));
        Assert.Equal(0, BackupRetention.Plan(temp.Path, 0).Count);
        Assert.Equal(0, BackupRetention.Plan(temp.Path, -1).Count);
        Assert.Equal(0, BackupRetention.Plan(temp.Path, 5).Count);
        Assert.Equal(0, BackupRetention.Plan(temp.Path, 9).Count);
        Assert.True(File.Exists(other) && File.Exists(log));
        return Task.CompletedTask;
    }

    public static Task RetentionProtectsCurrentRunWithFutureDatedFile()
    {
        using var temp = new TempDirectory();
        var future = Touch(temp.Path, "FFXIV-Backup-2099-01-01_000000.zip");
        var protectedPath = Touch(temp.Path, "FFXIV-Backup-2026-12-30_120000.zip");
        var old = Touch(temp.Path, "FFXIV-Backup-2026-12-29_120000.zip");
        var plan = BackupRetention.Plan(temp.Path, 1, [protectedPath]);
        Assert.Equal(old, string.Join("|", plan));
        var result = BackupRetention.Prune(temp.Path, 1, [protectedPath]);
        Assert.Equal(old, string.Join("|", result.Deleted));
        Assert.Equal(0, result.Failures.Count);
        Assert.True(!File.Exists(old));
        Assert.True(File.Exists(future) && File.Exists(protectedPath));
        return Task.CompletedTask;
    }

    public static Task RetentionPruneReportsDeleteFailure()
    {
        using var temp = new TempDirectory();
        Touch(temp.Path, "FFXIV-Backup-2026-12-30_100000.zip");
        var locked = Touch(temp.Path, "FFXIV-Backup-2026-12-29_100000.zip");
        var unlocked = Touch(temp.Path, "FFXIV-Backup-2026-12-28_100000.zip");
        using (var stream = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = BackupRetention.Prune(temp.Path, 1);
            Assert.Equal(unlocked, string.Join("|", result.Deleted));
            Assert.Equal(1, result.Failures.Count);
            Assert.True(result.Failures[0].Contains(locked, StringComparison.OrdinalIgnoreCase));
            Assert.True(File.Exists(locked));
        }
        Assert.True(!File.Exists(unlocked));
        return Task.CompletedTask;
    }

    static async Task<BackupResult> RunSynthetic(BackupConfig config) =>
        await new BackupService(new QuietProbe()).RunAsync(config, null, null, default);

    static void CreateSyntheticInputs(BackupConfig config)
    {
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "[test]"));
        File.WriteAllText(Path.Combine(config.ModsDir, "[test]", "meta.json"), """{"Name":"Test"}""");
        Directory.CreateDirectory(config.XIVLauncherDir);
        File.WriteAllText(Path.Combine(config.XIVLauncherDir, "dalamudConfig.json"), """{"ok":true}""");
    }

    public static async Task BackupServicePrunesAfterSuccessAndLogs()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.IncludeMods = false;
        config.IncludePenumbra = false;
        config.IncludeJustBackup = false;
        config.KeepLastBackups = 2;
        CreateSyntheticInputs(config);
        Directory.CreateDirectory(config.OutputDir);
        var older = Touch(config.OutputDir, "FFXIV-Backup-2026-01-01_000000.zip");
        var newer = Touch(config.OutputDir, "FFXIV-Backup-2026-01-02_000000.zip");
        var unrelated = Touch(config.OutputDir, "unrelated.zip");
        var result = await RunSynthetic(config);
        Assert.Equal("Success", result.Status);
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.LogPath is not null && File.Exists(result.LogPath));
        Assert.True(!File.Exists(older));
        Assert.True(File.Exists(newer) && File.Exists(unrelated));
        var matching = Directory.EnumerateFiles(config.OutputDir).Where(f => BackupFileNames.IsBackupName(Path.GetFileName(f))).ToList();
        Assert.Equal(2, matching.Count);
        Assert.True(matching.Any(f => Path.GetFileName(f) == Path.GetFileName(result.ZipPath)));
        var log = File.ReadAllText(result.LogPath!);
        Assert.True(log.Contains("Retention: removed old backup", StringComparison.Ordinal));
    }

    public static async Task BackupServiceDoesNotPruneOnFailure()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "missing-mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "missing-launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "missing-jb");
        config.KeepLastBackups = 1;
        Directory.CreateDirectory(config.OutputDir);
        var old = Touch(config.OutputDir, "FFXIV-Backup-2026-01-01_000000.zip");
        var result = await RunSynthetic(config);
        Assert.Equal(2, result.ExitCode);
        Assert.True(File.Exists(old));
    }

    public static async Task BackupServicePruneFailureLeavesBackupAndWarns()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.IncludeMods = false;
        config.IncludePenumbra = false;
        config.IncludeJustBackup = false;
        config.KeepLastBackups = 1;
        CreateSyntheticInputs(config);
        Directory.CreateDirectory(config.OutputDir);
        var locked = Touch(config.OutputDir, "FFXIV-Backup-2026-01-01_000000.zip");
        using (var stream = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = await RunSynthetic(config);
            Assert.Equal("Warnings", result.Status);
            Assert.Equal(1, result.ExitCode);
            Assert.True(result.ZipPath is not null && File.Exists(result.ZipPath));
            Assert.True(File.Exists(locked));
            Assert.True(result.LogPath is not null &&
                File.ReadAllText(result.LogPath).Contains("Retention: could not remove", StringComparison.Ordinal));
        }
    }
}
