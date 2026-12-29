using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class ParityTests
{
    sealed class QuietProbe : IPreflightProbe
    {
        readonly WindowsPreflightProbe real = new();
        public bool DirectoryExists(string path) => real.DirectoryExists(path);
        public void CreateDirectory(string path) => real.CreateDirectory(path);
        public bool CanWriteDirectory(string path) => real.CanWriteDirectory(path);
        public long? AvailableBytes(string path) => real.AvailableBytes(path);
        public IReadOnlyList<string> RunningProcessNames() => [];
    }

    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "XivBackup.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new Exception("Repository root not found.");
    }
    static async Task<string> Read(ZipArchive zip, string name)
    {
        using var reader = new StreamReader((zip.GetEntry(name) ?? throw new Exception($"Missing {name}")).Open());
        return await reader.ReadToEndAsync();
    }
    static string Normalize(string text) => text.Replace("\r\n", "\n").TrimEnd();
    static string ReportFields(string text) => string.Join("\n", Normalize(text).Split('\n').Where(line =>
        !line.StartsWith("Generated:") && !line.StartsWith("Duration (") && !line.StartsWith("Output archive:") &&
        !line.TrimStart().StartsWith("Modified:") && !line.TrimStart().StartsWith("Age (days):")));

    public static async Task PowerShellFixture()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Parity requires Windows PowerShell.");
        using var temp = new TempDirectory();
        string fixture = Path.Combine(temp.Path, "fixture");
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(RepoRoot(), "tests", "Fixtures", "New-ParityFixture.ps1"), "-Root", fixture })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new Exception("Could not start PowerShell.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new Exception($"Fixture failed: {await stderr} {await stdout}");
        var config = JsonSerializer.Deserialize<BackupConfig>(File.ReadAllText(Path.Combine(fixture, "fixture-config.json")))!;
        var baselinePath = File.ReadAllText(Path.Combine(fixture, "baseline-archive.txt")).Trim();
        config.OutputDir = Path.Combine(fixture, "dotnet-out");
        config.LogDir = Path.Combine(fixture, "dotnet-logs");
        var result = await new BackupService(new QuietProbe()).RunAsync(config, null, null, default);
        if (result.ZipPath == null) throw new Exception(result.SummaryMessage);
        using var baseline = ZipFile.OpenRead(baselinePath);
        using var actual = ZipFile.OpenRead(result.ZipPath);
        Assert.Equal(string.Join("|", baseline.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)),
            string.Join("|", actual.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)));
        var expectedJson = JsonNode.Parse(await Read(baseline, "manifest/mods.json"))!.AsObject();
        var actualJson = JsonNode.Parse(await Read(actual, "manifest/mods.json"))!.AsObject();
        expectedJson.Remove("generatedAt"); actualJson.Remove("generatedAt");
        Assert.True(JsonNode.DeepEquals(expectedJson, actualJson));
        static string Markdown(string text) => string.Join("\n", Normalize(text).Split('\n').Where(l => !l.StartsWith("- **Generated:**")));
        Assert.Equal(Markdown(await Read(baseline, "manifest/mods.md")), Markdown(await Read(actual, "manifest/mods.md")));
        Assert.Equal(Normalize(await Read(baseline, "RESTORE.md")), Normalize(await Read(actual, "RESTORE.md")));
        Assert.Equal(ReportFields(await Read(baseline, "manifest/backup-report.txt")), ReportFields(await Read(actual, "manifest/backup-report.txt")));
        foreach (var entry in baseline.Entries.Where(e => e.FullName.StartsWith("penumbra/") || e.FullName.StartsWith("dalamud/") || e.FullName.StartsWith("justbackup/")))
        {
            using var expected = entry.Open(); using var found = actual.GetEntry(entry.FullName)!.Open();
            using var a = new MemoryStream(); using var b = new MemoryStream();
            await expected.CopyToAsync(a); await found.CopyToAsync(b);
            Assert.True(a.ToArray().SequenceEqual(b.ToArray()));
        }
    }
}
