using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Security.Cryptography;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class BackupTests
{
    static string Report(ArchiveWriteSummary summary) => string.Join(",", summary.EntryNames);

    public static async Task ServiceEndToEnd()
    {
        using var temp = new TempDirectory();
        var cfg = BackupConfig.Defaults(temp.Path);
        cfg.ModsDir = Path.Combine(temp.Path, "mods");
        cfg.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        cfg.JustBackupDir = Path.Combine(temp.Path, "jb");
        cfg.IncludeJustBackup = false;
        cfg.IncludePenumbra = false;
        Directory.CreateDirectory(Path.Combine(cfg.ModsDir, "[test]"));
        File.WriteAllText(Path.Combine(cfg.ModsDir, "[test]", "meta.json"), """{"Name":"Test"}""");
        Directory.CreateDirectory(cfg.XIVLauncherDir);
        File.WriteAllText(Path.Combine(cfg.XIVLauncherDir, "dalamudConfig.json"), """{"ok":true}""");
        var result = await new BackupService().RunAsync(cfg, null, null, default);
        Assert.True(result.ExitCode != 2 && result.ZipPath != null);
        using var zip = ZipFile.OpenRead(result.ZipPath!);
        Assert.True(zip.GetEntry("manifest/mods.json") != null && zip.GetEntry(BackupFormat.ModsHtmlEntry) != null && zip.GetEntry("RESTORE.md") != null);
        using var reader = new StreamReader(zip.GetEntry("manifest/backup-report.txt")!.Open());
        var reportText = await reader.ReadToEndAsync();
        Assert.True(reportText.Contains("Dalamud config included: True"));
        Assert.True(reportText.Contains("Encryption: None"));
        Assert.True(zip.GetEntry("dalamud/dalamudConfig.json") != null);
    }

    public static async Task OptionalSource()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "out.zip");
        var result = await new VerifiedZipWriter().WriteAsync(path, [
            new("manifest/mods.md", Content: Encoding.UTF8.GetBytes("hello"), Required: true),
            new("penumbra/missing.json", SourcePath: Path.Combine(temp.Path, "missing"))
        ], Report, default);
        Assert.Equal(1, result.Summary.SkippedWarnings.Count);
        using var zip = ZipFile.OpenRead(result.Path);
        Assert.True(zip.GetEntry("penumbra/missing.json") == null);
        using var reader = new StreamReader(zip.GetEntry("manifest/backup-report.txt")!.Open());
        Assert.Equal("manifest/mods.md", await reader.ReadToEndAsync());
    }

    public static async Task FailureCleanup()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "out.zip");
        var item = new ArchiveItem("bad", SourcePath: "unused");
        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter(new BrokenSource()).WriteAsync(path, [item], Report, default));
        Assert.True(!File.Exists(path) && !Directory.EnumerateFiles(temp.Path).Any());
        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter(verifier: new BrokenVerifier()).WriteAsync(path,
            [new("ok", Content: [1], Required: true)], Report, default));
        Assert.True(!File.Exists(path) && !Directory.EnumerateFiles(temp.Path).Any());
        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter().WriteAsync(path,
            [new("required", SourcePath: Path.Combine(temp.Path, "missing"), Required: true)], Report, default));
        Assert.True(!File.Exists(path) && !Directory.EnumerateFiles(temp.Path).Any());
    }

    public static async Task NoUsablePayload()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "missing-mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "missing-launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "missing-jb");
        var result = await new BackupService().RunAsync(config, null, null, default);
        Assert.Equal(2, result.ExitCode);
        Assert.True(result.ZipPath == null && !Directory.EnumerateFiles(config.OutputDir, "*.zip*").Any());
    }

    public static async Task CollisionAndCancellation()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "out.zip");
        File.WriteAllText(path, "existing");
        var items = new ArchiveItem[] { new("ok", Content: [1], Required: true) };
        var result = await new VerifiedZipWriter().WriteAsync(path, items, Report, default);
        Assert.True(result.Path != path && File.Exists(result.Path));
        Assert.Equal("existing", File.ReadAllText(path));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => new VerifiedZipWriter().WriteAsync(
            Path.Combine(temp.Path, "cancel.zip"), items, Report, cancel.Token));
        Assert.True(!File.Exists(Path.Combine(temp.Path, "cancel.zip")));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());
    }

    public static async Task ReportUsesWrittenArchiveAndFilename()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.IncludeMods = config.IncludePenumbra = config.IncludeDalamud = false;
        config.IncludeJustBackup = true;
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        Directory.CreateDirectory(config.JustBackupDir);
        var source = Path.Combine(config.JustBackupDir, "backup.zip");
        File.WriteAllText(source, "original");
        var replacement = Encoding.UTF8.GetBytes("updated archive contents");
        var writer = new VerifiedZipWriter(new ReplacingSource(replacement));
        var result = await new BackupService(writer: writer).RunAsync(config, null, null, default);
        Assert.True(result.ZipPath != null);
        using var zip = ZipFile.OpenRead(result.ZipPath!);
        using var reader = new StreamReader(zip.GetEntry("manifest/backup-report.txt")!.Open());
        var report = await reader.ReadToEndAsync();
        Assert.True(report.Contains($"Size (bytes): {replacement.Length}"));
        Assert.True(report.Contains(Convert.ToHexStringLower(SHA256.HashData(replacement))));

        var path = Path.Combine(temp.Path, "collision.zip");
        File.WriteAllText(path, "existing");
        var collision = await new VerifiedZipWriter().WriteAsync(path, [new("ok", Content: [1])],
            summary => summary.OutputFileName, default);
        using var collisionZip = ZipFile.OpenRead(collision.Path);
        using var collisionReport = new StreamReader(collisionZip.GetEntry("manifest/backup-report.txt")!.Open());
        Assert.Equal(Path.GetFileName(collision.Path), await collisionReport.ReadToEndAsync());
    }

    public static async Task MidstreamCancellation()
    {
        using var temp = new TempDirectory();
        using var cancel = new CancellationTokenSource();
        var path = Path.Combine(temp.Path, "cancel.zip");
        await Assert.ThrowsAsync<OperationCanceledException>(() => new VerifiedZipWriter(new CancelingSource(cancel))
            .WriteAsync(path, [new("ok", SourcePath: "unused")], Report, cancel.Token));
        Assert.True(!Directory.EnumerateFiles(temp.Path).Any());
    }

    public static async Task CollisionDuringVerification()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "out.zip");
        var verifier = new CollidingVerifier(path);
        var result = await new VerifiedZipWriter(verifier: verifier).WriteAsync(path, [new("ok", Content: [1])],
            summary => summary.OutputFileName, default);
        Assert.Equal(2, verifier.Calls);
        Assert.Equal("existing", File.ReadAllText(path));
        using var zip = ZipFile.OpenRead(result.Path);
        using var report = new StreamReader(zip.GetEntry("manifest/backup-report.txt")!.Open());
        Assert.Equal(Path.GetFileName(result.Path), await report.ReadToEndAsync());
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());
    }

    public static async Task ZipAndLogNamesAreCultureIndependent()
    {
        using var temp = new TempDirectory();
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var config = BackupConfig.Defaults(temp.Path);
            config.ModsDir = Path.Combine(temp.Path, "mods");
            config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
            config.JustBackupDir = Path.Combine(temp.Path, "jb");
            config.IncludeJustBackup = false; config.IncludePenumbra = false;
            Directory.CreateDirectory(Path.Combine(config.ModsDir, "[test]"));
            File.WriteAllText(Path.Combine(config.ModsDir, "[test]", "meta.json"), """{"Name":"Test"}""");
            Directory.CreateDirectory(config.XIVLauncherDir);
            File.WriteAllText(Path.Combine(config.XIVLauncherDir, "dalamudConfig.json"), "{}");
            var before = DateTime.Now;
            var result = await new BackupService().RunAsync(config, null, null, default);
            var after = DateTime.Now;
            var prefixes = new[]
            {
                before.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                after.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            }.Distinct().ToArray();
            Assert.True(result.ZipPath != null);
            Assert.True(result.LogPath != null);
            var zipName = Path.GetFileName(result.ZipPath!);
            var logName = Path.GetFileName(result.LogPath!);
            Assert.True(prefixes.Any(d => zipName.StartsWith($"FFXIV-Backup-{d}_", StringComparison.Ordinal)));
            Assert.True(prefixes.Any(d => logName.StartsWith($"xivbackup-{d}_", StringComparison.Ordinal)));
            var firstLine = File.ReadLines(result.LogPath!).First();
            Assert.True(prefixes.Any(d => firstLine.StartsWith($"[{d} ", StringComparison.Ordinal)));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    public static async Task BlankLauncherDoesNotReadRelativeDalamudConfig()
    {
        using var temp = new TempDirectory();
        var cwd = Directory.CreateDirectory(Path.Combine(temp.Path, "cwd")).FullName;
        File.WriteAllText(Path.Combine(cwd, "dalamudConfig.json"), "{}");
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "missing-mods");
        config.XIVLauncherDir = "";
        config.JustBackupDir = Path.Combine(temp.Path, "missing-jb");
        config.IncludeMods = config.IncludePenumbra = config.IncludeJustBackup = false;
        config.IncludeDalamud = true;
        var old = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = cwd;
            var result = await new BackupService().RunAsync(config, null, null, default);
            Assert.Equal(2, result.ExitCode);
            Assert.True(result.ZipPath == null);
        }
        finally { Environment.CurrentDirectory = old; }
    }

    public static async Task CanceledRunCarriesLogPath()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        BackupCanceledException? canceled = null;
        try { await new BackupService().RunAsync(config, null, null, cancel.Token); }
        catch (BackupCanceledException ex) { canceled = ex; }
        Assert.True(canceled is not null);
        Assert.True(canceled!.LogPath is not null && File.Exists(canceled.LogPath));
        Assert.True(File.ReadAllText(canceled.LogPath!).Contains("Backup canceled."));
    }

    public static async Task InvalidDataFailureReturnsResultAndLog()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.IncludeJustBackup = false; config.IncludePenumbra = false;
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "[test]"));
        File.WriteAllText(Path.Combine(config.ModsDir, "[test]", "meta.json"), """{"Name":"Test"}""");
        Directory.CreateDirectory(config.XIVLauncherDir);
        File.WriteAllText(Path.Combine(config.XIVLauncherDir, "dalamudConfig.json"), "{}");
        var writer = new VerifiedZipWriter(verifier: new InvalidDataVerifier());
        var result = await new BackupService(writer: writer).RunAsync(config, null, null, default);
        Assert.Equal("Failed", result.Status);
        Assert.Equal(2, result.ExitCode);
        Assert.True(result.LogPath != null && File.Exists(result.LogPath));
        Assert.True(File.ReadAllText(result.LogPath!).Contains("archive broke"));
    }

    sealed class InvalidDataVerifier : IZipVerifier
    {
        public Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token) =>
            Task.FromException(new InvalidDataException("archive broke"));
    }

    sealed class CollidingVerifier(string path) : IZipVerifier
    {
        public int Calls { get; private set; }
        public async Task VerifyAsync(string temporary, IReadOnlyList<EntryDigest> expected, CancellationToken token)
        {
            await new ZipVerifier().VerifyAsync(temporary, expected, token);
            if (++Calls == 1) File.WriteAllText(path, "existing");
        }
    }

    sealed class ReplacingSource(byte[] replacement) : IArchiveSource
    {
        readonly FileArchiveSource files = new();
        public Stream OpenRead(ArchiveItem item) => item.EntryName.StartsWith("justbackup/", StringComparison.Ordinal)
            ? new MemoryStream(replacement, false) : files.OpenRead(item);
    }
    sealed class CancelingSource(CancellationTokenSource cancel) : IArchiveSource
    {
        public Stream OpenRead(ArchiveItem item) => new CancelingStream(cancel);
    }
    sealed class CancelingStream(CancellationTokenSource cancel) : MemoryStream([1, 2, 3])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            cancel.Cancel();
            return ValueTask.FromCanceled<int>(token);
        }
    }

    sealed class BrokenSource : IArchiveSource
    {
        public Stream OpenRead(ArchiveItem item) => new BrokenStream();
    }
    sealed class BrokenStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            ValueTask.FromException<int>(new IOException("read failed"));
    }
    sealed class BrokenVerifier : IZipVerifier
    {
        public Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token) =>
            Task.FromException(new IOException("verification failed"));
    }
}
