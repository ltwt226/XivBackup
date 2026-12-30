using System.Globalization;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed partial class MainForm
{
    sealed record CachedVerification(long Length, long LastWriteTimeUtcTicks, BackupVerificationResult Result);

    readonly HistoryOperationSlot historySlot = new();
    readonly Label activityHeading = new() { Text = "Activity log", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
    readonly ThemeButton recentBackupsToggle = new() { Text = "Recent backups", Dock = DockStyle.Fill, Margin = new(4, 8, 4, 8) };
    readonly ThemeButton refreshBackups = new() { Text = "Refresh", Dock = DockStyle.Fill, Margin = new(4, 8, 4, 8), Visible = false };
    readonly BackupHistoryList backupList = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "Recent backups" };
    readonly ThemeButton verifyBackup = new() { Text = "Verify", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton openReport = new() { Text = "Open report", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton revealBackup = new() { Text = "Reveal", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton deleteBackup = new() { Text = "Delete", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton cleanUpBackups = new() { Text = "Clean up now", Dock = DockStyle.Fill, Margin = new(4, 2, 0, 2) };
    readonly TextBox keepLastBackups = new() { TextAlign = HorizontalAlignment.Center };
    readonly TableLayoutPanel historyLayout = Grid(1, 2);
    readonly Dictionary<string, CachedVerification> verificationCache = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<BackupHistoryEntry> historyEntries = [];
    string historyHintText = "";
    bool recentBackupsMode, historyBusy;

    internal bool RecentBackupsMode => recentBackupsMode;
    internal int KeepLastBackups => config.KeepLastBackups;

    void InitializeHistoryPanel(TableLayoutPanel body)
    {
        BindFont(recentBackupsToggle, UiFontRole.BodyStrong);
        BindFont(refreshBackups, UiFontRole.BodyStrong);
        recentBackupsToggle.AccessibleName = "Open recent backups";
        refreshBackups.AccessibleName = "Refresh recent backups";
        tips.SetToolTip(recentBackupsToggle, "Show existing backups in the output folder");
        tips.SetToolTip(refreshBackups, "Rescan the output folder for backups");

        historyLayout.Tag = "surface";
        historyLayout.Dock = DockStyle.Fill;
        historyLayout.Margin = Padding.Empty;
        historyLayout.Padding = new Padding(12, 4, 8, 4);
        historyLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        historyLayout.RowStyles.Add(new(SizeType.Absolute, 32));
        historyLayout.RowStyles.Add(new(SizeType.Percent, 100));

        var toolbar = Grid(9, 1);
        toolbar.Tag = "surface";
        toolbar.Dock = DockStyle.Fill;
        toolbar.Margin = Padding.Empty;
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 66));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 98));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 62));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 62));
        toolbar.ColumnStyles.Add(new(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 62));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 56));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 108));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 104));
        toolbar.RowStyles.Add(new(SizeType.Percent, 100));
        historyLayout.Controls.Add(toolbar, 0, 0);

        BindFont(verifyBackup, UiFontRole.BodyStrong);
        BindFont(openReport, UiFontRole.BodyStrong);
        BindFont(revealBackup, UiFontRole.BodyStrong);
        BindFont(deleteBackup, UiFontRole.BodyStrong);
        BindFont(cleanUpBackups, UiFontRole.BodyStrong);
        verifyBackup.AccessibleName = "Verify selected backup";
        openReport.AccessibleName = "Open report for selected backup";
        revealBackup.AccessibleName = "Reveal selected backup";
        deleteBackup.AccessibleName = "Delete selected backup";
        cleanUpBackups.AccessibleName = "Clean up old backups";
        tips.SetToolTip(verifyBackup, "Check the selected backup against its checksum manifest");
        tips.SetToolTip(openReport, "Open the selected backup's report");
        tips.SetToolTip(revealBackup, "Show the selected backup in Explorer");
        tips.SetToolTip(deleteBackup, "Delete the selected backup");
        tips.SetToolTip(cleanUpBackups, "Delete backups older than the Keep last count");
        toolbar.Controls.Add(verifyBackup, 0, 0);
        toolbar.Controls.Add(openReport, 1, 0);
        toolbar.Controls.Add(revealBackup, 2, 0);
        toolbar.Controls.Add(deleteBackup, 3, 0);

        var keepLabel = new Label { Text = "Keep last", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(8, 0, 2, 0) };
        BindFont(keepLabel, UiFontRole.Caption);
        toolbar.Controls.Add(keepLabel, 5, 0);
        var keepFrame = FieldFrame(keepLastBackups, "Keep last backups, 0 keeps all");
        keepFrame.Margin = new(0, 2, 4, 2);
        toolbar.Controls.Add(keepFrame, 6, 0);
        var backupsLabel = new Label { Text = "backups (0 = all)", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(0, 0, 2, 0) };
        BindFont(backupsLabel, UiFontRole.Caption);
        toolbar.Controls.Add(backupsLabel, 7, 0);
        toolbar.Controls.Add(cleanUpBackups, 8, 0);
        tips.SetToolTip(keepLastBackups, "Keep this many newest backups (0 keeps all). Older backups are removed after a successful backup.");

        BindFont(backupList, UiFontRole.Body);
        historyLayout.Controls.Add(backupList, 0, 1);
        historyLayout.Visible = false;
        body.Controls.Add(historyLayout, 0, 1);

        config.KeepLastBackups = BackupConfig.NormalizeKeepLastBackups(config.KeepLastBackups);
        keepLastBackups.Text = config.KeepLastBackups.ToString(CultureInfo.InvariantCulture);

        verifyBackup.Click += async (_, _) => await VerifySelectedBackupAsync();
        openReport.Click += async (_, _) => await OpenSelectedReportAsync();
        revealBackup.Click += (_, _) => RevealSelectedBackup();
        deleteBackup.Click += (_, _) => DeleteSelectedBackup();
        cleanUpBackups.Click += async (_, _) => await CleanUpNowAsync();
        recentBackupsToggle.Click += (_, _) =>
        {
            if (recentBackupsMode) ShowActivityLog();
            else ShowRecentBackups();
        };
        refreshBackups.Click += (_, _) =>
        {
            if (IsHandleCreated) _ = RefreshHistoryAsync();
        };
        backupList.SelectionChanged += (_, _) => UpdateHistoryActions();
        keepLastBackups.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            CommitRetentionInput();
        };
        keepLastBackups.Leave += (_, _) => CommitRetentionInput();
        output.Leave += (_, _) =>
        {
            if (recentBackupsMode && IsHandleCreated && !closing && !IsDisposed)
                _ = RefreshHistoryAsync();
        };
        UpdateLowerPanelPresentation();
    }

    internal void ShowRecentBackups()
    {
        recentBackupsMode = true;
        SetActivityExpanded(true);
        UpdateLowerPanelPresentation();
        if (IsHandleCreated) _ = RefreshHistoryAsync();
    }

    internal void ShowActivityLog()
    {
        historySlot.Cancel();
        historyBusy = false;
        recentBackupsMode = false;
        UpdateLowerPanelPresentation();
    }

    void UpdateLowerPanelPresentation()
    {
        activityHeading.Text = recentBackupsMode ? "Recent backups" : "Activity log";
        openLog.Visible = !recentBackupsMode;
        refreshBackups.Visible = recentBackupsMode;
        recentBackupsToggle.Text = recentBackupsMode ? "Activity log" : "Recent backups";
        recentBackupsToggle.AccessibleName = recentBackupsMode ? "Back to activity log" : "Open recent backups";
        if (recentBackupsMode)
        {
            logLayout.Visible = false;
            historyLayout.Visible = true;
        }
        else
        {
            historyLayout.Visible = false;
            logLayout.Visible = true;
        }
        UpdateTogglePresentation();
        UpdateActivityHint();
        UpdateHistoryActions();
        UpdateResponsiveLayout();
    }

    void UpdateTogglePresentation()
    {
        if (activityBody is not null) activityBody.Visible = activityExpanded;
        activityHint.Visible = recentBackupsMode || !activityExpanded;
        activityToggle.Text = activityExpanded ? "Hide" : "Show";
        activityToggle.AccessibleName = recentBackupsMode
            ? activityExpanded ? "Hide recent backups" : "Show recent backups"
            : activityExpanded ? "Hide activity log" : "Show activity log";
    }

    internal void SetKeepLastBackups(int value)
    {
        value = BackupConfig.NormalizeKeepLastBackups(value);
        config.KeepLastBackups = value;
        string text = value.ToString(CultureInfo.InvariantCulture);
        if (keepLastBackups.Text != text) keepLastBackups.Text = text;
        SaveRetention();
        UpdateHistoryActions();
    }

    internal void CommitRetentionInput()
    {
        string text = keepLastBackups.Text.Trim();
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= 0)
            SetKeepLastBackups(value);
        else
            keepLastBackups.Text = config.KeepLastBackups.ToString(CultureInfo.InvariantCulture);
    }

    void SaveRetention()
    {
        try
        {
            var saved = ConfigStore.Load(dataDir);
            saved.KeepLastBackups = config.KeepLastBackups;
            ConfigStore.Save(dataDir, saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.AppendText($"[WARN] Cannot save retention: {ex.Message}\r\n");
        }
    }

    async Task RefreshHistoryAsync()
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        historyBusy = false;
        var (epoch, source) = historySlot.Begin();
        var token = source.Token;
        string outputDir = output.Text.Trim();
        historyHintText = "Scanning backups...";
        backupList.SetRows([], "Scanning backups...");
        UpdateActivityHint();
        UpdateHistoryActions();
        try
        {
            var entries = await Task.Run(() => BackupHistoryScanner.ScanAsync(outputDir, token), token);
            if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
            historyEntries = entries;
            PruneVerificationCache(entries);
            string? previousPath = backupList.SelectedPath;
            var rows = entries.Select(entry => new BackupHistoryListRow(entry,
                verificationCache.TryGetValue(entry.Path, out var cached) ? cached.Result : null)).ToList();
            backupList.SetRows(rows, "No backups found in this output folder.");
            if (previousPath is not null) backupList.SelectPath(previousPath);
            historyHintText = string.IsNullOrWhiteSpace(outputDir) ? "Choose an output folder."
                : entries.Count == 0 ? "No backups found."
                : entries.Count == 1 ? "1 backup" : $"{entries.Count} backups";
            UpdateActivityHint();
            UpdateHistoryActions();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (!historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
            historyEntries = [];
            backupList.SetRows([], "No backups found in this output folder.");
            historyHintText = "Cannot read output folder.";
            UpdateActivityHint();
            UpdateHistoryActions();
        }
        finally
        {
            source.Dispose();
            historySlot.Complete(epoch);
        }
    }

    void PruneVerificationCache(IReadOnlyList<BackupHistoryEntry> entries)
    {
        var paths = entries.Select(entry => entry.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in verificationCache.Keys.ToList())
        {
            if (!paths.Contains(key))
            {
                verificationCache.Remove(key);
                continue;
            }
            try
            {
                var info = new FileInfo(key);
                var cached = verificationCache[key];
                if (!info.Exists || info.Length != cached.Length || info.LastWriteTimeUtc.Ticks != cached.LastWriteTimeUtcTicks)
                    verificationCache.Remove(key);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                verificationCache.Remove(key);
            }
        }
    }

    void UpdateHistoryActions()
    {
        if (verifyBackup is null) return;
        bool selected = backupList.SelectedRow is not null;
        bool backupActive = active is not null;
        bool opActive = historySlot.IsActive;
        verifyBackup.Enabled = selected && !opActive && !backupActive;
        deleteBackup.Enabled = selected && !opActive && !backupActive;
        openReport.Enabled = selected && !historyBusy;
        revealBackup.Enabled = selected && !historyBusy;
        bool cleanupEligible = false;
        string folder = output.Text.Trim();
        if (!opActive && !backupActive && config.KeepLastBackups > 0 && !string.IsNullOrWhiteSpace(folder))
        {
            try { cleanupEligible = BackupRetention.Plan(folder, config.KeepLastBackups).Count > 0; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { cleanupEligible = false; }
        }
        cleanUpBackups.Enabled = cleanupEligible;
    }

    Task VerifySelectedBackupAsync() => Task.CompletedTask;
    Task OpenSelectedReportAsync() => Task.CompletedTask;
    void RevealSelectedBackup() { }
    void DeleteSelectedBackup() { }
    Task CleanUpNowAsync() => Task.CompletedTask;
}
