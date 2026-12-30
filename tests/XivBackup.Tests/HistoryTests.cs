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
}
