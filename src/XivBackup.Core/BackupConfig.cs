namespace XivBackup.Core;

public sealed class BackupConfig
{
    public string ModsDir { get; set; } = @"C:\FFXIV Mods";
    public string XIVLauncherDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
    public string JustBackupDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JustBackup");
    public string OutputDir { get; set; } = "";
    public string LogDir { get; set; } = "";
    public string Theme { get; set; } = "System";
    public bool IncludeMods { get; set; } = true;
    public bool IncludePenumbra { get; set; } = true;
    public bool IncludeOrphans { get; set; }
    public bool IncludeJustBackup { get; set; } = true;
    public bool IncludeDalamud { get; set; } = true;

    public static BackupConfig Defaults(string dataDir) => new()
    {
        OutputDir = Path.Combine(dataDir, "out"),
        LogDir = Path.Combine(dataDir, "logs")
    };

    public static string NormalizeTheme(string? theme) =>
        string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Dark" :
        string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "System";
}
