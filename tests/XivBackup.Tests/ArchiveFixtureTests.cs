using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class ArchiveFixtureTests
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

    static string Normalize(string text) => text.Replace("\r\n", "\n").TrimEnd();
    // Reference outputs are checked in so the tests need no external script runtime.
    static string Expected(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Expected", name));
    static async Task<string> Read(ZipArchive zip, string name)
    {
        using var reader = new StreamReader((zip.GetEntry(name) ?? throw new Exception($"Missing {name}")).Open());
        return await reader.ReadToEndAsync();
    }

    static string ReportFields(string text, string root) => string.Join("\n", Normalize(text)
        .Replace(root, "<fixture>", StringComparison.Ordinal).Split('\n').Where(line =>
            !line.StartsWith("Generated:") && !line.StartsWith("Duration (") && !line.StartsWith("Output archive:") &&
            !line.TrimStart().StartsWith("Modified:") && !line.TrimStart().StartsWith("Age (days):")));

    public static async Task MatchesReferenceArchive()
    {
        using var temp = new TempDirectory();
        string mods = Path.Combine(temp.Path, "mods"), launcher = Path.Combine(temp.Path, "launcher");
        string collections = Path.Combine(launcher, "pluginConfigs", "Penumbra", "collections");
        string jb = Path.Combine(temp.Path, "justbackup"), folder = "[猫] Mod";
        Directory.CreateDirectory(Path.Combine(mods, folder));
        Directory.CreateDirectory(collections); Directory.CreateDirectory(jb);
        var files = new Dictionary<string, string>
        {
            [Path.Combine(mods, folder, "meta.json")] = """{"Name":"Example | Mod","Author":"Author","Version":"1.0","Description":"Fixture","Website":"https://example.com"}""",
            [Path.Combine(collections, "default.json")] = """{"Name":"Default","Settings":{"[猫] Mod":{"Enabled":true,"Priority":10},"Gone":{"Enabled":false,"Priority":0}}}""",
            [Path.Combine(launcher, "pluginConfigs", "Penumbra.json")] = "{}",
            [Path.Combine(launcher, "dalamudConfig.json")] = """{"test":true}""",
            [Path.Combine(jb, "fixture.zip")] = "opaque fixture archive"
        };
        foreach (var (path, content) in files) File.WriteAllText(path, content, new UTF8Encoding(false));
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = mods; config.XIVLauncherDir = launcher; config.JustBackupDir = jb; config.IncludeOrphans = true;
        var result = await new BackupService(new QuietProbe()).RunAsync(config, null, null, default);
        if (result.ZipPath == null) throw new Exception(result.SummaryMessage);
        using var zip = ZipFile.OpenRead(result.ZipPath);
        string[] names = ["manifest/mods.json", "manifest/mods.md", "manifest/mods.html", "manifest/backup-report.txt", "manifest/checksums.json", "RESTORE.md",
            "penumbra/Penumbra.json", "penumbra/Penumbra/collections/default.json", "dalamud/dalamudConfig.json", "justbackup/fixture.zip"];
        Assert.Equal(string.Join("|", names.Order(StringComparer.Ordinal)),
            string.Join("|", zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)));
        Assert.True(ChecksumManifest.TryParse(await Read(zip, "manifest/checksums.json"), out var checksums, out _));
        Assert.Equal("RESTORE.md|dalamud/dalamudConfig.json|justbackup/fixture.zip|manifest/backup-report.txt|" +
            "manifest/mods.html|manifest/mods.json|manifest/mods.md|penumbra/Penumbra.json|penumbra/Penumbra/collections/default.json",
            string.Join("|", checksums.Select(c => c.Name).Order(StringComparer.Ordinal)));
        foreach (var checksum in checksums)
        {
            var entry = zip.GetEntry(checksum.Name)!;
            using var entryStream = entry.Open();
            Assert.Equal(entry.Length, checksum.Length);
            Assert.Equal(await ZipHashing.Sha256Async(entryStream, default), checksum.Sha256);
        }

        var expectedJson = JsonNode.Parse(Expected("mods.json"))!.AsObject();
        var actualJson = JsonNode.Parse(await Read(zip, "manifest/mods.json"))!.AsObject();
        expectedJson.Remove("generatedAt"); actualJson.Remove("generatedAt");
        Assert.True(JsonNode.DeepEquals(expectedJson, actualJson));
        static string Markdown(string text) => string.Join("\n", Normalize(text).Split('\n').Where(l => !l.StartsWith("- **Generated:**")));
        Assert.Equal(Markdown(Expected("mods.md")), Markdown(await Read(zip, "manifest/mods.md")));
        static string Html(string text) => Regex.Replace(Normalize(text),
            @"(<dt>Generated</dt><dd>)[^<]*(</dd>)", "$1<generated>$2");
        Assert.Equal(Html(Expected("mods.html")), Html(await Read(zip, "manifest/mods.html")));
        Assert.Equal(Normalize(Expected("RESTORE.md")), Normalize(await Read(zip, "RESTORE.md")));
        Assert.Equal(Normalize(Expected("backup-report.txt")), ReportFields(await Read(zip, "manifest/backup-report.txt"), temp.Path));
        foreach (var (entry, path) in new[]
        {
            ("penumbra/Penumbra.json", Path.Combine(launcher, "pluginConfigs", "Penumbra.json")),
            ("penumbra/Penumbra/collections/default.json", Path.Combine(collections, "default.json")),
            ("dalamud/dalamudConfig.json", Path.Combine(launcher, "dalamudConfig.json")),
            ("justbackup/fixture.zip", Path.Combine(jb, "fixture.zip"))
        })
            Assert.Equal(files[path], await Read(zip, entry));
    }
}
