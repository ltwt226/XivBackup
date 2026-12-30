using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace XivBackup.Core;

public enum RestoreOutcome { Success, Failed, Canceled }

public sealed record RestoreProgress(string Message);

public sealed record RestorePreflightResult(bool CanRestore, string? FatalReason, IReadOnlyList<string> Warnings);

public sealed record RestoreResult(RestoreOutcome Outcome, int FilesAdded, int FilesOverwritten, int FilesUnchanged,
    string? SnapshotPath, bool RollbackAttempted, bool RollbackSucceeded, IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings, string Summary);

public sealed class RestoreService
{
    enum PlannedAction { Add, Overwrite, Unchanged }

    sealed record PlannedFile(RestoreSourceFile Source, string TargetPath, PlannedAction Action);

    sealed record AppliedFile(PlannedFile Plan, bool ExistedBefore);

    sealed record SnapshotFile(string Path, long Length, string Sha256);

    readonly IPreflightProbe probe;

    public RestoreService(IPreflightProbe? probe = null) => this.probe = probe ?? new WindowsPreflightProbe();

    internal Action<string>? BeforeApplyFile { get; set; }
    internal Action<string>? BeforeRollbackFile { get; set; }
    internal Action? BeforeStaging { get; set; }
    internal Action<string>? AfterStageFile { get; set; }
    internal DateTime? SnapshotTimestampOverride { get; set; }

    public RestorePreflightResult CheckPreflight(BackupArchive archive, string? xivLauncherDir, string? dataDir)
    {
        var scope = RestorePathMapper.Map(archive.EntryNames);
        if (scope.Errors.Count > 0) return new(false, string.Join(" ", scope.Errors), []);
        if (scope.Files.Count == 0)
            return new(false, "This backup contains no Penumbra or Dalamud files to restore.", []);
        if (string.IsNullOrWhiteSpace(xivLauncherDir)) return new(false, "XIVLauncher folder is empty.", []);
        if (!probe.DirectoryExists(xivLauncherDir)) return new(false, $"XIVLauncher folder not found: {xivLauncherDir}", []);
        try
        {
            if (!probe.CanWriteDirectory(xivLauncherDir))
                return new(false, $"XIVLauncher folder is not writable: {xivLauncherDir}", []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new(false, $"XIVLauncher folder is not writable: {ex.Message}", []);
        }
        if (string.IsNullOrWhiteSpace(dataDir)) return new(false, "Data folder is empty.", []);
        string fullDataDir;
        try { fullDataDir = Path.GetFullPath(dataDir); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new(false, $"Invalid data folder: {ex.Message}", []);
        }
        if (File.Exists(fullDataDir)) return new(false, $"Data folder is not a folder: {fullDataDir}", []);
        string snapshotRoot = Path.Combine(fullDataDir, "snapshots");
        if (File.Exists(snapshotRoot)) return new(false, $"Snapshots path is not a folder: {snapshotRoot}", []);
        try
        {
            if (Directory.Exists(snapshotRoot))
            {
                if (!probe.CanWriteDirectory(snapshotRoot))
                    return new(false, $"Snapshots folder is not writable: {snapshotRoot}", []);
            }
            else if (Directory.Exists(fullDataDir))
            {
                if (!probe.CanWriteDirectory(fullDataDir))
                    return new(false, $"Snapshots folder is not writable: {snapshotRoot}", []);
            }
            else
            {
                string? ancestor = fullDataDir;
                while (!string.IsNullOrEmpty(ancestor) && !Directory.Exists(ancestor))
                {
                    if (File.Exists(ancestor))
                        return new(false, $"Cannot create data folder because a file exists at {ancestor}", []);
                    ancestor = Path.GetDirectoryName(ancestor);
                }
                if (string.IsNullOrEmpty(ancestor) || !probe.DirectoryExists(ancestor) || !probe.CanWriteDirectory(ancestor))
                    return new(false, $"Cannot create snapshots folder: {snapshotRoot}", []);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new(false, $"Snapshots folder is not writable: {ex.Message}", []);
        }
        var targetErrors = RestorePathMapper.ValidateTargetTree(xivLauncherDir, scope);
        if (targetErrors.Count > 0) return new(false, string.Join(" ", targetErrors), []);
        if (HasRunningGameProcesses()) return new(false, RunningGameMessage, []);
        return new(true, null, []);
    }

    public async Task<RestoreResult> RestoreAsync(BackupArchive archive, string backupPath, string? xivLauncherDir,
        string? dataDir, IProgress<RestoreProgress>? progress, CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var stagedTemps = new List<string>();
        var applied = new List<AppliedFile>();
        string? snapshotDir = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var preflight = CheckPreflight(archive, xivLauncherDir, dataDir);
            if (!preflight.CanRestore) return Failed([preflight.FatalReason ?? "Restore preflight failed."], "Restore blocked.");
            warnings.AddRange(preflight.Warnings);
            progress?.Report(new("Verifying backup..."));
            var verification = await new BackupVerifier().VerifyOpenArchiveAsync(archive, cancellationToken);
            if (verification.Outcome == BackupVerificationOutcome.Failed)
                return Failed(verification.Problems, "Restore blocked: backup verification failed.");

            string launcher = Path.GetFullPath(xivLauncherDir!);
            string snapshotRoot = Path.Combine(Path.GetFullPath(dataDir!), "snapshots");
            var scope = RestorePathMapper.Map(archive.EntryNames);
            var plan = await BuildPlanAsync(archive, scope, launcher, cancellationToken);
            if (plan.All(p => p.Action == PlannedAction.Unchanged))
            {
                return new(RestoreOutcome.Success, 0, 0, plan.Count, null, false, true, [], warnings.ToArray(),
                    "Nothing to restore; all backup files already match the current files.");
            }
            progress?.Report(new("Creating safety snapshot..."));
            snapshotDir = await CreateSnapshotAsync(scope, launcher, snapshotRoot, backupPath, cancellationToken);
            if (HasRunningGameProcesses())
            {
                TryDeleteDirectory(snapshotDir);
                snapshotDir = null;
                return Failed([RunningGameMessage], "Restore blocked while FFXIV or XIVLauncher is running.");
            }
            BeforeStaging?.Invoke();
            var targetErrors = RestorePathMapper.ValidateTargetTree(launcher, scope);
            if (targetErrors.Count > 0)
            {
                TryDeleteDirectory(snapshotDir);
                snapshotDir = null;
                return Failed(targetErrors, "Restore blocked: restore target changed.");
            }
            progress?.Report(new("Staging restore files..."));
            var staged = new List<(PlannedFile Plan, string TempPath)>();
            foreach (var item in plan.Where(p => p.Action != PlannedAction.Unchanged))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stageErrors = RestorePathMapper.ValidateTarget(launcher, item.Source.TargetRelativePath);
                if (stageErrors.Count > 0) throw new InvalidOperationException(string.Join(" ", stageErrors));
                string? parent = Path.GetDirectoryName(item.TargetPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                string temp = Path.Combine(parent ?? launcher, ".xivbackup-restore-" + Guid.NewGuid().ToString("N") + ".tmp");
                stagedTemps.Add(temp);
                await using (var input = archive.OpenEntry(item.Source.EntryName))
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    65536, FileOptions.Asynchronous))
                {
                    await input.CopyToAsync(output, 65536, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                }
                staged.Add((item, temp));
                AfterStageFile?.Invoke(temp);
            }
            progress?.Report(new("Applying restore..."));
            int added = 0, overwritten = 0;
            foreach (var (item, tempPath) in staged)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BeforeApplyFile?.Invoke(item.TargetPath);
                cancellationToken.ThrowIfCancellationRequested();
                var applyErrors = RestorePathMapper.ValidateTarget(launcher, item.Source.TargetRelativePath);
                if (applyErrors.Count > 0) throw new InvalidOperationException(string.Join(" ", applyErrors));
                File.Move(tempPath, item.TargetPath, overwrite: true);
                stagedTemps.Remove(tempPath);
                applied.Add(new(item, item.Action == PlannedAction.Overwrite));
                if (item.Action == PlannedAction.Add) added++;
                else overwritten++;
            }
            int unchanged = plan.Count(p => p.Action == PlannedAction.Unchanged);
            string summary = $"Restored {added + overwritten} file(s) ({added} added, {overwritten} overwritten; {unchanged} unchanged). Safety snapshot: {snapshotDir}";
            return new(RestoreOutcome.Success, added, overwritten, unchanged, snapshotDir, false, true, [], warnings.ToArray(), summary);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            CleanupTemps(stagedTemps);
            if (applied.Count > 0)
            {
                var rollbackErrors = Rollback(applied, snapshotDir!);
                errors.AddRange(rollbackErrors);
                string summary = rollbackErrors.Count == 0
                    ? "Restore canceled; changes were rolled back."
                    : $"Restore canceled; rollback was incomplete. Safety snapshot: {snapshotDir}";
                return new(RestoreOutcome.Canceled, 0, 0, 0, snapshotDir, true, rollbackErrors.Count == 0,
                    errors.ToArray(), warnings.ToArray(), summary);
            }
            if (snapshotDir is not null) { TryDeleteDirectory(snapshotDir); snapshotDir = null; }
            return new(RestoreOutcome.Canceled, 0, 0, 0, null, false, true, [], warnings.ToArray(), "Restore canceled.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            NotSupportedException or InvalidOperationException or ArgumentException or System.Security.SecurityException or JsonException)
        {
            CleanupTemps(stagedTemps);
            errors.Add(ex.Message);
            if (applied.Count > 0)
            {
                var rollbackErrors = Rollback(applied, snapshotDir!);
                errors.AddRange(rollbackErrors);
                bool succeeded = rollbackErrors.Count == 0;
                string summary = succeeded
                    ? "Restore failed; changes were rolled back."
                    : $"Restore failed; rollback was incomplete. Safety snapshot: {snapshotDir}";
                return new(RestoreOutcome.Failed, 0, 0, 0, snapshotDir, true, succeeded, errors.ToArray(),
                    warnings.ToArray(), summary);
            }
            if (snapshotDir is not null) { TryDeleteDirectory(snapshotDir); snapshotDir = null; }
            return Failed(errors, "Restore failed: " + ex.Message);
        }
    }

    List<string> Rollback(List<AppliedFile> applied, string snapshotDir)
    {
        var rollbackErrors = new List<string>();
        for (int i = applied.Count - 1; i >= 0; i--)
        {
            var item = applied[i];
            string target = item.Plan.TargetPath;
            try
            {
                BeforeRollbackFile?.Invoke(target);
                if (item.ExistedBefore)
                {
                    string snapshotFile = Path.Combine(snapshotDir,
                        Path.Combine(item.Plan.Source.TargetRelativePath.Split('/')));
                    if (!File.Exists(snapshotFile))
                        throw new IOException($"Snapshot file is missing: {snapshotFile}");
                    string temp = Path.Combine(Path.GetDirectoryName(target) ?? snapshotDir,
                        ".xivbackup-restore-" + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.Copy(snapshotFile, temp, overwrite: false);
                        File.Move(temp, target, overwrite: true);
                    }
                    finally { TryDeleteFile(temp); }
                }
                else if (File.Exists(target))
                {
                    File.Delete(target);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or
                InvalidOperationException or ArgumentException)
            {
                rollbackErrors.Add($"Rollback failed for {target}: {ex.Message}");
            }
        }
        return rollbackErrors;
    }

    const string RunningGameMessage = "Close FINAL FANTASY XIV and XIVLauncher before restoring.";

    bool HasRunningGameProcesses() => probe.RunningProcessNames().Any(name =>
        name.Equals("ffxiv_dx11", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("XIVLauncher", StringComparison.OrdinalIgnoreCase));

    static RestoreResult Failed(IReadOnlyList<string> errors, string summary, string? snapshotPath = null) =>
        new(RestoreOutcome.Failed, 0, 0, 0, snapshotPath, false, true, errors, [], summary);

    async Task<List<PlannedFile>> BuildPlanAsync(BackupArchive archive, RestoreScope scope, string launcher,
        CancellationToken token)
    {
        var plan = new List<PlannedFile>();
        foreach (var source in scope.Files)
        {
            token.ThrowIfCancellationRequested();
            string target = RestorePathMapper.ResolveTarget(launcher, source.TargetRelativePath);
            if (Directory.Exists(target))
                throw new InvalidOperationException($"Restore target is a folder: {target}");
            if (!File.Exists(target))
            {
                plan.Add(new(source, target, PlannedAction.Add));
                continue;
            }
            long archiveLength;
            string archiveHash;
            await using (var archiveStream = archive.OpenEntry(source.EntryName))
                (archiveLength, archiveHash) = await ZipHashing.Sha256AndLengthAsync(archiveStream, token);
            long targetLength;
            string targetHash;
            try
            {
                await using var targetStream = new FileStream(target, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                (targetLength, targetHash) = await ZipHashing.Sha256AndLengthAsync(targetStream, token);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Cannot read restore target {target}: {ex.Message}", ex);
            }
            plan.Add(new(source, target,
                archiveLength == targetLength && archiveHash == targetHash ? PlannedAction.Unchanged : PlannedAction.Overwrite));
        }
        return plan;
    }

    async Task<string> CreateSnapshotAsync(RestoreScope scope, string launcher, string snapshotRoot, string backupPath,
        CancellationToken token)
    {
        var timestamp = SnapshotTimestampOverride ?? DateTime.Now;
        string stamp = timestamp.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        string baseName = "restore-" + stamp;
        string snapshotDir = Path.Combine(snapshotRoot, baseName);
        for (int suffix = 1; Directory.Exists(snapshotDir); suffix++)
            snapshotDir = Path.Combine(snapshotRoot, $"{baseName}-{suffix}");
        Directory.CreateDirectory(snapshotDir);
        try
        {
            var files = new List<SnapshotFile>();
            if (scope.Files.Any(f => f.Component == RestoreComponent.Penumbra))
            {
                string config = Path.Combine(launcher, "pluginConfigs", "Penumbra.json");
                if (File.Exists(config) && !IsReparsePoint(config))
                    files.Add(await CopySnapshotFileAsync(config, snapshotDir, "pluginConfigs/Penumbra.json", token));
                string dir = Path.Combine(launcher, "pluginConfigs", "Penumbra");
                if (Directory.Exists(dir) && !IsReparsePoint(dir))
                    await SnapshotDirectoryAsync(dir, snapshotDir, "pluginConfigs/Penumbra", files, token);
            }
            if (scope.Files.Any(f => f.Component == RestoreComponent.Dalamud))
            {
                string config = Path.Combine(launcher, "dalamudConfig.json");
                if (File.Exists(config) && !IsReparsePoint(config))
                    files.Add(await CopySnapshotFileAsync(config, snapshotDir, "dalamudConfig.json", token));
            }
            var manifest = new
            {
                schemaVersion = 1,
                createdAt = timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                sourceBackup = Path.GetFullPath(backupPath),
                targetXIVLauncherDir = Path.GetFullPath(launcher),
                files = files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => new
                {
                    path = f.Path, length = f.Length, sha256 = f.Sha256
                }).ToArray()
            };
            string json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(Path.Combine(snapshotDir, "snapshot.json"), json, new UTF8Encoding(false), token);
            token.ThrowIfCancellationRequested();
            return snapshotDir;
        }
        catch
        {
            TryDeleteDirectory(snapshotDir);
            throw;
        }
    }

    static async Task SnapshotDirectoryAsync(string sourceDir, string snapshotDir, string relativePrefix,
        List<SnapshotFile> files, CancellationToken token)
    {
        var pending = new Stack<(string Source, string Relative)>();
        pending.Push((sourceDir, relativePrefix));
        while (pending.TryPop(out var current))
        {
            token.ThrowIfCancellationRequested();
            foreach (var file in Directory.EnumerateFiles(current.Source))
            {
                token.ThrowIfCancellationRequested();
                if (IsReparsePoint(file)) continue;
                string relative = current.Relative + "/" + Path.GetRelativePath(current.Source, file).Replace('\\', '/');
                files.Add(await CopySnapshotFileAsync(file, snapshotDir, relative, token));
            }
            foreach (var subdir in Directory.EnumerateDirectories(current.Source))
            {
                token.ThrowIfCancellationRequested();
                if (IsReparsePoint(subdir)) continue;
                string relative = current.Relative + "/" + Path.GetRelativePath(current.Source, subdir).Replace('\\', '/');
                pending.Push((subdir, relative));
            }
        }
    }

    static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    static async Task<SnapshotFile> CopySnapshotFileAsync(string sourcePath, string snapshotDir, string relative,
        CancellationToken token)
    {
        string destination = Path.Combine(snapshotDir, Path.Combine(relative.Split('/')));
        string? parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long length = 0;
        await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            65536, FileOptions.Asynchronous))
        {
            byte[] buffer = new byte[65536];
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(), token)) != 0)
            {
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token);
                length += read;
            }
            await output.FlushAsync(token);
        }
        return new(relative, length, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    static void CleanupTemps(IEnumerable<string> temps)
    {
        foreach (string temp in temps)
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
