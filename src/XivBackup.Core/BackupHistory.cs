using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace XivBackup.Core;

public enum BackupReportStatus { Ok, Warnings, Failed, Unknown, Encrypted }
public enum BackupChecksumState { Sha256, Legacy, Unknown, Encrypted }

public sealed record BackupHistoryEntry(string Path, string FileName, DateTime Timestamp, long SizeBytes,
    BackupReportStatus Status, int WarningCount, int ErrorCount, BackupChecksumState Checksums, string Detail,
    bool Encrypted = false);

public static class BackupFileNames
{
    static readonly Regex Pattern = new(@"^FFXIV-Backup-(\d{4}-\d{2}-\d{2}_\d{6})(?:-([1-9]\d*))?\.zip$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsBackupName(string fileName) => TryParse(fileName, out _, out _);

    public static bool TryParse(string fileName, out DateTime timestamp, out int collision)
    {
        timestamp = default;
        collision = 0;
        if (string.IsNullOrEmpty(fileName)) return false;
        var match = Pattern.Match(fileName);
        if (!match.Success) return false;
        if (!DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out timestamp))
            return false;
        if (match.Groups[2].Success)
        {
            if (!int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out collision) ||
                collision <= 0)
                return false;
        }
        return true;
    }

    public static int CompareNewestFirst(string leftFileName, string rightFileName)
    {
        bool leftValid = TryParse(leftFileName, out var leftTime, out int leftCollision);
        bool rightValid = TryParse(rightFileName, out var rightTime, out int rightCollision);
        if (!leftValid || !rightValid)
            return rightValid.CompareTo(leftValid) is int validity && validity != 0
                ? validity
                : string.CompareOrdinal(leftFileName, rightFileName);
        int byTime = rightTime.CompareTo(leftTime);
        if (byTime != 0) return byTime;
        int byCollision = rightCollision.CompareTo(leftCollision);
        if (byCollision != 0) return byCollision;
        return string.CompareOrdinal(leftFileName, rightFileName);
    }
}

public static class BackupHistoryScanner
{
    sealed record Candidate(string Path, string FileName, DateTime Timestamp, int Collision, long SizeBytes);

    public static async Task<IReadOnlyList<BackupHistoryEntry>> ScanAsync(string? outputDir, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(outputDir) || !Directory.Exists(outputDir)) return [];
        var candidates = new List<Candidate>();
        foreach (var file in Directory.EnumerateFiles(outputDir))
        {
            token.ThrowIfCancellationRequested();
            string fileName = Path.GetFileName(file);
            if (!BackupFileNames.TryParse(fileName, out var timestamp, out int collision)) continue;
            long size = 0;
            try { size = new FileInfo(file).Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            candidates.Add(new Candidate(Path.GetFullPath(file), fileName, timestamp, collision, size));
        }
        var entries = new List<(Candidate Candidate, BackupHistoryEntry Entry)>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            entries.Add((candidate, await ReadEntryAsync(candidate, token)));
        }
        entries.Sort((a, b) => BackupFileNames.CompareNewestFirst(a.Candidate.FileName, b.Candidate.FileName));
        return entries.Select(pair => pair.Entry).ToList();
    }

    static async Task<BackupHistoryEntry> ReadEntryAsync(Candidate candidate, CancellationToken token)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(candidate.Path);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return Unknown(candidate, BackupChecksumState.Unknown, $"Unreadable archive: {ex.Message}");
        }

        using (zip)
        {
            var inspection = BackupArchiveReader.Inspect(zip);
            if (inspection.Kind == BackupArchiveKind.InvalidEncrypted)
                return Unknown(candidate, BackupChecksumState.Unknown, inspection.Error ?? "Invalid encrypted backup.");
            if (inspection.Kind == BackupArchiveKind.Encrypted)
                return new(candidate.Path, candidate.FileName, candidate.Timestamp, candidate.SizeBytes,
                    BackupReportStatus.Encrypted, 0, 0, BackupChecksumState.Encrypted, "Password required", true);
            var checksums = zip.Entries.Any(e => e.FullName == BackupFormat.ChecksumsEntry)
                ? BackupChecksumState.Sha256
                : BackupChecksumState.Legacy;
            var reportEntry = zip.Entries.FirstOrDefault(e => e.FullName == BackupFormat.ReportEntry);
            if (reportEntry is null) return Unknown(candidate, checksums, "Report missing");
            string text;
            try
            {
                await using var stream = reportEntry.Open();
                using var reader = new StreamReader(stream, Encoding.UTF8, true);
                text = await reader.ReadToEndAsync(token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                return Unknown(candidate, checksums, $"Unreadable report: {ex.Message}");
            }
            var (generated, warnings, errors) = ParseReport(text);
            var timestamp = generated ?? candidate.Timestamp;
            if (warnings is null || errors is null)
                return new(candidate.Path, candidate.FileName, timestamp, candidate.SizeBytes, BackupReportStatus.Unknown,
                    warnings ?? 0, errors ?? 0, checksums, "Unrecognized report format");
            int warningCount = warnings.Value, errorCount = errors.Value;
            var status = errorCount > 0 ? BackupReportStatus.Failed :
                warningCount > 0 ? BackupReportStatus.Warnings : BackupReportStatus.Ok;
            return new(candidate.Path, candidate.FileName, timestamp, candidate.SizeBytes, status,
                warningCount, errorCount, checksums, "");
        }
    }

    static BackupHistoryEntry Unknown(Candidate candidate, BackupChecksumState checksums, string detail) =>
        new(candidate.Path, candidate.FileName, candidate.Timestamp, candidate.SizeBytes,
            BackupReportStatus.Unknown, 0, 0, checksums, detail);

    static (DateTime? Generated, int? Warnings, int? Errors) ParseReport(string text)
    {
        DateTime? generated = null;
        int? warnings = null, errors = null;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("Generated: ", StringComparison.Ordinal))
            {
                if (DateTime.TryParseExact(line["Generated: ".Length..].Trim(), "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    generated = parsed;
            }
            else if (TryParseCount(line, "Warnings (", out int warningCount))
                warnings = warningCount;
            else if (TryParseCount(line, "Errors (", out int errorCount))
                errors = errorCount;
        }
        return (generated, warnings, errors);
    }

    static bool TryParseCount(string line, string prefix, out int count)
    {
        count = 0;
        if (!line.StartsWith(prefix, StringComparison.Ordinal)) return false;
        int close = line.IndexOf(')', prefix.Length);
        if (close < 0) return false;
        return int.TryParse(line.AsSpan(prefix.Length, close - prefix.Length), NumberStyles.None,
            CultureInfo.InvariantCulture, out count) && count >= 0;
    }
}

public sealed record BackupRetentionResult(IReadOnlyList<string> Deleted, IReadOnlyList<string> Failures);

public static class BackupRetention
{
    public static IReadOnlyList<string> Plan(string? outputDir, int keepLast, IReadOnlyCollection<string>? protectedPaths = null)
    {
        if (keepLast <= 0 || string.IsNullOrWhiteSpace(outputDir)) return [];
        List<string> files;
        try
        {
            if (!Directory.Exists(outputDir)) return [];
            files = Directory.EnumerateFiles(outputDir)
                .Where(file => BackupFileNames.IsBackupName(Path.GetFileName(file))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
        files.Sort((left, right) => BackupFileNames.CompareNewestFirst(Path.GetFileName(left), Path.GetFileName(right)));
        var expired = files.Skip(keepLast);
        if (protectedPaths is { Count: > 0 })
        {
            var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in protectedPaths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                try { protectedSet.Add(Path.GetFullPath(path)); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
            }
            expired = expired.Where(path => !protectedSet.Contains(Path.GetFullPath(path)));
        }
        var result = expired.Select(Path.GetFullPath).ToList();
        result.Reverse();
        return result;
    }

    public static BackupRetentionResult Prune(string? outputDir, int keepLast, IReadOnlyCollection<string>? protectedPaths = null)
    {
        var deleted = new List<string>();
        var failures = new List<string>();
        foreach (var path in Plan(outputDir, keepLast, protectedPaths))
        {
            try
            {
                File.Delete(path);
                deleted.Add(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failures.Add($"{path}: {ex.Message}");
            }
        }
        return new(deleted, failures);
    }
}
