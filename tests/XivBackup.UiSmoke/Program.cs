using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.UiSmoke;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string? scenario = args.FirstOrDefault() ?? ChooseScenario();
        if (scenario is null) return;
        if (scenario is not ("newer" or "current" or "missing" or "offline" or "slow" or "failed-launch" or "backup" or "minimum" or "system-dark" or "zoom" or "history" or "encrypted" or "restore" or "motion" or "manifest"))
            throw new ArgumentException("Use newer, current, missing, offline, slow, failed-launch, backup, minimum, system-dark, zoom, history, encrypted, restore, motion or manifest.");
        var directory = Directory.CreateTempSubdirectory("XivBackupUiSmoke-");
        try
        {
            using var client = new HttpClient(new ScenarioHandler(scenario));
            var config = BackupConfig.Defaults(directory.FullName);
            config.ModsDir = Path.Combine(directory.FullName, "mods");
            config.XIVLauncherDir = Path.Combine(directory.FullName, "launcher");
            config.JustBackupDir = Path.Combine(directory.FullName, "justbackup");
            Directory.CreateDirectory(Path.Combine(config.ModsDir, "Test"));
            File.WriteAllText(Path.Combine(config.ModsDir, "Test", "meta.json"), """{"Name":"Test"}""");
            Directory.CreateDirectory(config.XIVLauncherDir);
            File.WriteAllText(Path.Combine(config.XIVLauncherDir, "dalamudConfig.json"), "{} ");
            if (scenario == "backup") config.IncludeJustBackup = false;
            if (scenario == "motion") { config.IncludeJustBackup = false; CreateHistory(config.OutputDir); }
            if (scenario == "zoom") config.ZoomPercent = 150;
            if (scenario == "encrypted")
            {
                config.EncryptBackups = true;
                CreateEncryptedBackup(config.OutputDir, "FFXIV-Backup-2026-12-30_120000.zip");
            }
            if (scenario == "history") CreateHistory(config.OutputDir);
            if (scenario == "manifest") { config.IncludeJustBackup = false; CreateManifestHistory(config.OutputDir); }
            string? restoreBackup = scenario == "restore" ? CreateRestoreBackup(config) : null;
            var service = new BackupService(writer: scenario == "backup" ? new VerifiedZipWriter(verifier: new DelayedVerifier()) : null);
            using var form = new MainForm(config, service, directory.FullName,
                new UpdateChecker(client), new Version(1, 0, 0, 0), path =>
                {
                    if (scenario == "failed-launch") throw new InvalidOperationException("Simulated launch failure.");
                    File.Delete(path);
                    Directory.Delete(Path.GetDirectoryName(path)!);
                    return true;
                }, isWindowsDark: () => scenario == "system-dark");
            if (scenario == "minimum") form.Size = form.MinimumSize;
            if (scenario == "zoom") form.Size = form.MinimumSize;
            if (scenario is "history" or "encrypted" or "manifest") form.Shown += (_, _) => form.ShowRecentBackups();
            if (scenario == "restore") form.Shown += (_, _) => form.ShowCompareRestoreDialog(restoreBackup);
            Application.Run(form);
        }
        finally { directory.Delete(recursive: true); }
    }

    static string SyntheticReport(DateTime generated, int warnings, int errors) =>
        "XivBackup Report\n================\n" +
        $"Generated: {generated.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}\n" +
        $"Warnings ({warnings}):\n  (none)\nErrors ({errors}):\n  (none)\n";

    const string SmokePassword = "xivbackup-smoke-pass";
    const string SmokeManifestHtml = "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>FFXIV Mod Inventory</title></head><body><main><h1>FFXIV Mod Inventory</h1><p>Synthetic UI smoke manifest.</p></main></body></html>";

    static void CreateEncryptedBackup(string outputDir, string fileName, bool includeManifest = false)
    {
        Directory.CreateDirectory(outputDir);
        var items = new List<ArchiveItem>
        {
            new("RESTORE.md", Content: Encoding.UTF8.GetBytes("# Restore"), Required: true)
        };
        if (includeManifest)
            items.Add(new(BackupFormat.ModsHtmlEntry, Content: Encoding.UTF8.GetBytes(SmokeManifestHtml), Required: true));
        new VerifiedZipWriter().WriteAsync(Path.Combine(outputDir, fileName), items,
            _ => SyntheticReport(new DateTime(2026, 12, 30, 12, 0, 0), 0, 0), default,
            new BackupEncryption(SmokePassword)).GetAwaiter().GetResult();
    }

    static void CreatePlainBackup(string outputDir, string fileName, bool includeManifest, DateTime generated,
        int warnings = 0)
    {
        Directory.CreateDirectory(outputDir);
        var items = new List<ArchiveItem>
        {
            new("RESTORE.md", Content: Encoding.UTF8.GetBytes("# Restore"), Required: true)
        };
        if (includeManifest)
            items.Add(new(BackupFormat.ModsHtmlEntry, Content: Encoding.UTF8.GetBytes(SmokeManifestHtml), Required: true));
        new VerifiedZipWriter().WriteAsync(Path.Combine(outputDir, fileName), items,
            _ => SyntheticReport(generated, warnings, 0), default).GetAwaiter().GetResult();
    }

    static void CreateManifestHistory(string outputDir)
    {
        CreatePlainBackup(outputDir, "FFXIV-Backup-2026-12-30_120000.zip", true, new DateTime(2026, 12, 30, 12, 0, 0));
        CreateEncryptedBackup(outputDir, "FFXIV-Backup-2026-12-29_120000.zip", includeManifest: true);
        CreatePlainBackup(outputDir, "FFXIV-Backup-2026-12-28_120000.zip", false, new DateTime(2026, 12, 28, 12, 0, 0));
    }

    static void CreateHistory(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        CreateEncryptedBackup(outputDir, "FFXIV-Backup-2026-12-30_120000.zip");
        var writer = new VerifiedZipWriter();
        writer.WriteAsync(Path.Combine(outputDir, "FFXIV-Backup-2026-12-29_091000.zip"),
            [new("RESTORE.md", Content: Encoding.UTF8.GetBytes("# Restore"), Required: true)],
            _ => SyntheticReport(new DateTime(2026, 12, 29, 9, 10, 0), 0, 0), default).GetAwaiter().GetResult();
        writer.WriteAsync(Path.Combine(outputDir, "FFXIV-Backup-2026-12-28_203100.zip"),
            [new("RESTORE.md", Content: Encoding.UTF8.GetBytes("# Restore"), Required: true)],
            _ => SyntheticReport(new DateTime(2026, 12, 28, 20, 31, 0), 2, 0), default).GetAwaiter().GetResult();
        using (var legacy = ZipFile.Open(Path.Combine(outputDir, "FFXIV-Backup-2026-12-27_080000.zip"), ZipArchiveMode.Create))
        {
            var report = legacy.CreateEntry("manifest/backup-report.txt");
            using (var stream = report.Open())
                stream.Write(Encoding.UTF8.GetBytes(SyntheticReport(new DateTime(2026, 12, 27, 8, 0, 0), 1, 0)));
            var restore = legacy.CreateEntry("RESTORE.md");
            using (var stream = restore.Open())
                stream.Write(Encoding.UTF8.GetBytes("# Restore"));
        }
        File.WriteAllBytes(Path.Combine(outputDir, "FFXIV-Backup-2026-12-26_070000.zip"), [1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(outputDir, "unrelated.zip"), "not a backup");
        File.WriteAllText(Path.Combine(outputDir, "notes.txt"), "notes");
    }

    static string CreateRestoreBackup(BackupConfig config)
    {
        string collections = Path.Combine(config.XIVLauncherDir, "pluginConfigs", "Penumbra", "collections");
        Directory.CreateDirectory(collections);
        File.WriteAllText(Path.Combine(collections, "default.json"),
            """{"Name":"Default","Settings":{"Test":{"Enabled":false,"Priority":0},"AddedMod":{"Enabled":true,"Priority":5},"ExactNew":{"Enabled":true,"Priority":2}}}""");
        File.WriteAllText(Path.Combine(config.XIVLauncherDir, "pluginConfigs", "Penumbra.json"), """{"current":true}""");
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "AddedMod"));
        File.WriteAllText(Path.Combine(config.ModsDir, "AddedMod", "meta.json"), """{"Name":"Added Mod","Author":"Author","Version":"1.0"}""");
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "ExactNew"));
        File.WriteAllText(Path.Combine(config.ModsDir, "ExactNew", "meta.json"), """{"Name":"Exact Mod","Author":"Author","Version":"1.0"}""");
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "PossibleNew"));
        File.WriteAllText(Path.Combine(config.ModsDir, "PossibleNew", "meta.json"), """{"Name":"Possible Mod","Author":"Author","Version":"2.0","Website":"https://example.com"}""");
        File.WriteAllText(Path.Combine(config.ModsDir, "Test", "meta.json"), """{"Name":"Test Mod","Author":"Author","Version":"2.0"}""");
        var inventory = new Inventory(
        [
            new("Test", "Test Mod", "Author", "1.0", "", "", [new("Default", true, 10)], "OK", ""),
            new("OldMod", "Old Mod", "Author", "1.0", "", "", [new("Default", true, 1)], "OK", ""),
            new("ExactOld", "Exact Mod", "Author", "1.0", "", "", [], "OK", ""),
            new("PossibleOld", "Possible Mod", "Author", "1.0", "", "https://example.com", [], "OK", "")
        ], [], 4, 0);
        string manifest = ManifestRenderer.Json(inventory, new DateTime(2026, 12, 29, 9, 10, 0), false);
        Directory.CreateDirectory(config.OutputDir);
        string path = Path.Combine(config.OutputDir, "FFXIV-Backup-2026-12-29_091000.zip");
        new VerifiedZipWriter().WriteAsync(path,
        [
            new("manifest/mods.json", Content: Encoding.UTF8.GetBytes(manifest), Required: true),
            new("penumbra/Penumbra.json", Content: Encoding.UTF8.GetBytes("""{"backup":true}"""), Required: true),
            new("penumbra/Penumbra/collections/default.json", Content: Encoding.UTF8.GetBytes("""{"Name":"Default","Settings":{"Test":{"Enabled":true,"Priority":10}}}"""), Required: true),
            new("dalamud/dalamudConfig.json", Content: Encoding.UTF8.GetBytes("""{"backup":true}"""), Required: true)
        ], _ => SyntheticReport(new DateTime(2026, 12, 29, 9, 10, 0), 0, 0), default).GetAwaiter().GetResult();
        return path;
    }

    sealed class DelayedVerifier : IZipVerifier
    {
        public async Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token)
        {
            await Task.Delay(TimeSpan.FromSeconds(15), token);
            await new ZipVerifier().VerifyAsync(path, expected, token);
        }
    }

    static string? ChooseScenario()
    {
        using var form = new Form { Text = "XivBackup UI smoke", ClientSize = new(340, 125),
            StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false };
        var choices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Left = 16, Top = 38, Width = 308 };
        choices.Items.AddRange(["newer", "current", "missing", "offline", "slow", "failed-launch", "backup", "minimum", "system-dark", "zoom", "history", "encrypted", "restore", "motion", "manifest"]);
        choices.SelectedIndex = 0;
        var start = new Button { Text = "Start", DialogResult = DialogResult.OK, Left = 234, Top = 80, Width = 90 };
        form.Controls.Add(new Label { Text = "Simulated release scenario", Left = 16, Top = 14, AutoSize = true });
        form.Controls.Add(choices); form.Controls.Add(start); form.AcceptButton = start;
        return form.ShowDialog() == DialogResult.OK ? choices.SelectedItem?.ToString() : null;
    }

    sealed class ScenarioHandler(string scenario) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                if (scenario == "offline") throw new HttpRequestException("Simulated offline response.");
                string tag = scenario is "current" or "history" or "restore" ? "v1.0.0" : "v1.2.0";
                string page = $"https://github.com/ltwt226/XivBackup/releases/tag/{tag}";
                var releaseBytes = new byte[scenario == "slow" ? 1024 * 1024 : 32];
                string digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(releaseBytes));
                var assets = scenario == "missing" ? Array.Empty<object>() :
                    new object[] { new { name = "XivBackup-Setup-win-x64.exe", browser_download_url = "https://github.com/example/setup.exe", digest } };
                string json = JsonSerializer.Serialize(new { tag_name = tag, html_url = page, assets });
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
            }
            var bytes = new byte[scenario == "slow" ? 1024 * 1024 : 32];
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StreamContent(new ScenarioStream(bytes, scenario == "slow")) });
        }
    }

    sealed class ScenarioStream(byte[] bytes, bool slow) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (slow) await Task.Delay(150, cancellationToken);
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 8192)], cancellationToken);
        }
    }
}
