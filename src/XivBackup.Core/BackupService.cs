using System.Globalization;
using System.Text;

namespace XivBackup.Core;

public sealed record BackupProgress(string Message);
public sealed record BackupResult(string Status, int ExitCode, string? ZipPath, string? LogPath,
    string SummaryMessage, int WarningCount, int ErrorCount, double DurationSeconds, bool Encrypted = false);
public sealed class BackupCanceledException(string? logPath, Exception innerException, CancellationToken token)
    : OperationCanceledException("Backup canceled.", innerException, token)
{
    public string? LogPath { get; } = logPath;
}

public sealed class BackupService
{
    readonly IPreflightProbe probe;
    readonly VerifiedZipWriter writer;
    public BackupService(IPreflightProbe? probe = null, VerifiedZipWriter? writer = null)
    { this.probe = probe ?? new WindowsPreflightProbe(); this.writer = writer ?? new(); }

    public async Task<BackupResult> RunAsync(BackupConfig config, string? overrideFile, IProgress<BackupProgress>? progress, CancellationToken cancellationToken, Action<string>? logCallback = null, BackupEncryption? encryption = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        RunLog? log = null;
        void Progress(string message) => progress?.Report(new(message));
        void Warn(string message) => log!.Write("WARN", message);
        try
        {
            log = new(config.LogDir, logCallback);
            log.Write("INFO", "Starting XivBackup run.");
            if (config.EncryptBackups && encryption is null)
                throw new ArgumentException("Encryption is enabled but no password was provided.");
            if (!config.EncryptBackups && encryption is not null)
                throw new ArgumentException("Encryption was provided but EncryptBackups is disabled.");
            if (config.EncryptBackups)
                log.Write("INFO", $"Encryption enabled: {BackupEncryptionFormat.CipherName} with {BackupEncryptionFormat.KdfName} ({BackupEncryptionFormat.DefaultIterations} iterations).");
            cancellationToken.ThrowIfCancellationRequested();
            Progress("Locating JustBackup archive...");
            var jb = config.IncludeJustBackup ? JustBackupFinder.Find(config, overrideFile, DateTime.Now, Warn) : null;
            Progress("Running preflight checks...");
            var preflight = Preflight.Check(config, jb, probe);
            foreach (var warning in preflight.Warnings) Warn(warning);
            if (!preflight.CanProceed) throw new IOException(preflight.FatalReason);

            var generated = DateTime.Now;
            var name = $"FFXIV-Backup-{generated.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture)}.zip";
            List<ArchiveItem> items = [];
            void Text(string entry, string content) => items.Add(new(entry, Content: Encoding.UTF8.GetBytes(content), Required: true));
            PenumbraState state = new();
            if ((config.IncludePenumbra || config.IncludeMods) && Directory.Exists(config.XIVLauncherDir))
            {
                Progress("Reading Penumbra collections...");
                state = PenumbraReader.Read(config.XIVLauncherDir, Warn, cancellationToken);
            }
            if (config.IncludePenumbra)
                foreach (var raw in state.RawFiles) items.Add(new("penumbra/" + raw.RelativePath, raw.SourcePath));
            Inventory? inventory = null;
            if (config.IncludeMods && Directory.Exists(config.ModsDir))
            {
                cancellationToken.ThrowIfCancellationRequested();
                Progress("Scanning mod metadata...");
                inventory = ModInventory.Scan(config.ModsDir, state, Warn, cancellationToken);
                Text("manifest/mods.md", ManifestRenderer.Markdown(inventory, generated, config.IncludeOrphans));
                Text("manifest/mods.json", ManifestRenderer.Json(inventory, generated, config.IncludeOrphans));
                Text(BackupFormat.ModsHtmlEntry, ManifestRenderer.Html(inventory, generated, config.IncludeOrphans));
            }
            if (config.IncludeDalamud && !string.IsNullOrWhiteSpace(config.XIVLauncherDir))
            {
                var dalamud = Path.Combine(config.XIVLauncherDir, "dalamudConfig.json");
                if (File.Exists(dalamud)) items.Add(new("dalamud/dalamudConfig.json", dalamud));
                else Warn($"Dalamud config not found: {dalamud}");
            }
            if (jb is not null) items.Add(new("justbackup/" + jb.FileName, jb.Path, Store: true));
            if (items.Count == 0) throw new IOException("No usable backup data was found.");
            Text("RESTORE.md", ReportRenderer.RestoreGuide());
            Progress(config.EncryptBackups ? "Creating and verifying encrypted backup..." : "Creating and verifying backup...");
            var result = await writer.WriteAsync(Path.Combine(config.OutputDir, name), items, summary =>
            {
                if (!summary.EntryNames.Any(n => n != "RESTORE.md")) throw new IOException("No usable backup data was found.");
                var entries = summary.EntryNames;
                var jbDigest = jb is null ? null : summary.Digests.FirstOrDefault(d => d.Name == "justbackup/" + jb.FileName);
                var writtenJb = jbDigest is null ? null : jb! with { SizeBytes = jbDigest.Length, Sha256 = jbDigest.Sha256 };
                var report = new BackupReport(generated, config.ModsDir, config.XIVLauncherDir, summary.OutputFileName,
                    inventory?.TotalFolders ?? 0, inventory?.WarningCount ?? 0, inventory?.Orphans.Count ?? 0,
                    entries.Count(n => n.StartsWith("penumbra/", StringComparison.Ordinal)),
                    entries.Contains("dalamud/dalamudConfig.json"),
                    writtenJb,
                    log.Warnings.Concat(summary.SkippedWarnings).ToArray(), log.Errors.ToArray(), watch.Elapsed.TotalSeconds,
                    summary.Encrypted);
                return ReportRenderer.Render(report);
            }, cancellationToken, config.EncryptBackups ? encryption : null);
            foreach (var warning in result.Summary.SkippedWarnings) Warn(warning);
            log.Write("INFO", result.Summary.Encrypted ? $"Verified encrypted backup: {result.Path}" : $"Verified backup: {result.Path}");
            if (config.KeepLastBackups > 0)
            {
                var retention = BackupRetention.Prune(config.OutputDir, config.KeepLastBackups, [result.Path]);
                foreach (var removed in retention.Deleted)
                    log.Write("INFO", $"Retention: removed old backup: {removed}");
                foreach (var failure in retention.Failures)
                    Warn($"Retention: could not remove {failure}");
            }
            return new(log.Warnings.Count == 0 ? "Success" : "Warnings", log.Warnings.Count == 0 ? 0 : 1,
                result.Path, log.Path,
                result.Summary.Encrypted ? $"Encrypted backup saved to {result.Path}" : $"Backup saved to {result.Path}",
                log.Warnings.Count, log.Errors.Count, watch.Elapsed.TotalSeconds, result.Summary.Encrypted);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            log?.Write("WARN", "Backup canceled.");
            throw new BackupCanceledException(log?.Path, ex, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or InvalidDataException or NotSupportedException or System.Security.SecurityException or System.Text.Json.JsonException)
        {
            log?.Write("ERROR", ex.Message);
            return new("Failed", 2, null, log?.Path, ex.Message, log?.Warnings.Count ?? 0, log?.Errors.Count ?? 1, watch.Elapsed.TotalSeconds);
        }
    }
}
