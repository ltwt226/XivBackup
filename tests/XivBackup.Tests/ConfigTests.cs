using XivBackup.Core;

namespace XivBackup.Tests;

internal static class ConfigTests
{
    public static Task InstalledAndPortableDataLocations()
    {
        using var temp = new TempDirectory();
        var installedData = Path.Combine(temp.Path, "user-data");
        Assert.Equal(temp.Path, LaunchOptions.DefaultDataDir(temp.Path, installedData));
        File.WriteAllText(Path.Combine(temp.Path, LaunchOptions.InstalledMarkerFileName), "installed");
        Assert.Equal(installedData, LaunchOptions.DefaultDataDir(temp.Path, installedData));
        Assert.Equal(temp.Path, LaunchOptions.Parse(["--data-dir", temp.Path], installedData).DataDir);
        return Task.CompletedTask;
    }

    public static Task LaunchOptionsResolvePaths()
    {
        using var temp = new TempDirectory();
        Assert.Equal(temp.Path, LaunchOptions.Parse([], temp.Path).DataDir);
        var other = Path.Combine(temp.Path, "other");
        Assert.Equal(other, LaunchOptions.Parse(["--data-dir", other], temp.Path).DataDir);
        bool rejected = false;
        try { LaunchOptions.Parse(["--data-dir"], temp.Path); } catch (ArgumentException) { rejected = true; }
        Assert.True(rejected);
        return Task.CompletedTask;
    }
    public static Task FreshConfigDefaultsToSystem()
    {
        using var temp = new TempDirectory();
        Assert.Equal("System", BackupConfig.Defaults(temp.Path).Theme);
        Assert.Equal("System", ConfigStore.Load(temp.Path).Theme);
        return Task.CompletedTask;
    }
    public static Task LegacyConfigDefaultsToSystem()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"ModsDir":"D:\\Mods","IncludeMods":false}""");
        var config = ConfigStore.Load(temp.Path);
        Assert.Equal("System", config.Theme);
        Assert.Equal(@"D:\Mods", config.ModsDir);
        Assert.Equal(false, config.IncludeMods);
        return Task.CompletedTask;
    }
    public static Task InvalidThemeDefaultsToSystem()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"Theme":"unknown"}""");
        Assert.Equal("System", ConfigStore.Load(temp.Path).Theme);
        return Task.CompletedTask;
    }
    public static Task NormalizeThemeCanonicalizesValues()
    {
        Assert.Equal("Light", BackupConfig.NormalizeTheme("light"));
        Assert.Equal("Dark", BackupConfig.NormalizeTheme("DARK"));
        Assert.Equal("System", BackupConfig.NormalizeTheme("system"));
        Assert.Equal("System", BackupConfig.NormalizeTheme(null));
        Assert.Equal("System", BackupConfig.NormalizeTheme("unknown"));
        return Task.CompletedTask;
    }
    public static Task ExplicitSavedThemeStaysExplicit()
    {
        using var temp = new TempDirectory();
        foreach (var theme in new[] { "Light", "Dark" })
        {
            File.WriteAllText(Path.Combine(temp.Path, "config.json"), $"{{\"Theme\":\"{theme}\"}}");
            Assert.Equal(theme, ConfigStore.Load(temp.Path).Theme);
        }
        return Task.CompletedTask;
    }
    public static Task SystemThemeRoundTripsThroughSave()
    {
        using var temp = new TempDirectory();
        ConfigStore.Save(temp.Path, BackupConfig.Defaults(temp.Path));
        Assert.Equal("System", ConfigStore.Load(temp.Path).Theme);
        Assert.True(File.ReadAllText(Path.Combine(temp.Path, "config.json")).Contains("\"Theme\": \"System\""));
        return Task.CompletedTask;
    }
    public static Task RoundTripPreservesThemeAndPaths()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.Theme = "Dark"; config.ModsDir = @"D:\Mods";
        ConfigStore.Save(temp.Path, config);
        var loaded = ConfigStore.Load(temp.Path);
        Assert.Equal("Dark", loaded.Theme);
        Assert.Equal(@"D:\Mods", loaded.ModsDir);
        Assert.True(!File.ReadAllText(Path.Combine(temp.Path, "config.json")).Contains("Override"));
        return Task.CompletedTask;
    }
    public static Task NullAndBlankPathsUseDefaults()
    {
        using var temp = new TempDirectory();
        var defaults = BackupConfig.Defaults(temp.Path);
        foreach (var json in new[]
        {
            """{"ModsDir":null,"XIVLauncherDir":null,"JustBackupDir":null,"OutputDir":null,"LogDir":null}""",
            """{"ModsDir":" ","XIVLauncherDir":"","JustBackupDir":"  ","OutputDir":"","LogDir":" "}"""
        })
        {
            File.WriteAllText(Path.Combine(temp.Path, "config.json"), json);
            var loaded = ConfigStore.Load(temp.Path);
            Assert.Equal(defaults.ModsDir, loaded.ModsDir);
            Assert.Equal(defaults.XIVLauncherDir, loaded.XIVLauncherDir);
            Assert.Equal(defaults.JustBackupDir, loaded.JustBackupDir);
            Assert.Equal(defaults.OutputDir, loaded.OutputDir);
            Assert.Equal(defaults.LogDir, loaded.LogDir);
        }
        return Task.CompletedTask;
    }
    public static Task InvalidDataDirIsUsageError()
    {
        using var temp = new TempDirectory();
        string[] invalid =
        [
            "C:\\bad:dir", "C:\\bad<dir", "C:\\bad|dir", "C:\\bad*dir",
            Path.Combine(temp.Path, "CON"), new string('a', 40000)
        ];
        foreach (var path in invalid)
        {
            bool rejected = false;
            try { LaunchOptions.Parse(["--data-dir", path], temp.Path); }
            catch (ArgumentException ex) { rejected = ex.Message.Contains("Usage:"); }
            Assert.True(rejected);
        }
        var valid = Path.Combine(temp.Path, "My Data.v1");
        Assert.Equal(Path.GetFullPath(valid), LaunchOptions.Parse(["--data-dir", valid], temp.Path).DataDir);
        return Task.CompletedTask;
    }
    public static Task FreshAndLegacyZoomDefaultTo100()
    {
        using var temp = new TempDirectory();
        Assert.Equal(100, BackupConfig.Defaults(temp.Path).ZoomPercent);
        Assert.Equal(100, ConfigStore.Load(temp.Path).ZoomPercent);
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"ModsDir":"D:\\Mods","IncludeMods":false}""");
        var loaded = ConfigStore.Load(temp.Path);
        Assert.Equal(100, loaded.ZoomPercent);
        Assert.Equal(@"D:\Mods", loaded.ModsDir);
        return Task.CompletedTask;
    }
    public static Task ZoomPresetsAndNormalization()
    {
        Assert.Equal("80,90,100,125,150", string.Join(",", BackupConfig.ZoomPresets));
        foreach (int preset in new[] { 80, 90, 100, 125, 150 })
            Assert.Equal(preset, BackupConfig.NormalizeZoomPercent(preset));
        foreach (int invalid in new[] { -1, 0, 79, 99, 110, 200 })
            Assert.Equal(100, BackupConfig.NormalizeZoomPercent(invalid));
        return Task.CompletedTask;
    }
    public static Task SupportedZoomRoundTripsThroughSave()
    {
        using var temp = new TempDirectory();
        foreach (int preset in new[] { 80, 90, 100, 125, 150 })
        {
            var config = BackupConfig.Defaults(temp.Path);
            config.ZoomPercent = preset;
            ConfigStore.Save(temp.Path, config);
            Assert.Equal(preset, ConfigStore.Load(temp.Path).ZoomPercent);
            Assert.True(File.ReadAllText(Path.Combine(temp.Path, "config.json")).Contains($"\"ZoomPercent\": {preset}"));
        }
        return Task.CompletedTask;
    }
    public static Task InvalidSavedZoomNormalizesAndPreservesOtherSettings()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"Theme":"Dark","ZoomPercent":110,"ModsDir":"D:\\Mods"}""");
        var loaded = ConfigStore.Load(temp.Path);
        Assert.Equal(100, loaded.ZoomPercent);
        Assert.Equal("Dark", loaded.Theme);
        Assert.Equal(@"D:\Mods", loaded.ModsDir);
        var config = BackupConfig.Defaults(temp.Path);
        config.ZoomPercent = 200;
        ConfigStore.Save(temp.Path, config);
        Assert.Equal(100, config.ZoomPercent);
        Assert.Equal(100, ConfigStore.Load(temp.Path).ZoomPercent);
        return Task.CompletedTask;
    }
    public static Task KeepLastBackupsDefaultsNormalizesAndRoundTrips()
    {
        using var temp = new TempDirectory();
        Assert.Equal(0, BackupConfig.Defaults(temp.Path).KeepLastBackups);
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"ModsDir":"D:\\Mods","IncludeMods":false}""");
        Assert.Equal(0, ConfigStore.Load(temp.Path).KeepLastBackups);
        Assert.Equal(0, BackupConfig.NormalizeKeepLastBackups(-5));
        Assert.Equal(0, BackupConfig.NormalizeKeepLastBackups(0));
        Assert.Equal(3, BackupConfig.NormalizeKeepLastBackups(3));
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"KeepLastBackups":-4,"ModsDir":"D:\\Mods"}""");
        var loaded = ConfigStore.Load(temp.Path);
        Assert.Equal(0, loaded.KeepLastBackups);
        Assert.Equal(@"D:\Mods", loaded.ModsDir);
        var config = BackupConfig.Defaults(temp.Path);
        config.KeepLastBackups = 7;
        ConfigStore.Save(temp.Path, config);
        Assert.Equal(7, ConfigStore.Load(temp.Path).KeepLastBackups);
        Assert.True(File.ReadAllText(Path.Combine(temp.Path, "config.json")).Contains("\"KeepLastBackups\": 7"));
        config.KeepLastBackups = -2;
        ConfigStore.Save(temp.Path, config);
        Assert.Equal(0, config.KeepLastBackups);
        Assert.Equal(0, ConfigStore.Load(temp.Path).KeepLastBackups);
        return Task.CompletedTask;
    }

    public static Task SchemaInvalidZoomPreservesOtherSettings()
    {
        using var temp = new TempDirectory();
        (string Json, int Expected)[] cases =
        [
            ("\"150\"", 150),
            ("null", 100),
            ("100.0", 100),
            ("\"bogus\"", 100),
            ("true", 100)
        ];
        foreach (var (json, expected) in cases)
        {
            File.WriteAllText(Path.Combine(temp.Path, "config.json"),
                $"{{\"Theme\":\"Dark\",\"ZoomPercent\":{json},\"ModsDir\":\"D:\\\\Mods\"}}");
            var loaded = ConfigStore.Load(temp.Path);
            Assert.Equal(expected, loaded.ZoomPercent);
            Assert.Equal("Dark", loaded.Theme);
            Assert.Equal(@"D:\Mods", loaded.ModsDir);
        }
        return Task.CompletedTask;
    }
}
