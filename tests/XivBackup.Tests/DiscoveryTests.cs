using XivBackup.Core;
using System.Text.Json;

namespace XivBackup.Tests;

internal static class DiscoveryTests
{
    public static Task LatestAndOverride()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        Directory.CreateDirectory(config.JustBackupDir);
        var old = Path.Combine(config.JustBackupDir, "old.7z");
        var newer = Path.Combine(config.JustBackupDir, "new.zip");
        File.WriteAllText(old, "old"); File.WriteAllText(newer, "new");
        var now = new DateTime(2026, 12, 29);
        File.SetLastWriteTime(old, now.AddDays(-20)); File.SetLastWriteTime(newer, now.AddDays(-16));
        List<string> warnings = [];
        var found = JustBackupFinder.Find(config, null, now, warnings.Add);
        Assert.Equal("new.zip", found?.FileName);
        Assert.True(found!.IsStale && found.SizeBytes == 3 && warnings.Count > 0);
        Assert.Equal("old.7z", JustBackupFinder.Find(config, old, now, warnings.Add)?.FileName);
        Assert.True(JustBackupFinder.Find(config, Path.Combine(temp.Path, "missing.zip"), now, warnings.Add) == null);
        return Task.CompletedTask;
    }

    public static Task OutputPreflight()
    {
        var config = BackupConfig.Defaults("fixture");
        var probe = new Probe();
        Assert.True(Preflight.Check(config, null, probe).CanProceed);
        Assert.True(probe.Created && probe.Probed);
        probe = new Probe { FailCreate = true };
        Assert.True(!Preflight.Check(config, null, probe).CanProceed && !probe.Probed);
        probe = new Probe { Exists = true, Writable = false };
        Assert.True(!Preflight.Check(config, null, probe).CanProceed);
        probe = new Probe { Space = 1 };
        Assert.True(!Preflight.Check(config, null, probe).CanProceed);
        probe = new Probe { Processes = ["ffxiv_dx11"] };
        var result = Preflight.Check(config, null, probe);
        Assert.True(result.CanProceed && result.Warnings.Count > 0);
        probe = new Probe { Space = null };
        result = Preflight.Check(config, null, probe);
        Assert.True(result.CanProceed && result.Warnings.Count > 0);
        config.IncludeMods = config.IncludePenumbra = config.IncludeDalamud = config.IncludeJustBackup = false;
        Assert.True(!Preflight.Check(config, null, probe).CanProceed);
        return Task.CompletedTask;
    }

    public static Task ConfiguredArchiveFallback()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.JustBackupDir = Path.Combine(temp.Path, "missing");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        var plugins = Directory.CreateDirectory(Path.Combine(config.XIVLauncherDir, "pluginConfigs")).FullName;
        var custom = Directory.CreateDirectory(Path.Combine(temp.Path, "custom")).FullName;
        File.WriteAllText(Path.Combine(custom, "backup.7z"), "abc");
        File.WriteAllText(Path.Combine(plugins, "JustBackup.json"), JsonSerializer.Serialize(new { BackupDirectory = custom }));
        var found = JustBackupFinder.Find(config, null, DateTime.Now, _ => { });
        Assert.Equal("backup.7z", found?.FileName);
        Assert.Equal(Path.Combine(temp.Path, "missing"), config.JustBackupDir);
        return Task.CompletedTask;
    }

    public static Task BlankLauncherSkipsRelativeJustBackupSettings()
    {
        using var temp = new TempDirectory();
        var cwd = Directory.CreateDirectory(Path.Combine(temp.Path, "cwd")).FullName;
        var archives = Directory.CreateDirectory(Path.Combine(temp.Path, "archives")).FullName;
        File.WriteAllText(Path.Combine(archives, "backup.zip"), "abc");
        var plugins = Directory.CreateDirectory(Path.Combine(cwd, "pluginConfigs")).FullName;
        File.WriteAllText(Path.Combine(plugins, "JustBackup.json"), JsonSerializer.Serialize(new { BackupDirectory = archives }));
        var config = BackupConfig.Defaults(temp.Path);
        config.XIVLauncherDir = ""; config.JustBackupDir = Path.Combine(temp.Path, "missing-jb");
        var old = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = cwd;
            Assert.True(JustBackupFinder.Find(config, null, DateTime.Now, _ => { }) is null);
        }
        finally { Environment.CurrentDirectory = old; }
        return Task.CompletedTask;
    }

    sealed class Probe : IPreflightProbe
    {
        public bool Exists, Created, Probed, FailCreate;
        public bool Writable = true;
        public long? Space = 1_000_000_000;
        public string[] Processes = [];
        public bool DirectoryExists(string path) => Exists || Created;
        public void CreateDirectory(string path) { if (FailCreate) throw new IOException("creation failed"); Created = true; }
        public bool CanWriteDirectory(string path) { if (!Exists && !Created) throw new Exception("Probe before creation"); Probed = true; return Writable; }
        public long? AvailableBytes(string path) => Space;
        public IReadOnlyList<string> RunningProcessNames() => Processes;
    }
}
