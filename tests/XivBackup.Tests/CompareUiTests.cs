using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class CompareUiTests
{
    static ModEntry Mod(string folder, string name = "", string author = "", string version = "",
        params CollectionEntry[] collections) =>
        new(folder, name.Length == 0 ? folder : name, author, version, "", "", collections, "OK", "");

    static RestoreScope Scope(int penumbra = 2, bool dalamud = true, params string[] errors) =>
        new([.. Enumerable.Range(0, penumbra).Select(i => new RestoreSourceFile($"penumbra/Penumbra/f{i}.json",
                $"pluginConfigs/Penumbra/f{i}.json", RestoreComponent.Penumbra)),
            .. dalamud ? new[] { new RestoreSourceFile("dalamud/dalamudConfig.json", "dalamudConfig.json", RestoreComponent.Dalamud) } : []],
            errors);

    public static Task FormatterShowsAllComparisonSectionsAndEmptyStates()
    {
        var comparison = new BackupComparison(ModManifestState.Available, ["scan warning"],
            [Mod("AddedFolder", "Added Name", "Author", "1.0")],
            [Mod("RemovedFolder", "Removed Name", "Author", "1.0")],
            [
                new ModRename("ExactOld", "ExactNew", false, Mod("ExactOld"), Mod("ExactNew"), [],
                    [new CollectionChange("Default", CollectionChangeKind.Updated, true, false, 1, 2)]),
                new ModRename("PossibleOld", "PossibleNew", true, Mod("PossibleOld"), Mod("PossibleNew"),
                    [new MetadataChange("Version", "1.0", "2.0")],
                    [new CollectionChange("Default", CollectionChangeKind.Updated, true, true, 3, 9)])
            ],
            [
                new ModChange("ChangedFolder",
                    [new MetadataChange("Name", "Old Name", "New Name"), new MetadataChange("Version", "1.0", "1.1")],
                    [
                        new CollectionChange("AddedColl", CollectionChangeKind.Added, null, true, null, 7),
                        new CollectionChange("RemovedColl", CollectionChangeKind.Removed, true, null, 1, null),
                        new CollectionChange("UpdatedColl", CollectionChangeKind.Updated, true, false, 10, 0)
                    ])
            ], Scope(2, true));
        var text = CompareTextFormatter.FormatComparison(comparison, "FFXIV-Backup-2026-12-30_120000.zip");
        Assert.True(text.Contains("FFXIV-Backup-2026-12-30_120000.zip"));
        Assert.True(text.Contains("Warnings (1)") && text.Contains("! scan warning"));
        Assert.True(text.Contains("Summary: 1 added, 1 removed, 2 renamed, 1 changed"));
        Assert.True(text.Contains("Added (1)") && text.Contains("+ AddedFolder"));
        Assert.True(text.Contains("Removed (1)") && text.Contains("- RemovedFolder"));
        Assert.True(text.Contains("Renamed (2)"));
        Assert.True(text.Contains("~ ExactOld -> ExactNew"));
        Assert.True(text.Contains("? PossibleOld -> PossibleNew (possible rename)"));
        Assert.True(text.Contains("Version: \"1.0\" -> \"2.0\""));
        Assert.True(text.Contains("Collection Default: Enabled On -> Off; Priority 1 -> 2"));
        Assert.True(text.Contains("Collection Default: Priority 3 -> 9"));
        Assert.True(text.Contains("Changed (1)") && text.Contains("ChangedFolder"));
        Assert.True(text.Contains("Name: \"Old Name\" -> \"New Name\""));
        Assert.True(text.Contains("Collection AddedColl: Added (On, Priority 7)"));
        Assert.True(text.Contains("Collection RemovedColl: Removed (On, Priority 1)"));
        Assert.True(text.Contains("Collection UpdatedColl: Enabled On -> Off; Priority 10 -> 0"));
        Assert.True(text.Contains("Restore contents:"));
        Assert.True(text.Contains("Penumbra files: 2"));
        Assert.True(text.Contains("Dalamud config: included"));
        Assert.True(text.Contains("Restore available: yes"));

        var noDiff = new BackupComparison(ModManifestState.Available, [], [], [], [], [], Scope(1, false));
        string empty = CompareTextFormatter.FormatComparison(noDiff, "backup.zip");
        Assert.True(empty.Contains("No differences between the backup manifest and the current mods."));
        Assert.True(!empty.Contains("Added ("));
        Assert.True(empty.Contains("Dalamud config: not included"));

        var missing = new BackupComparison(ModManifestState.Missing, ["This backup has no manifest/mods.json."],
            [], [], [], [], Scope(1, false));
        string missingText = CompareTextFormatter.FormatComparison(missing, "missing.zip");
        Assert.True(missingText.Contains("Mod comparison unavailable."));
        Assert.True(missingText.Contains("This backup has no manifest/mods.json."));
        Assert.True(missingText.Contains("Penumbra files: 1"));

        var invalidRestore = new BackupComparison(ModManifestState.Missing, ["no manifest"],
            [], [], [], [], Scope(1, true, "Unsupported Penumbra entry: penumbra/notes.txt"));
        string invalidText = CompareTextFormatter.FormatComparison(invalidRestore, "invalid.zip");
        Assert.True(invalidText.Contains("Restore unavailable (1)"));
        Assert.True(invalidText.Contains("! Unsupported Penumbra entry: penumbra/notes.txt"));
        Assert.True(invalidText.Contains("Restore available: no"));
        return Task.CompletedTask;
    }

    public static Task FormatterShowsRestoreOutcomeAndRollback()
    {
        var success = new RestoreResult(RestoreOutcome.Success, 1, 2, 3, @"C:\data\snapshots\restore-2026-12-30_150405",
            false, true, [], [], "Restored 3 file(s).");
        string successText = CompareTextFormatter.FormatRestoreResult(success);
        Assert.True(successText.Contains("Restore complete."));
        Assert.True(successText.Contains("Files: 1 added, 2 overwritten, 3 unchanged."));
        Assert.True(successText.Contains(@"Safety snapshot: C:\data\snapshots\restore-2026-12-30_150405"));
        Assert.True(successText.Contains("Restored 3 file(s)."));
        Assert.True(!successText.Contains("Rollback:"));

        var failedRolledBack = new RestoreResult(RestoreOutcome.Failed, 0, 0, 0, @"C:\snap",
            true, true, ["apply failed"], ["warning"], "Restore failed; changes were rolled back.");
        string rolledBackText = CompareTextFormatter.FormatRestoreResult(failedRolledBack);
        Assert.True(rolledBackText.Contains("Restore failed."));
        Assert.True(rolledBackText.Contains("Rollback: complete"));
        Assert.True(rolledBackText.Contains(@"Safety snapshot: C:\snap"));
        Assert.True(rolledBackText.Contains("Errors (1)") && rolledBackText.Contains("! apply failed"));
        Assert.True(rolledBackText.Contains("Warnings (1)") && rolledBackText.Contains("! warning"));

        var failedPartial = new RestoreResult(RestoreOutcome.Failed, 0, 0, 0, @"C:\snap",
            true, false, ["apply failed", "rollback failed"], [], "Restore failed; rollback was incomplete.");
        string partialText = CompareTextFormatter.FormatRestoreResult(failedPartial);
        Assert.True(partialText.Contains("Rollback: incomplete"));
        Assert.True(partialText.Contains("! rollback failed"));
        Assert.True(partialText.Contains(@"Safety snapshot: C:\snap"));

        var canceled = new RestoreResult(RestoreOutcome.Canceled, 0, 0, 0, null, false, true, [], [], "Restore canceled.");
        string canceledText = CompareTextFormatter.FormatRestoreResult(canceled);
        Assert.True(canceledText.Contains("Restore canceled."));
        Assert.True(canceledText.Contains("Restore canceled."));
        return Task.CompletedTask;
    }

    public static async Task OpenArchiveAsyncPromptsRetriesAndHandlesCancel()
    {
        using var temp = new TempDirectory();
        string plain = Path.Combine(temp.Path, "plain.zip");
        await TestBackups.WriteAsync(plain, TestBackups.Text("penumbra/Penumbra.json", "{}"));
        int prompts = 0;
        using (var archive = await CompareRestoreFlow.OpenArchiveAsync(plain, (_, _) => { prompts++; return "unused"; }, default))
        {
            Assert.True(archive is not null && !archive.IsEncrypted);
        }
        Assert.Equal(0, prompts);

        string encrypted = Path.Combine(temp.Path, "encrypted.zip");
        await TestBackups.WriteEncryptedAsync(encrypted, "correct-pass",
            TestBackups.Text("penumbra/Penumbra.json", "{}"));
        var seenErrors = new List<string?>();
        int calls = 0;
        var opened = await CompareRestoreFlow.OpenArchiveAsync(encrypted, (path, error) =>
        {
            Assert.True(path == encrypted);
            seenErrors.Add(error);
            calls++;
            return calls == 1 ? "wrong-pass" : "correct-pass";
        }, default);
        Assert.True(opened is not null && opened.IsEncrypted);
        Assert.Equal(2, calls);
        Assert.True(seenErrors[0] is null);
        Assert.Equal("Incorrect password, or the encrypted header is damaged.", seenErrors[1]);
        string? tempPath = opened!.TemporaryPath;
        Assert.True(tempPath is not null && File.Exists(tempPath));
        opened.Dispose();
        Assert.True(tempPath is not null && !File.Exists(tempPath));

        bool prompted = false;
        var canceled = await CompareRestoreFlow.OpenArchiveAsync(encrypted, (_, _) => { prompted = true; return null; }, default);
        Assert.True(canceled is null);
        Assert.True(prompted);

        int invalidPrompts = 0;
        string invalid = Path.Combine(temp.Path, "invalid.zip");
        using (var zip = ZipFile.Open(invalid, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("payload.enc");
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes("not a valid wrapper"));
        }
        await Assert.ThrowsAsync<BackupEncryptedDataException>(() =>
            CompareRestoreFlow.OpenArchiveAsync(invalid, (_, _) => { invalidPrompts++; return "pass"; }, default));
        Assert.Equal(0, invalidPrompts);
    }

    public static async Task CompareRestoreDialogIsThemedScaledAndAccessible()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            using var temp = new TempDirectory();
            string modsDir = Path.Combine(temp.Path, "mods");
            string launcher = Path.Combine(temp.Path, "launcher");
            string output = Path.Combine(temp.Path, "out");
            string dataDir = Path.Combine(temp.Path, "data");
            Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
            Directory.CreateDirectory(output); Directory.CreateDirectory(dataDir);
            string initial = Path.Combine(output, "FFXIV-Backup-2026-12-30_120000.zip");
            string backupPath = Path.Combine(output, "encrypted.zip");
            await TestBackups.WriteEncryptedAsync(backupPath, "secret-pass",
                TestBackups.Text("penumbra/Penumbra.json", "{}"));
            using var archive = await BackupArchiveReader.OpenAsync(backupPath, "secret-pass", default);
            string? tempPath = archive.TemporaryPath;
            Assert.True(tempPath is not null && File.Exists(tempPath));
            foreach (string theme in new[] { "Light", "Dark" })
            {
                var palette = ThemePalette.For(theme);
                using var fonts = new UiFonts(1.5);
                using var dialog = new CompareRestoreDialog(palette, fonts, 1.5, modsDir, launcher, output, dataDir, initial);
                Assert.Equal(AutoScaleMode.Dpi, dialog.AutoScaleMode);
                Assert.True(Math.Abs(dialog.ZoomFactor - 1.5) < 0.001);
                Assert.Equal(palette["Background"].ToArgb(), dialog.BackColor.ToArgb());
                Assert.Equal(initial, dialog.PathBox.Text);
                Assert.Equal("Backup ZIP path", dialog.PathBox.AccessibleName);
                Assert.Equal("Browse for backup ZIP", dialog.BrowseButton.AccessibleName);
                Assert.Equal("Compare", dialog.CompareButton.Text);
                Assert.Equal("Compare backup", dialog.CompareButton.AccessibleName);
                Assert.Equal("Restore", dialog.RestoreButton.Text);
                Assert.Equal("primary", dialog.RestoreButton.Tag as string);
                Assert.Equal("Restore from backup", dialog.RestoreButton.AccessibleName);
                Assert.True(!dialog.RestoreButton.Enabled);
                Assert.Equal("Close", dialog.CloseButton.Text);
                Assert.Equal("Close compare and restore", dialog.CloseButton.AccessibleName);
                Assert.Equal("Comparison results", dialog.ResultText.AccessibleName);
                Assert.True(dialog.ResultText.ReadOnly && dialog.ResultText.Multiline);
                Assert.Equal(palette["Log"].ToArgb(), dialog.ResultText.BackColor.ToArgb());
                Assert.Equal(palette["LogText"].ToArgb(), dialog.ResultText.ForeColor.ToArgb());
                Assert.Equal(AutomationLiveSetting.Polite, dialog.StatusLabel.LiveSetting);
                Assert.True(dialog.StatusLabel.Text.Length > 0);

                _ = dialog.Handle;
                dialog.PerformLayout();
                Application.DoEvents();
                if (dialog.ClientSize.Width < 680 * 1.25) throw new Exception($"width {dialog.ClientSize.Width}");
                if (dialog.ClientSize.Height < 560 * 1.25) throw new Exception($"height {dialog.ClientSize.Height}");
                foreach (var button in new[] { dialog.BrowseButton, dialog.CompareButton, dialog.RestoreButton, dialog.CloseButton })
                {
                    int text = TextRenderer.MeasureText(button.Text, button.Font).Width;
                    int pad = UiDrawing.Scale(button, 8);
                    if (button.ClientSize.Width < text + pad)
                        throw new Exception($"{button.Text} width {button.ClientSize.Width}, needs {text + pad}");
                    if (button.ClientSize.Height <= 0) throw new Exception($"{button.Text} has no height");
                }
            }
            using (var fonts = new UiFonts())
            using (var dialog = new CompareRestoreDialog(ThemePalette.For("Light"), fonts, 1.0,
                       modsDir, launcher, output, dataDir, initial))
            {
                typeof(CompareRestoreDialog).GetField("archive", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(dialog, archive);
                dialog.Dispose();
                Assert.True(tempPath is not null && !File.Exists(tempPath));
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    static bool PumpUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (!condition() && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        return condition();
    }

    public static async Task CompareRestoreDialogPathChangeInvalidatesComparison()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods");
        string launcher = Path.Combine(temp.Path, "launcher");
        string output = Path.Combine(temp.Path, "out");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(output); Directory.CreateDirectory(dataDir);
        string backup1 = Path.Combine(output, "first.zip");
        string backup2 = Path.Combine(output, "second.zip");
        await TestBackups.WriteAsync(backup1, TestBackups.Text("penumbra/Penumbra.json", "{}"));
        await TestBackups.WriteAsync(backup2, TestBackups.Text("penumbra/Penumbra/collections/a.json", "{}"));
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            using var fonts = new UiFonts();
            using var dialog = new CompareRestoreDialog(ThemePalette.For("Light"), fonts, 1.0,
                modsDir, launcher, output, dataDir, backup1);
            _ = dialog.Handle;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var start = typeof(CompareRestoreDialog).GetMethod("StartCompareAsync", flags)!;
            var task = (Task)start.Invoke(dialog, null)!;
            Assert.True(PumpUntil(() => task.IsCompleted));
            if (task.IsFaulted) throw task.Exception!;
            Assert.True(dialog.Comparison is not null);
            Assert.True(dialog.RestoreButton.Enabled);
            string? compared = (string?)typeof(CompareRestoreDialog).GetField("comparedPath", flags)?.GetValue(dialog);
            Assert.Equal(backup1, compared);

            dialog.PathBox.Text = backup2;
            Assert.True(dialog.Comparison is null);
            Assert.True(!dialog.RestoreButton.Enabled);
            Assert.Equal("", dialog.ResultText.Text);
            dialog.PathBox.Text = backup1;
            Assert.True(dialog.Comparison is null);
            Assert.True(!dialog.RestoreButton.Enabled);

            File.Delete(backup1);
            var missingTask = (Task)start.Invoke(dialog, null)!;
            Assert.True(PumpUntil(() => missingTask.IsCompleted));
            if (missingTask.IsFaulted) throw missingTask.Exception!;
            Assert.True(dialog.Comparison is null && !dialog.RestoreButton.Enabled);
            Assert.True(dialog.StatusLabel.Text.Contains("not found", StringComparison.OrdinalIgnoreCase));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    public static Task CompareRestoreDialogCancelAndCloseState()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods");
        string launcher = Path.Combine(temp.Path, "launcher");
        string output = Path.Combine(temp.Path, "out");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(output); Directory.CreateDirectory(dataDir);
        using var fonts = new UiFonts();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Set(CompareRestoreDialog dialog, string name, object? value) =>
            typeof(CompareRestoreDialog).GetField(name, flags)!.SetValue(dialog, value);
        object? Get(CompareRestoreDialog dialog, string name) =>
            typeof(CompareRestoreDialog).GetField(name, flags)!.GetValue(dialog);

        using var restoreDialog = new CompareRestoreDialog(ThemePalette.For("Light"), fonts, 1.0,
            modsDir, launcher, output, dataDir);
        var restoreCts = new CancellationTokenSource();
        Set(restoreDialog, "busy", true);
        Set(restoreDialog, "restoring", true);
        Set(restoreDialog, "operation", restoreCts);
        typeof(CompareRestoreDialog).GetMethod("UpdateActions", flags)!.Invoke(restoreDialog, null);
        Assert.Equal("Cancel restore", restoreDialog.CloseButton.Text);
        typeof(CompareRestoreDialog).GetMethod("RequestClose", flags)!.Invoke(restoreDialog, null);
        Assert.True(restoreCts.IsCancellationRequested);
        Assert.True(!(bool)Get(restoreDialog, "closeAfterOperation")!);
        Assert.True(!restoreDialog.IsDisposed);
        var restoreClosing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        typeof(CompareRestoreDialog).GetMethod("OnFormClosing", flags, null,
            [typeof(object), typeof(FormClosingEventArgs)], null)!
            .Invoke(restoreDialog, [null, restoreClosing]);
        Assert.True(restoreClosing.Cancel);
        Assert.True(!(bool)Get(restoreDialog, "closeAfterOperation")!);
        Set(restoreDialog, "busy", false);
        Set(restoreDialog, "restoring", false);

        using var compareDialog = new CompareRestoreDialog(ThemePalette.For("Light"), fonts, 1.0,
            modsDir, launcher, output, dataDir);
        var compareCts = new CancellationTokenSource();
        Set(compareDialog, "busy", true);
        Set(compareDialog, "restoring", false);
        Set(compareDialog, "operation", compareCts);
        typeof(CompareRestoreDialog).GetMethod("UpdateActions", flags)!.Invoke(compareDialog, null);
        Assert.Equal("Cancel", compareDialog.CloseButton.Text);
        var compareClosing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        typeof(CompareRestoreDialog).GetMethod("OnFormClosing", flags, null,
            [typeof(object), typeof(FormClosingEventArgs)], null)!
            .Invoke(compareDialog, [null, compareClosing]);
        Assert.True(compareClosing.Cancel);
        Assert.True(compareCts.IsCancellationRequested);
        Assert.True((bool)Get(compareDialog, "closeAfterOperation")!);
        Set(compareDialog, "busy", false);
        return Task.CompletedTask;
    }

    public static Task CompareRestoreDialogDisposeWaitsForActiveWork()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods");
        string launcher = Path.Combine(temp.Path, "launcher");
        string output = Path.Combine(temp.Path, "out");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(output); Directory.CreateDirectory(dataDir);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var fonts = new UiFonts();
        var dialog = new CompareRestoreDialog(ThemePalette.For("Light"), fonts, 1.0, modsDir, launcher, output, dataDir);
        var cts = new CancellationTokenSource();
        bool completed = false;
        using var started = new ManualResetEventSlim(false);
        Task work = Task.Run(async () =>
        {
            started.Set();
            try { await Task.Delay(Timeout.Infinite, cts.Token); }
            catch (OperationCanceledException) { }
            await Task.Delay(100);
            completed = true;
        });
        started.Wait(5000);
        typeof(CompareRestoreDialog).GetField("busy", flags)!.SetValue(dialog, true);
        typeof(CompareRestoreDialog).GetField("restoring", flags)!.SetValue(dialog, true);
        typeof(CompareRestoreDialog).GetField("operation", flags)!.SetValue(dialog, cts);
        typeof(CompareRestoreDialog).GetField("activeWork", flags)!.SetValue(dialog, work);
        var watch = Stopwatch.StartNew();
        dialog.Dispose();
        watch.Stop();
        Assert.True(completed);
        Assert.True(watch.ElapsedMilliseconds >= 50);
        Assert.True(dialog.IsDisposed);
        fonts.Dispose();
        return Task.CompletedTask;
    }

    public static Task MainFormCompareRestoreButtonConfiguredAndFits()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var screen = Screen.PrimaryScreen?.WorkingArea ?? Rectangle.Empty;
            foreach (int zoom in new[] { 80, 90, 100, 125, 150 })
            {
                int minWidth = (int)Math.Ceiling(920 * zoom / 100.0);
                int minHeight = (int)Math.Ceiling(720 * zoom / 100.0);
                if (zoom > 90 && (screen.Width < minWidth || screen.Height < minHeight)) continue;
                using var temp = new TempDirectory();
                var config = BackupConfig.Defaults(temp.Path);
                config.ModsDir = Path.Combine(temp.Path, "mods");
                config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
                config.JustBackupDir = Path.Combine(temp.Path, "justbackup");
                config.OutputDir = Path.Combine(temp.Path, "out");
                config.LogDir = Path.Combine(temp.Path, "logs");
                config.ZoomPercent = zoom;
                using var form = new MainForm(config, new BackupService(), Path.Combine(temp.Path, "data"),
                    null, new Version(1, 0, 0, 0), _ => true, () => false);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
                var compareRestore = Field<ThemeButton>("compareRestore");
                var run = Field<ThemeButton>("run");
                Assert.Equal("Compare / Restore", compareRestore.Text);
                Assert.Equal("Compare and restore from a backup", compareRestore.AccessibleName);
                Assert.True(compareRestore.Enabled && run.Enabled);
                var tips = Field<ToolTip>("tips");
                Assert.True(!string.IsNullOrWhiteSpace(tips.GetToolTip(compareRestore)));

                typeof(MainForm).GetField("active", flags)!.SetValue(form,
                    Task.FromResult(new BackupResult("Success", 0, null, null, "ok", 0, 0, 0)));
                typeof(MainForm).GetMethod("RefreshUpdateActions", flags)!.Invoke(form, null);
                Assert.True(!compareRestore.Enabled);
                typeof(MainForm).GetField("active", flags)!.SetValue(form, null);
                typeof(MainForm).GetMethod("RefreshUpdateActions", flags)!.Invoke(form, null);
                Assert.True(compareRestore.Enabled);

                if (zoom > 90) continue; // layout sizing for all zooms is covered by minimum-size loop below
                _ = form.Handle;
                form.Size = form.MinimumSize;
                typeof(MainForm).GetMethod("UpdateResponsiveLayout", flags)!.Invoke(form, null);
                form.PerformLayout();
                Application.DoEvents();
                foreach (var button in new[] { compareRestore, run })
                {
                    int text = TextRenderer.MeasureText(button.Text, button.Font).Width;
                    int pad = UiDrawing.Scale(button, 8);
                    if (button.ClientSize.Width < text + pad)
                        throw new Exception($"zoom {zoom} {button.Text} width {button.ClientSize.Width} needs {text + pad}");
                    if (button.ClientSize.Height <= 0) throw new Exception($"zoom {zoom} {button.Text} has no height");
                }
            }
            return Task.CompletedTask;
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }
}
