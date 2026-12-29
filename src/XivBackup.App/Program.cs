using XivBackup.Core;

namespace XivBackup.App;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        LaunchOptions options;
        var installedDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XivBackup");
        var defaultDataDir = LaunchOptions.DefaultDataDir(AppContext.BaseDirectory, installedDataDir);
        try { options = LaunchOptions.Parse(args, defaultDataDir); }
        catch (ArgumentException ex) { MessageBox.Show(ex.Message, "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
        using var mutex = new Mutex(true, @"Local\XivBackup_SingleInstance_Mutex", out bool created);
        if (!created) { MessageBox.Show("XivBackup is already running.", "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        try { Application.Run(new MainForm(ConfigStore.Load(options.DataDir), new BackupService(), options.DataDir)); }
        finally { mutex.ReleaseMutex(); }
    }
}
