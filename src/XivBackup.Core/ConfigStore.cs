using System.Text.Json;

namespace XivBackup.Core;

public static class ConfigStore
{
    static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static BackupConfig Load(string dataDir)
    {
        var defaults = BackupConfig.Defaults(dataDir);
        var path = Path.Combine(dataDir, "config.json");
        if (!File.Exists(path)) return defaults;
        try
        {
            var config = JsonSerializer.Deserialize<BackupConfig>(File.ReadAllText(path), Options) ?? defaults;
            config.Theme = BackupConfig.NormalizeTheme(config.Theme);
            config.ZoomPercent = BackupConfig.NormalizeZoomPercent(config.ZoomPercent);
            config.KeepLastBackups = BackupConfig.NormalizeKeepLastBackups(config.KeepLastBackups);
            if (string.IsNullOrWhiteSpace(config.ModsDir)) config.ModsDir = defaults.ModsDir;
            if (string.IsNullOrWhiteSpace(config.XIVLauncherDir)) config.XIVLauncherDir = defaults.XIVLauncherDir;
            if (string.IsNullOrWhiteSpace(config.JustBackupDir)) config.JustBackupDir = defaults.JustBackupDir;
            if (string.IsNullOrWhiteSpace(config.OutputDir)) config.OutputDir = defaults.OutputDir;
            if (string.IsNullOrWhiteSpace(config.LogDir)) config.LogDir = defaults.LogDir;
            return config;
        }
        catch (JsonException) { return defaults; }
        catch (IOException) { return defaults; }
        catch (UnauthorizedAccessException) { return defaults; }
    }

    public static void Save(string dataDir, BackupConfig config)
    {
        Directory.CreateDirectory(dataDir);
        config.Theme = BackupConfig.NormalizeTheme(config.Theme);
        config.ZoomPercent = BackupConfig.NormalizeZoomPercent(config.ZoomPercent);
        config.KeepLastBackups = BackupConfig.NormalizeKeepLastBackups(config.KeepLastBackups);
        File.WriteAllText(Path.Combine(dataDir, "config.json"), JsonSerializer.Serialize(config, Options));
    }
}
