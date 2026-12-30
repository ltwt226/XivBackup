namespace XivBackup.Core;

public static class ThemeResolver
{
    public static string Resolve(string? preference, Func<bool?> isWindowsDark)
    {
        var theme = BackupConfig.NormalizeTheme(preference);
        if (theme != "System") return theme;
        try { return isWindowsDark() == true ? "Dark" : "Light"; }
        catch (Exception) { return "Light"; }
    }

    public static bool? InterpretRegistryValue(object? value) =>
        value is int number ? number switch { 0 => true, 1 => false, _ => null } : null;

    public static string Toggle(string activeTheme) => activeTheme == "Dark" ? "Light" : "Dark";
}
