using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace XivBackup.Core;

public sealed class BackupConfig
{
    public string ModsDir { get; set; } = @"C:\FFXIV Mods";
    public string XIVLauncherDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
    public string JustBackupDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JustBackup");
    public string OutputDir { get; set; } = "";
    public string LogDir { get; set; } = "";
    public string Theme { get; set; } = "System";
    [JsonConverter(typeof(ZoomPercentJsonConverter))]
    public int ZoomPercent { get; set; } = 100;
    public int KeepLastBackups { get; set; }
    public bool IncludeMods { get; set; } = true;
    public bool IncludePenumbra { get; set; } = true;
    public bool IncludeOrphans { get; set; }
    public bool IncludeJustBackup { get; set; } = true;
    public bool IncludeDalamud { get; set; } = true;
    public bool EncryptBackups { get; set; }

    public static BackupConfig Defaults(string dataDir) => new()
    {
        OutputDir = Path.Combine(dataDir, "out"),
        LogDir = Path.Combine(dataDir, "logs")
    };

    public static string NormalizeTheme(string? theme) =>
        string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Dark" :
        string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "System";

    public static IReadOnlyList<int> ZoomPresets { get; } = [80, 90, 100, 125, 150];

    public static int NormalizeZoomPercent(int percent) => ZoomPresets.Contains(percent) ? percent : 100;

    public static int NormalizeKeepLastBackups(int value) => Math.Max(0, value);

    sealed class ZoomPercentJsonConverter : JsonConverter<int>
    {
        public override bool HandleNull => true;

        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Number:
                    if (reader.TryGetInt32(out int number)) return number;
                    if (reader.TryGetDouble(out double floating) && double.IsFinite(floating) &&
                        floating >= int.MinValue && floating <= int.MaxValue)
                        return (int)Math.Round(floating, MidpointRounding.AwayFromZero);
                    return 100;
                case JsonTokenType.String:
                    return int.TryParse(reader.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 100;
                case JsonTokenType.Null:
                    return 100;
                default:
                    reader.Skip();
                    return 100;
            }
        }

        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
            writer.WriteNumberValue(value);
    }
}
