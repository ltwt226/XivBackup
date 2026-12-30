using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO.Compression;
using System.Text;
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
    readonly ThemeButton decryptBackup = new() { Text = "Decrypt", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton revealBackup = new() { Text = "Reveal", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton deleteBackup = new() { Text = "Delete", Dock = DockStyle.Fill, Margin = new(0, 2, 4, 2) };
    readonly ThemeButton cleanUpBackups = new() { Text = "Clean up now", Dock = DockStyle.Fill, Margin = new(4, 2, 0, 2) };
    readonly TextBox keepLastBackups = new() { TextAlign = HorizontalAlignment.Center };
    readonly TableLayoutPanel historyLayout = Grid(1, 2);
    readonly Dictionary<string, CachedVerification> verificationCache = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<BackupHistoryEntry> historyEntries = [];
    string historyHintText = "";
    bool recentBackupsMode, verifyingBackup, historyBusy;
    string? statusBeforeVerifyKind, statusBeforeVerifyText;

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

        var toolbar = Grid(10, 1);
        toolbar.Tag = "surface";
        toolbar.Dock = DockStyle.Fill;
        toolbar.Margin = Padding.Empty;
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 70));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 110));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 82));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 68));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 68));
        toolbar.ColumnStyles.Add(new(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 78));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 56));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 108));
        toolbar.ColumnStyles.Add(new(SizeType.Absolute, 118));
        toolbar.RowStyles.Add(new(SizeType.Percent, 100));
        historyLayout.Controls.Add(toolbar, 0, 0);

        BindFont(verifyBackup, UiFontRole.BodyStrong);
        BindFont(openReport, UiFontRole.BodyStrong);
        BindFont(decryptBackup, UiFontRole.BodyStrong);
        BindFont(revealBackup, UiFontRole.BodyStrong);
        BindFont(deleteBackup, UiFontRole.BodyStrong);
        BindFont(cleanUpBackups, UiFontRole.BodyStrong);
        verifyBackup.AccessibleName = "Verify selected backup";
        openReport.AccessibleName = "Open report for selected backup";
        decryptBackup.AccessibleName = "Decrypt selected backup";
        revealBackup.AccessibleName = "Reveal selected backup";
        deleteBackup.AccessibleName = "Delete selected backup";
        cleanUpBackups.AccessibleName = "Clean up old backups";
        tips.SetToolTip(verifyBackup, "Check the selected backup against its checksum manifest");
        tips.SetToolTip(openReport, "Open the selected backup's report");
        tips.SetToolTip(decryptBackup, "Save an unencrypted copy of the selected encrypted backup");
        tips.SetToolTip(revealBackup, "Show the selected backup in Explorer");
        tips.SetToolTip(deleteBackup, "Delete the selected backup");
        tips.SetToolTip(cleanUpBackups, "Delete backups older than the Keep last count");
        toolbar.Controls.Add(verifyBackup, 0, 0);
        toolbar.Controls.Add(openReport, 1, 0);
        toolbar.Controls.Add(decryptBackup, 2, 0);
        toolbar.Controls.Add(revealBackup, 3, 0);
        toolbar.Controls.Add(deleteBackup, 4, 0);

        var keepLabel = new Label { Text = "Keep last", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(8, 0, 2, 0) };
        BindFont(keepLabel, UiFontRole.Caption);
        toolbar.Controls.Add(keepLabel, 6, 0);
        var keepFrame = FieldFrame(keepLastBackups, "Keep last backups, 0 keeps all");
        keepFrame.Margin = new(0, 2, 4, 2);
        toolbar.Controls.Add(keepFrame, 7, 0);
        var backupsLabel = new Label { Text = "backups (0 = all)", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new(0, 0, 2, 0) };
        BindFont(backupsLabel, UiFontRole.Caption);
        toolbar.Controls.Add(backupsLabel, 8, 0);
        toolbar.Controls.Add(cleanUpBackups, 9, 0);
        tips.SetToolTip(keepLastBackups, "Keep this many newest backups (0 keeps all). Older backups are removed after a successful backup.");

        BindFont(backupList, UiFontRole.Body);
        historyLayout.Controls.Add(backupList, 0, 1);
        historyLayout.Visible = false;
        body.Controls.Add(historyLayout, 0, 1);

        config.KeepLastBackups = BackupConfig.NormalizeKeepLastBackups(config.KeepLastBackups);
        keepLastBackups.Text = config.KeepLastBackups.ToString(CultureInfo.InvariantCulture);

        verifyBackup.Click += async (_, _) => await VerifySelectedBackupAsync();
        openReport.Click += async (_, _) => await OpenSelectedReportAsync();
        decryptBackup.Click += async (_, _) => await DecryptSelectedBackupAsync();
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
        output.Leave += (_, _) => RefreshHistoryAfterOutputChange();
        UpdateLowerPanelPresentation();
    }

    internal void RefreshHistoryAfterOutputChange()
    {
        if (!recentBackupsMode || !IsHandleCreated || closing || IsDisposed || Disposing) return;
        _ = RefreshHistoryAsync();
    }

    void ResetVerificationStatusIfNeeded()
    {
        if (!verifyingBackup) return;
        verifyingBackup = false;
        if (statusBeforeVerifyKind is not null && statusBeforeVerifyText is not null &&
            !IsDisposed && !Disposing)
            SetStatus(statusBeforeVerifyKind, statusBeforeVerifyText);
        statusBeforeVerifyKind = statusBeforeVerifyText = null;
    }

    internal void ShowRecentBackups()
    {
        historySlot.Cancel();
        ResetVerificationStatusIfNeeded();
        historyBusy = false;
        bool animate = !recentBackupsMode && UiMotion.ShouldAnimate(this) && activityBody is not null && activityBody.Visible;
        Bitmap? oldFrame = animate ? UiMotion.Capture(activityBody!) : null;
        recentBackupsMode = true;
        if (oldFrame is not null)
        {
            activityExpanded = true;
            UpdateLowerPanelPresentation(updateLayout: false);
            BeginLowerPanelTransition(oldFrame, -1);
        }
        else
        {
            UpdateLowerPanelPresentation(updateLayout: false);
            SetActivityExpanded(true);
        }
        if (IsHandleCreated) _ = RefreshHistoryAsync();
    }

    internal void ShowActivityLog()
    {
        historySlot.Cancel();
        ResetVerificationStatusIfNeeded();
        historyBusy = false;
        bool animate = recentBackupsMode && UiMotion.ShouldAnimate(this) && activityBody is not null && activityBody.Visible;
        Bitmap? oldFrame = animate ? UiMotion.Capture(activityBody!) : null;
        recentBackupsMode = false;
        UpdateLowerPanelPresentation(updateLayout: false);
        if (oldFrame is not null) BeginLowerPanelTransition(oldFrame, 1);
        else UpdateResponsiveLayout();
    }

    void UpdateLowerPanelPresentation(bool updateLayout = true)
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
        if (updateLayout) UpdateResponsiveLayout();
    }

    void BeginLowerPanelTransition(Bitmap oldFrame, int direction)
    {
        if (rootLayout is null || activityBody is null || activityPanel is null)
        {
            oldFrame.Dispose();
            UpdateResponsiveLayout();
            return;
        }
        CancelLayoutAnimation();
        CancelViewTransition();
        if (rootLayout is not null)
        {
            rootLayout.RowStyles[1].Height = noticeTargetVisible ? UiDrawing.Scale(this, UiLayout.NoticeRowHeight) : 0;
            if (updateSurface is not null) updateSurface.Visible = noticeTargetVisible;
        }
        UpdateContentColumnWidth();
        int startW = (int)rootLayout!.RowStyles[2].Height;
        int startA = (int)rootLayout.RowStyles[4].Height;
        var target = TargetHeights(noticeTargetVisible);
        int targetW = target.WorkspaceRowHeight;
        int targetA = UiDrawing.Scale(this, UiLayout.ActivityHeaderHeight) + target.LogBodyHeight;

        ApplyLayoutHeights(target);
        rootLayout.PerformLayout();
        activityPanel.PerformLayout();
        activityLayout.PerformLayout();
        activityBody.PerformLayout();
        var newFrame = UiMotion.Capture(activityBody);
        rootLayout.RowStyles[2].Height = startW;
        rootLayout.RowStyles[4].Height = startA;
        rootLayout.PerformLayout();
        activityPanel.PerformLayout();
        activityLayout.PerformLayout();
        UpdateActivityRegion();
        if (newFrame is null)
        {
            oldFrame.Dispose();
            ApplyLayoutHeights(target);
            activityBody.Visible = activityExpanded;
            UpdateActivityRegion();
            return;
        }

        var overlay = new UiMotionOverlay(oldFrame, newFrame, palette["Surface"], direction,
            UiDrawing.Scale(this, UiMotion.SlideDistance));
        viewOverlay = overlay;
        activityPanel.Controls.Add(overlay);
        SyncViewOverlay();
        overlay.BringToFront();

        double fromW = startW, fromA = startA, toW = targetW, toA = targetA;
        var handle = UiMotion.Animate(this, 0, 1, UiMotion.BaseMs, UiMotion.Emphasized, t =>
        {
            if (rootLayout is null) return;
            rootLayout.RowStyles[2].Height = (int)Math.Round(fromW + (toW - fromW) * t);
            rootLayout.RowStyles[4].Height = (int)Math.Round(fromA + (toA - fromA) * t);
            UpdateActivityRegion();
            SyncViewOverlay();
            overlay.Progress = t;
        }, () =>
        {
            if (!ReferenceEquals(viewOverlay, overlay)) return;
            viewMotion = null;
            if (rootLayout is not null)
            {
                rootLayout.RowStyles[2].Height = (int)toW;
                rootLayout.RowStyles[4].Height = (int)toA;
            }
            if (activityBody is not null) activityBody.Visible = activityExpanded;
            UpdateActivityRegion();
            RemoveViewOverlay();
        });
        viewMotion = handle.Done ? null : handle;
        if (handle.Done) RemoveViewOverlay();
    }

    void SyncViewOverlay()
    {
        if (viewOverlay is null || activityBody is null) return;
        var location = new Point(activityLayout.Left + activityBody.Left, activityLayout.Top + activityBody.Top);
        viewOverlay.Bounds = new Rectangle(location, activityBody.Size);
    }

    void RemoveViewOverlay()
    {
        if (viewOverlay is null) return;
        var overlay = viewOverlay;
        viewOverlay = null;
        if (overlay.Parent is not null) overlay.Parent.Controls.Remove(overlay);
        overlay.Dispose();
    }

    void CancelViewTransition()
    {
        viewMotion?.Cancel();
        viewMotion = null;
        RemoveViewOverlay();
    }

    void UpdateTogglePresentation()
    {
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
        ResetVerificationStatusIfNeeded();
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
            bool current = historySlot.IsCurrent(epoch);
            source.Dispose();
            historySlot.Complete(epoch);
            if (current && !IsDisposed && !Disposing) UpdateHistoryActions();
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
        bool scanning = opActive && !verifyingBackup && !historyBusy;
        bool canModify = selected && !opActive && !backupActive;
        verifyBackup.Enabled = canModify;
        decryptBackup.Enabled = canModify && backupList.SelectedRow?.Entry.Encrypted == true;
        deleteBackup.Enabled = canModify;
        openReport.Enabled = selected && !historyBusy && !scanning;
        revealBackup.Enabled = selected && !historyBusy && !scanning;
        bool cleanupEligible = false;
        string folder = output.Text.Trim();
        if (!opActive && !backupActive && config.KeepLastBackups > 0 && !string.IsNullOrWhiteSpace(folder))
        {
            try { cleanupEligible = BackupRetention.Plan(folder, config.KeepLastBackups).Count > 0; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { cleanupEligible = false; }
        }
        cleanUpBackups.Enabled = cleanupEligible;
    }

    void RebuildHistoryRows(string? selectPath)
    {
        var rows = historyEntries.Select(entry => new BackupHistoryListRow(entry,
            verificationCache.TryGetValue(entry.Path, out var cached) ? cached.Result : null)).ToList();
        backupList.SetRows(rows, "No backups found in this output folder.");
        if (!string.IsNullOrEmpty(selectPath)) backupList.SelectPath(selectPath);
        UpdateHistoryActions();
    }

    async Task VerifySelectedBackupAsync()
    {
        if (active is not null || historySlot.IsActive) return;
        if (backupList.SelectedRow is not { } row) return;
        string path = row.Entry.Path;
        string fileName = row.Entry.FileName;
        string? passwordError = null;
        while (true)
        {
            string? password = null;
            if (row.Entry.Encrypted)
            {
                password = PromptArchivePassword("Verify encrypted backup",
                    $"Enter the password to verify {fileName}.", "Verify", passwordError);
                if (password is null) return;
            }
            (long Length, long Ticks)? fingerprint = null;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists) fingerprint = (info.Length, info.LastWriteTimeUtc.Ticks);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            statusBeforeVerifyKind = statusKind;
            statusBeforeVerifyText = status.Text;
            verifyingBackup = true;
            historyBusy = false;
            var (epoch, source) = historySlot.Begin();
            var token = source.Token;
            UpdateHistoryActions();
            SetStatus("Running", $"Verifying {fileName}...");
            bool retry = false;
            try
            {
                var result = await Task.Run(() => new BackupVerifier().VerifyAsync(path, password, token), token);
                if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
                if (row.Entry.Encrypted && result.PasswordRejected)
                {
                    passwordError = result.Problems.FirstOrDefault() ?? BackupPasswordException.DefaultMessage;
                    retry = true;
                }
                else
                {
                    if (fingerprint is { } fp) verificationCache[path] = new CachedVerification(fp.Length, fp.Ticks, result);
                    RebuildHistoryRows(backupList.SelectedPath ?? path);
                    if (result.Outcome == BackupVerificationOutcome.Failed)
                    {
                        SetStatus("Failed", result.Summary);
                        statusBeforeVerifyKind = statusBeforeVerifyText = null;
                        MessageBox.Show(this, string.Join(Environment.NewLine, result.Problems), "Backup verification failed",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        SetStatus("Success", result.Summary);
                        statusBeforeVerifyKind = statusBeforeVerifyText = null;
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && historySlot.IsCurrent(epoch) && !IsDisposed && !Disposing)
                {
                    SetStatus("Failed", ex.Message);
                    statusBeforeVerifyKind = statusBeforeVerifyText = null;
                    MessageBox.Show(this, ex.Message, "Backup verification failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                bool current = historySlot.IsCurrent(epoch);
                source.Dispose();
                historySlot.Complete(epoch);
                if (current)
                {
                    verifyingBackup = false;
                    UpdateHistoryActions();
                    if (retry && statusBeforeVerifyKind is not null && statusBeforeVerifyText is not null)
                        SetStatus(statusBeforeVerifyKind, statusBeforeVerifyText);
                    statusBeforeVerifyKind = statusBeforeVerifyText = null;
                }
            }
            if (retry) continue;
            return;
        }
    }

    internal static async Task<string> ExtractReportToTempAsync(string zipPath, string? password, CancellationToken token)
    {
        string text;
        using (var archive = await BackupArchiveReader.OpenAsync(zipPath, password, token))
        {
            var entry = archive.FindEntry(BackupFormat.ReportEntry)
                ?? throw new InvalidDataException("This backup has no manifest/backup-report.txt.");
            await using var stream = entry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            text = await reader.ReadToEndAsync(token);
        }
        string directory = Path.Combine(Path.GetTempPath(), "XivBackup", "reports");
        Directory.CreateDirectory(directory);
        string reportPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(zipPath) + "-backup-report.txt");
        await File.WriteAllTextAsync(reportPath, text, token);
        return reportPath;
    }

    internal static string ExtractReportToTemp(string zipPath)
    {
        string text;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var entry = zip.Entries.FirstOrDefault(e => e.FullName == BackupFormat.ReportEntry)
                ?? throw new InvalidDataException("This backup has no manifest/backup-report.txt.");
            using var stream = entry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            text = reader.ReadToEnd();
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            throw new InvalidDataException("Cannot read backup report: " + ex.Message, ex);
        }
        string directory = Path.Combine(Path.GetTempPath(), "XivBackup", "reports");
        Directory.CreateDirectory(directory);
        string reportPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(zipPath) + "-backup-report.txt");
        File.WriteAllText(reportPath, text);
        return reportPath;
    }

    async Task OpenSelectedReportAsync()
    {
        if (backupList.SelectedRow is not { } row) return;
        string path = row.Entry.Path;
        if (!File.Exists(path))
        {
            SetStatus("Failed", "The backup file no longer exists.");
            MessageBox.Show(this, "The backup file no longer exists.", "Cannot open report",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
            return;
        }
        string? passwordError = null;
        while (true)
        {
            string? password = null;
            if (row.Entry.Encrypted)
            {
                password = PromptArchivePassword("Open encrypted report",
                    $"Enter the password to open the report for {row.Entry.FileName}.", "Open report", passwordError);
                if (password is null) return;
            }
            try
            {
                string reportPath = await Task.Run(() => ExtractReportToTempAsync(path, password, CancellationToken.None));
                if (IsDisposed || Disposing) return;
                OpenPath(reportPath);
                return;
            }
            catch (BackupPasswordRequiredException ex) when (row.Entry.Encrypted)
            {
                passwordError = ex.Message;
            }
            catch (BackupPasswordException ex) when (row.Entry.Encrypted)
            {
                passwordError = ex.Message;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
            {
                if (IsDisposed || Disposing) return;
                SetStatus("Failed", ex.Message);
                MessageBox.Show(this, ex.Message, "Cannot open report", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
    }

    async Task DecryptSelectedBackupAsync()
    {
        if (active is not null || historySlot.IsActive || closing) return;
        if (backupList.SelectedRow is not { } row || !row.Entry.Encrypted) return;
        string path = row.Entry.Path;
        string fileName = row.Entry.FileName;
        string? passwordError = null;
        while (true)
        {
            string? password = PromptArchivePassword("Decrypt backup",
                $"Enter the password to decrypt {fileName}.", "Decrypt", passwordError);
            if (password is null) return;
            string priorKind = statusKind;
            string priorText = status.Text;
            historyBusy = true;
            var (epoch, source) = historySlot.Begin();
            var token = source.Token;
            UpdateHistoryActions();
            SetStatus("Running", $"Decrypting {fileName}...");
            BackupArchive? archive = null;
            bool retry = false;
            bool saved = false;
            try
            {
                archive = await Task.Run(() => BackupArchiveReader.OpenAsync(path, password!, token), token);
                if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
                string directory = Path.GetDirectoryName(path) ?? "";
                string defaultPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + "-decrypted.zip");
                string destination;
                while (true)
                {
                    using var dialog = new SaveFileDialog
                    {
                        Filter = "ZIP archives (*.zip)|*.zip|All files (*.*)|*.*",
                        DefaultExt = "zip",
                        AddExtension = true,
                        OverwritePrompt = true,
                        FileName = Path.GetFileName(defaultPath),
                        InitialDirectory = directory
                    };
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    destination = dialog.FileName;
                    if (!string.Equals(Path.GetFullPath(destination), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                        break;
                    MessageBox.Show(this, "Choose a different destination; the encrypted backup cannot be overwritten.",
                        "Decrypt backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                SetStatus("Running", $"Decrypting {fileName}...");
                await Task.Run(() => archive!.SaveDecryptedCopyAsync(destination, token), token);
                if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
                SetStatus("Success", $"Decrypted copy saved to {destination}.");
                saved = true;
            }
            catch (OperationCanceledException) { }
            catch (BackupPasswordRequiredException ex)
            {
                passwordError = ex.Message;
                retry = true;
            }
            catch (BackupPasswordException ex)
            {
                passwordError = ex.Message;
                retry = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                if (!token.IsCancellationRequested && historySlot.IsCurrent(epoch) && !IsDisposed && !Disposing)
                {
                    SetStatus("Failed", ex.Message);
                    MessageBox.Show(this, ex.Message, "Decrypt backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                archive?.Dispose();
                bool current = historySlot.IsCurrent(epoch);
                source.Dispose();
                historySlot.Complete(epoch);
                if (current)
                {
                    historyBusy = false;
                    UpdateHistoryActions();
                    if ((retry || (!saved && statusKind == "Running")) && priorKind is not null && priorText is not null)
                        SetStatus(priorKind, priorText);
                }
            }
            if (retry) continue;
            return;
        }
    }

    void RevealSelectedBackup()
    {
        if (backupList.SelectedRow is not { } row) return;
        string path = row.Entry.Path;
        if (!File.Exists(path))
        {
            SetStatus("Failed", "The backup file no longer exists.");
            MessageBox.Show(this, "The backup file no longer exists.", "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
            return;
        }
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add("/select," + path);
        try { Process.Start(start); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            SetStatus("Failed", ex.Message);
            MessageBox.Show(this, ex.Message, "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void DeleteSelectedBackup()
    {
        if (active is not null || historySlot.IsActive) return;
        if (backupList.SelectedRow is not { } row) return;
        string path = row.Entry.Path;
        string fileName = row.Entry.FileName;
        if (MessageBox.Show(this, $"Delete {fileName}? This cannot be undone.", "Delete backup",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            File.Delete(path);
            SetStatus("Success", $"Deleted {fileName}.");
            if (IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus("Failed", ex.Message);
            MessageBox.Show(this, ex.Message, "Delete backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
        }
    }

    async Task CleanUpNowAsync()
    {
        if (active is not null || historySlot.IsActive) return;
        int keep = config.KeepLastBackups;
        string folder = output.Text.Trim();
        if (keep <= 0 || string.IsNullOrWhiteSpace(folder)) return;
        ResetVerificationStatusIfNeeded();
        historyBusy = true;
        var (epoch, source) = historySlot.Begin();
        var token = source.Token;
        UpdateHistoryActions();
        bool refresh = false;
        try
        {
            var plan = await Task.Run(() => BackupRetention.Plan(folder, keep), token);
            if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
            if (plan.Count == 0)
            {
                refresh = true;
                return;
            }
            string message = $"Delete {plan.Count} old backup{(plan.Count == 1 ? "" : "s")}, keeping the newest {keep}?";
            if (MessageBox.Show(this, message, "Clean up backups", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            var result = await Task.Run(() => BackupRetention.Prune(folder, keep), token);
            if (token.IsCancellationRequested || !historySlot.IsCurrent(epoch) || IsDisposed || Disposing) return;
            string removed = result.Deleted.Count == 1 ? "1 old backup" : $"{result.Deleted.Count} old backups";
            if (result.Failures.Count > 0)
            {
                SetStatus("Warnings", $"Removed {removed}; {result.Failures.Count} could not be removed.");
                MessageBox.Show(this, string.Join(Environment.NewLine, result.Failures), "Clean up backups",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else SetStatus("Success", $"Removed {removed}.");
            refresh = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (historySlot.IsCurrent(epoch) && !IsDisposed && !Disposing)
            {
                SetStatus("Failed", ex.Message);
                MessageBox.Show(this, ex.Message, "Clean up backups", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            bool current = historySlot.IsCurrent(epoch);
            source.Dispose();
            historySlot.Complete(epoch);
            if (current)
            {
                historyBusy = false;
                UpdateHistoryActions();
                if (refresh && IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
            }
        }
    }
}
