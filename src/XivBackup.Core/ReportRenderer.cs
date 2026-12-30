using System.Globalization;
using System.Text;

namespace XivBackup.Core;

public sealed record JustBackupInfo(string Path, string FileName, long SizeBytes, DateTime LastWriteTime, double AgeDays, bool IsStale, string Sha256);
public sealed record BackupReport(DateTime GeneratedAt, string ModsDir, string XIVLauncherDir, string OutputZipName,
    int TotalMods, int ModWarnings, int OrphanCount, int PenumbraFileCount, bool DalamudIncluded,
    JustBackupInfo? JustBackup, IReadOnlyList<string> Warnings, IReadOnlyList<string> Errors, double DurationSeconds,
    bool Encrypted = false);

public static class ReportRenderer
{
    public static string Render(BackupReport r)
    {
        var b = new StringBuilder();
        b.AppendLine("XivBackup Report").AppendLine("================")
            .AppendLine($"Generated: {r.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}")
            .AppendLine($"Duration (before final zip verification): {r.DurationSeconds.ToString("F2", CultureInfo.InvariantCulture)}s")
            .AppendLine($"Mods folder: {r.ModsDir}").AppendLine($"XIVLauncher folder: {r.XIVLauncherDir}")
            .AppendLine($"Output archive: {r.OutputZipName}")
            .AppendLine($"Checksum manifest: {BackupFormat.ChecksumsEntry} ({BackupFormat.ChecksumAlgorithm})")
            .AppendLine($"Encryption: {(r.Encrypted ? BackupEncryptionFormat.ReportDescription : "None")}")
            .AppendLine($"Total mod folders scanned: {r.TotalMods}")
            .AppendLine($"Mod metadata warnings: {r.ModWarnings}").AppendLine($"Orphaned Penumbra entries: {r.OrphanCount}")
            .AppendLine($"Penumbra files queued: {r.PenumbraFileCount}").AppendLine($"Dalamud config included: {r.DalamudIncluded}").AppendLine();
        if (r.JustBackup is { } j)
        {
            b.AppendLine("JustBackup Archive:").AppendLine($"  File: {j.FileName}").AppendLine($"  Source: {j.Path}")
                .AppendLine($"  Modified: {j.LastWriteTime.ToString(CultureInfo.InvariantCulture)}").AppendLine($"  Age (days): {j.AgeDays.ToString("F0", CultureInfo.InvariantCulture)}")
                .AppendLine($"  Size (bytes): {j.SizeBytes}").AppendLine($"  SHA-256: {j.Sha256}");
            if (j.FileName.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
                b.AppendLine("  Note: Internal .7z integrity was not verified.");
        }
        else b.AppendLine("JustBackup Archive: Not included / not found");
        foreach (var (title, entries) in new[] { ("Warnings", r.Warnings), ("Errors", r.Errors) })
        {
            b.AppendLine().AppendLine($"{title} ({entries.Count}):");
            if (entries.Count == 0) b.AppendLine("  (none)");
            foreach (var entry in entries) b.AppendLine($"  - {entry}");
        }
        return b.AppendLine().AppendLine("Note: Re-verify this backup against manifest/checksums.json. Post-write .zip payload verification results are recorded in the run log.").ToString();
    }

    public static string RestoreGuide()
    {
        using var stream = typeof(ReportRenderer).Assembly.GetManifestResourceStream("XivBackup.Core.RestoreGuide.md")
            ?? throw new InvalidOperationException("Missing restore guide");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static string EncryptedRestoreGuide()
    {
        var b = new StringBuilder();
        b.AppendLine("# Encrypted XivBackup Archive").AppendLine()
            .AppendLine("> **This backup is encrypted.** Its backup data is stored in `payload.enc` and can only be read with the password used when it was created. XivBackup does not save or recover the password.")
            .AppendLine()
            .AppendLine("To decrypt this backup, open XivBackup, switch the lower panel to **Recent backups**, select this backup, choose **Decrypt**, enter the password, and save the decrypted ZIP. Then extract the decrypted ZIP and follow the guide below. The decrypted copy is not encrypted.")
            .AppendLine()
            .AppendLine("---")
            .AppendLine()
            .Append(RestoreGuide());
        return b.ToString();
    }
}
