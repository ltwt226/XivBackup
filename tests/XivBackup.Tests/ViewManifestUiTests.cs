using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class ViewManifestUiTests
{
    static BackupHistoryEntry Entry(string path, bool encrypted = false) =>
        new(path, Path.GetFileName(path), new DateTime(2026, 12, 30, 12, 0, 0), 512,
            encrypted ? BackupReportStatus.Encrypted : BackupReportStatus.Ok, 0, 0,
            encrypted ? BackupChecksumState.Encrypted : BackupChecksumState.Sha256,
            encrypted ? "Password required" : "", encrypted);

    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    public static Task ViewManifestButtonConfiguredAndFitsAtZoomAndMinimumSize()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var screen = Screen.PrimaryScreen?.WorkingArea ?? Rectangle.Empty;
            foreach (string theme in new[] { "Light", "Dark" })
            {
                foreach (int zoom in new[] { 80, 90, 100, 125, 150 })
                {
                    int minWidth = (int)Math.Ceiling(920 * zoom / 100.0);
                    int minHeight = (int)Math.Ceiling(720 * zoom / 100.0);
                    if (zoom > 90 && (screen.Width < minWidth || screen.Height < minHeight)) continue;
                    using var temp = new TempDirectory();
                    var config = BackupConfig.Defaults(temp.Path);
                    config.Theme = theme;
                    config.ZoomPercent = zoom;
                    using var form = new MainForm(config, new BackupService(), temp.Path,
                        null, new Version(1, 0, 0, 0), _ => true, () => theme == "Dark");
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;

                    var viewManifest = Field<ThemeButton>("viewManifest");
                    Assert.Equal("View manifest", viewManifest.Text);
                    Assert.Equal("View manifest for selected backup", viewManifest.AccessibleName);
                    Assert.True(viewManifest.Tag as string is not "primary");
                    var tips = Field<ToolTip>("tips");
                    Assert.Equal("Open manifest/mods.html from the selected backup in your browser",
                        tips.GetToolTip(viewManifest));

                    var verify = Field<ThemeButton>("verifyBackup");
                    var openReport = Field<ThemeButton>("openReport");
                    var decrypt = Field<ThemeButton>("decryptBackup");
                    var reveal = Field<ThemeButton>("revealBackup");
                    var delete = Field<ThemeButton>("deleteBackup");
                    var cleanup = Field<ThemeButton>("cleanUpBackups");
                    var toolbar = viewManifest.Parent as TableLayoutPanel
                        ?? throw new Exception("viewManifest toolbar missing");
                    Assert.True(ReferenceEquals(toolbar, openReport.Parent));
                    Assert.True(ReferenceEquals(toolbar.GetControlFromPosition(2, 0), viewManifest));
                    Assert.True(verify.TabIndex < openReport.TabIndex &&
                        openReport.TabIndex < viewManifest.TabIndex &&
                        viewManifest.TabIndex < decrypt.TabIndex);

                    form.ShowRecentBackups();
                    form.Size = form.MinimumSize;
                    _ = form.Handle;
                    typeof(MainForm).GetMethod("UpdateResponsiveLayout", flags)!.Invoke(form, null);
                    form.PerformLayout();
                    Application.DoEvents();
                    foreach (var button in new[] { verify, openReport, viewManifest, decrypt, reveal, delete, cleanup })
                    {
                        int text = TextRenderer.MeasureText(button.Text, button.Font).Width;
                        int pad = UiDrawing.Scale(button, 8);
                        Check(button.ClientSize.Width >= text + pad,
                            $"theme {theme} zoom {zoom} {button.Text} width {button.ClientSize.Width} needs {text + pad}");
                        Check(button.ClientSize.Height > 0,
                            $"theme {theme} zoom {zoom} {button.Text} has no height");
                        Check(button.Right <= toolbar.Width,
                            $"theme {theme} zoom {zoom} {button.Text} right {button.Right} > toolbar {toolbar.Width}");
                    }
                }
            }
            return Task.CompletedTask;
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    public static Task ViewManifestEnablementFollowsSelectionAndBusyState()
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_120000.zip");
        File.WriteAllText(zip, "x");
        var config = BackupConfig.Defaults(temp.Path);
        config.OutputDir = temp.Path;
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
        void SetField(string name, object? value) => typeof(MainForm).GetField(name, flags)!.SetValue(form, value);
        var update = typeof(MainForm).GetMethod("UpdateHistoryActions", flags)!;
        var refresh = typeof(MainForm).GetMethod("RefreshUpdateActions", flags)!;

        var viewManifest = Field<ThemeButton>("viewManifest");
        var openReport = Field<ThemeButton>("openReport");
        var refreshBackups = Field<ThemeButton>("refreshBackups");
        var verify = Field<ThemeButton>("verifyBackup");
        var decrypt = Field<ThemeButton>("decryptBackup");
        var reveal = Field<ThemeButton>("revealBackup");
        var delete = Field<ThemeButton>("deleteBackup");
        var cleanup = Field<ThemeButton>("cleanUpBackups");
        var run = Field<ThemeButton>("run");
        var compare = Field<ThemeButton>("compareRestore");
        var list = Field<BackupHistoryList>("backupList");

        Assert.True(!viewManifest.Enabled);
        list.SetRows([new BackupHistoryListRow(Entry(zip), null)], "empty");
        update.Invoke(form, null);
        Assert.True(viewManifest.Enabled);

        SetField("active", Task.FromResult(new BackupResult("Success", 0, zip, null, "ok", 0, 0, 0)));
        refresh.Invoke(form, null);
        Assert.True(!viewManifest.Enabled);
        SetField("active", null);
        refresh.Invoke(form, null);
        Assert.True(viewManifest.Enabled);

        SetField("installFlow", true);
        refresh.Invoke(form, null);
        Assert.True(!viewManifest.Enabled);
        SetField("installFlow", false);
        refresh.Invoke(form, null);
        Assert.True(viewManifest.Enabled);

        SetField("closing", true);
        update.Invoke(form, null);
        Assert.True(!viewManifest.Enabled);
        SetField("closing", false);
        update.Invoke(form, null);
        Assert.True(viewManifest.Enabled);

        SetField("manifestBusy", true);
        refresh.Invoke(form, null);
        foreach (var action in new[] { viewManifest, openReport, refreshBackups, verify, decrypt, reveal, delete, cleanup, run, compare })
            Assert.True(!action.Enabled);
        SetField("manifestBusy", false);
        refresh.Invoke(form, null);
        Assert.True(viewManifest.Enabled);
        Assert.True(run.Enabled && compare.Enabled);
        return Task.CompletedTask;
    }
}
