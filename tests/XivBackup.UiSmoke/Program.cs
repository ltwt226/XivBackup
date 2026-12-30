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
        if (scenario is not ("newer" or "current" or "missing" or "offline" or "slow" or "failed-launch" or "backup" or "minimum" or "system-dark" or "zoom"))
            throw new ArgumentException("Use newer, current, missing, offline, slow, failed-launch, backup, minimum, system-dark or zoom.");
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
            if (scenario == "zoom") config.ZoomPercent = 150;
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
            Application.Run(form);
        }
        finally { directory.Delete(recursive: true); }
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
        choices.Items.AddRange(["newer", "current", "missing", "offline", "slow", "failed-launch", "backup", "minimum", "system-dark", "zoom"]);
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
                string tag = scenario == "current" ? "v1.0.0" : "v1.2.0";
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
