using System.Globalization;

namespace XivBackup.Core;

public static class BackupArchiveExtractor
{
    public const string MissingManifestMessage = "This backup does not include a Mod manifest (manifest/mods.html). Create a backup with Mod manifest selected to view it.";
    public const string MissingReportMessage = "This backup has no manifest/backup-report.txt.";

    internal static Action<string>? TempFileCreatedForTests { get; set; }

    public static string ManifestTempPath(string archivePath) =>
        Path.Combine(Path.GetTempPath(), "XivBackup", "manifests", SafeStem(archivePath), "mods.html");

    public static string ReportTempPath(string archivePath) =>
        Path.Combine(Path.GetTempPath(), "XivBackup", "reports", SafeStem(archivePath) + "-backup-report.txt");

    public static Task<string> ExtractManifestHtmlToTempAsync(string archivePath, string? password, CancellationToken token) =>
        ExtractEntryToTempAsync(archivePath, BackupFormat.ModsHtmlEntry, password, ManifestTempPath(archivePath),
            MissingManifestMessage, token);

    public static Task<string> ExtractReportToTempAsync(string archivePath, string? password, CancellationToken token) =>
        ExtractEntryToTempAsync(archivePath, BackupFormat.ReportEntry, password, ReportTempPath(archivePath),
            MissingReportMessage, token);

    public static async Task<string> ExtractEntryToTempAsync(string archivePath, string entryName, string? password,
        string destinationPath, string missingMessage, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string destination = Path.GetFullPath(destinationPath);
        string? directory = Path.GetDirectoryName(destination);
        bool directoryExisted = directory is not null && Directory.Exists(directory);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string? tempPath = null;
        try
        {
            using var archive = await BackupArchiveReader.OpenAsync(archivePath, password, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var entry = archive.FindEntry(entryName) ?? throw new InvalidDataException(missingMessage);
            string tempName = "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
            tempPath = Path.Combine(directory ?? ".", tempName);
            using (var output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous))
            {
                TempFileCreatedForTests?.Invoke(tempPath);
                try
                {
                    await using var input = entry.Open();
                    await input.CopyToAsync(output, token).ConfigureAwait(false);
                    await output.FlushAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
                {
                    throw new InvalidDataException($"Cannot read {entryName}: {ex.Message}", ex);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(tempPath, destination, overwrite: true);
            tempPath = null;
            return destination;
        }
        finally
        {
            if (tempPath is not null) BackupArchiveReader.TryDelete(tempPath);
            if (!directoryExisted && !string.IsNullOrEmpty(directory))
            {
                try
                {
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    static string SafeStem(string archivePath)
    {
        string raw;
        try { raw = Path.GetFileNameWithoutExtension(archivePath) ?? ""; }
        catch (ArgumentException) { raw = ""; }
        var invalid = Path.GetInvalidFileNameChars();
        var chars = raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        string stem = new string(chars).Trim().TrimEnd('.', ' ').Trim();
        return stem.Length == 0 ? "backup" : stem;
    }
}
