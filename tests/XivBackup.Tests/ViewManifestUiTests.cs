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

    static T Field<T>(MainForm form, string name) =>
        (T)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

    static void SetField(MainForm form, string name, object? value) =>
        typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, value);

    static void RunSync(Func<Task> action) => Task.Run(action).GetAwaiter().GetResult();

    static MainForm CreateForm(TempDirectory temp)
    {
        var config = BackupConfig.Defaults(temp.Path);
        config.OutputDir = temp.Path;
        return new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
    }

    static void SelectRow(MainForm form, string zipPath, bool encrypted = false)
    {
        var list = Field<BackupHistoryList>(form, "backupList");
        list.SetRows([new BackupHistoryListRow(Entry(zipPath, encrypted), null)], "empty");
        typeof(MainForm).GetMethod("UpdateHistoryActions", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(form, null);
    }

    static bool ConflictActionsDisabled(MainForm form)
    {
        foreach (string name in new[]
        {
            "viewManifest", "openReport", "refreshBackups", "verifyBackup", "decryptBackup",
            "revealBackup", "deleteBackup", "cleanUpBackups", "run", "compareRestore"
        })
            if (Field<ThemeButton>(form, name).Enabled) return false;
        return true;
    }

    static bool PumpUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (!condition() && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        return condition();
    }

    static bool Complete(Task<bool> task, int timeoutMs = 10000)
    {
        if (!PumpUntil(() => task.IsCompleted, timeoutMs))
            throw new Exception("Timed out waiting for manifest flow");
        if (task.IsFaulted) throw task.Exception!;
        return task.Result;
    }

    static T WithUiContext<T>(Func<T> action)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try { return action(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    static bool RunFlow(Func<Task<bool>> start) => WithUiContext(() => Complete(start()));

    static void CleanupManifest(string zipPath)
    {
        try
        {
            string? directory = Path.GetDirectoryName(BackupArchiveExtractor.ManifestTempPath(zipPath));
            if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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

    public static Task SelectedBackupWithoutManifestShowsMessageAndDoesNotOpen()
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130000.zip");
        RunSync(() => TestBackups.WriteAsync(zip, TestBackups.Text("RESTORE.md", "restore")));
        using var form = CreateForm(temp);
        SelectRow(form, zip);
        string? opened = null, errorTitle = null, errorMessage = null;
        bool result = RunFlow(() => form.StartSelectedManifestAsync(
            openPath: path => opened = path,
            showError: (title, message) => { errorTitle = title; errorMessage = message; }));
        Assert.True(!result);
        Assert.True(opened is null);
        Assert.Equal("Cannot view manifest", errorTitle);
        Assert.Equal(BackupArchiveExtractor.MissingManifestMessage, errorMessage);
        Assert.Equal(BackupArchiveExtractor.MissingManifestMessage, Field<Label>(form, "status").Text);
        Assert.Equal("Failed", Field<string>(form, "statusKind"));
        Assert.True(!File.Exists(BackupArchiveExtractor.ManifestTempPath(zip)));
        Assert.True(!Field<bool>(form, "manifestBusy"));
        Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
        return Task.CompletedTask;
    }

    public static Task EncryptedManifestPromptsRetriesWrongPasswordAndOpensHtml()
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130001.zip");
        RunSync(() => TestBackups.WriteEncryptedAsync(zip, "correct-pass",
            TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>encrypted</html>")));
        using var form = CreateForm(temp);
        SelectRow(form, zip, encrypted: true);
        var errors = new List<string?>();
        string? opened = null, errorTitle = null, errorMessage = null;
        bool busyChecked = false;
        try
        {
            bool result = RunFlow(() => form.StartSelectedManifestAsync(
                promptPassword: (title, message, accept, error) =>
                {
                    Assert.Equal("View encrypted manifest", title);
                    Assert.True(message.Contains("FFXIV-Backup-2026-12-30_130001.zip", StringComparison.Ordinal));
                    Assert.Equal("View manifest", accept);
                    errors.Add(error);
                    if (errors.Count == 1)
                    {
                        busyChecked = ConflictActionsDisabled(form);
                        return "wrong-pass";
                    }
                    return "correct-pass";
                },
                openPath: path => opened = path,
                showError: (title, message) => { errorTitle = title; errorMessage = message; }));

            Assert.True(result);
            Assert.True(busyChecked);
            Assert.Equal(2, errors.Count);
            Assert.True(errors[0] is null);
            Assert.Equal(BackupPasswordException.DefaultMessage, errors[1]);
            Assert.Equal(BackupArchiveExtractor.ManifestTempPath(zip), opened);
            Assert.True(opened is not null && File.ReadAllText(opened).Contains("<html>encrypted</html>", StringComparison.Ordinal));
            Assert.True(opened is not null && !Directory.EnumerateFiles(Path.GetDirectoryName(opened)!, "*.tmp").Any());
            Assert.True(errorTitle is null && errorMessage is null);
            string statusText = Field<Label>(form, "status").Text;
            string logText = Field<TextBox>(form, "log").Text;
            Assert.True(!statusText.Contains("wrong-pass", StringComparison.Ordinal) &&
                !statusText.Contains("correct-pass", StringComparison.Ordinal));
            Assert.True(!logText.Contains("wrong-pass", StringComparison.Ordinal) &&
                !logText.Contains("correct-pass", StringComparison.Ordinal));
            Assert.True(!Field<bool>(form, "manifestBusy"));
            Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
        }
        finally { CleanupManifest(zip); }
        return Task.CompletedTask;
    }

    public static Task EncryptedManifestPromptCancelAndModeSwitchSuppressOpen()
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130002.zip");
        RunSync(() => TestBackups.WriteEncryptedAsync(zip, "correct-pass",
            TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>encrypted</html>")));
        try
        {
            using (var form = CreateForm(temp))
            {
                SelectRow(form, zip, encrypted: true);
                int prompts = 0;
                string? opened = null, errorTitle = null, errorMessage = null;
                bool result = RunFlow(() => form.StartSelectedManifestAsync(
                    promptPassword: (_, _, _, _) => { prompts++; return null; },
                    openPath: path => opened = path,
                    showError: (title, message) => { errorTitle = title; errorMessage = message; }));
                Assert.True(!result);
                Assert.Equal(1, prompts);
                Assert.True(opened is null && errorTitle is null && errorMessage is null);
                Assert.True(!File.Exists(BackupArchiveExtractor.ManifestTempPath(zip)));
                Assert.True(!Field<bool>(form, "manifestBusy"));
                Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
            }

            using (var form = CreateForm(temp))
            {
                SelectRow(form, zip, encrypted: true);
                int prompts = 0;
                string? opened = null, errorTitle = null, errorMessage = null;
                bool result = RunFlow(() => form.StartSelectedManifestAsync(
                    promptPassword: (_, _, _, _) =>
                    {
                        prompts++;
                        form.ShowActivityLog();
                        return "correct-pass";
                    },
                    openPath: path => opened = path,
                    showError: (title, message) => { errorTitle = title; errorMessage = message; }));
                Assert.True(!result);
                Assert.Equal(1, prompts);
                Assert.True(opened is null && errorTitle is null && errorMessage is null);
                Assert.True(!File.Exists(BackupArchiveExtractor.ManifestTempPath(zip)));
                Assert.True(!Field<bool>(form, "manifestBusy"));
                Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
            }
        }
        finally { CleanupManifest(zip); }
        return Task.CompletedTask;
    }

    public static Task MissingOrCorruptManifestBackupShowsFriendlyError()
    {
        using var temp = new TempDirectory();
        string missing = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130003.zip");
        using (var form = CreateForm(temp))
        {
            SelectRow(form, missing);
            string? opened = null, errorTitle = null, errorMessage = null;
            bool result = RunFlow(() => form.StartSelectedManifestAsync(
                openPath: path => opened = path,
                showError: (title, message) => { errorTitle = title; errorMessage = message; }));
            Assert.True(!result);
            Assert.True(opened is null);
            Assert.Equal("Cannot view manifest", errorTitle);
            Assert.Equal("The backup file no longer exists.", errorMessage);
            Assert.Equal("Failed", Field<string>(form, "statusKind"));
            Assert.True(!Field<bool>(form, "manifestBusy"));
            Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
        }

        string bad = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130004.zip");
        File.WriteAllText(bad, "not a zip");
        using (var form = CreateForm(temp))
        {
            SelectRow(form, bad);
            string? opened = null, errorTitle = null, errorMessage = null;
            bool result = RunFlow(() => form.StartSelectedManifestAsync(
                openPath: path => opened = path,
                showError: (title, message) => { errorTitle = title; errorMessage = message; }));
            Assert.True(!result);
            Assert.True(opened is null);
            Assert.Equal("Cannot view manifest", errorTitle);
            Assert.True(errorMessage is not null && errorMessage.StartsWith("Cannot open archive:", StringComparison.Ordinal));
            Assert.Equal(errorMessage, Field<Label>(form, "status").Text);
            Assert.Equal("Failed", Field<string>(form, "statusKind"));
            Assert.True(!File.Exists(BackupArchiveExtractor.ManifestTempPath(bad)));
            Assert.True(!Field<bool>(form, "manifestBusy"));
            Assert.True(!Field<HistoryOperationSlot>(form, "historySlot").IsActive);
        }
        return Task.CompletedTask;
    }

    public static Task ClosingCancelsInFlightManifestAndWaitsForCleanup()
    {
        using var temp = new TempDirectory();
        string zip = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-30_130005.zip");
        RunSync(() => TestBackups.WriteAsync(zip, TestBackups.Text(BackupFormat.ModsHtmlEntry, "<html>close</html>")));
        using var form = CreateForm(temp);
        SelectRow(form, zip);
        _ = form.Handle;
        var started = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        string? opened = null, errorTitle = null, errorMessage = null;
        Func<string, string?, CancellationToken, Task<string>> extract = async (_, _, token) =>
        {
            started.Set();
            await Task.Run(() => release.Wait(5000));
            token.ThrowIfCancellationRequested();
            return BackupArchiveExtractor.ManifestTempPath(zip);
        };
        WithUiContext(() =>
        {
            var task = form.StartSelectedManifestAsync(
                openPath: path => opened = path,
                showError: (title, message) => { errorTitle = title; errorMessage = message; },
                extract: extract);
            Assert.True(started.Wait(3000));
            Assert.True(Field<Task?>(form, "manifestWork") is not null);
            var args = new FormClosingEventArgs(CloseReason.UserClosing, false);
            typeof(MainForm).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic, null,
                [typeof(object), typeof(FormClosingEventArgs)], null)!.Invoke(form, [form, args]);
            Assert.True(args.Cancel);
            Assert.True(!Field<bool>(form, "allowClose"));
            Assert.True(Field<Task?>(form, "manifestWork") is not null);
            release.Set();
            Assert.True(PumpUntil(() => Field<bool>(form, "allowClose") && task.IsCompleted, 5000));
            Assert.True(!Complete(task));
            return true;
        });
        Assert.True(opened is null && errorTitle is null && errorMessage is null);
        Assert.True(!File.Exists(BackupArchiveExtractor.ManifestTempPath(zip)));
        return Task.CompletedTask;
    }
}
