using System.Text.Json;
using System.Windows.Forms.Automation;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed class CompareRestoreDialog : Form, IZoomFactorProvider
{
    readonly ThemePalette palette;
    readonly UiFonts fonts;
    readonly double zoomFactor;
    readonly string modsDir, xivLauncherDir, outputDir, dataDir;
    readonly RestoreService restoreService;
    readonly Icon appIcon;

    internal TextBox PathBox { get; }
    internal ThemeButton BrowseButton { get; }
    internal ThemeButton CompareButton { get; }
    internal ThemeButton RestoreButton { get; }
    internal ThemeButton CloseButton { get; }
    internal Label StatusLabel { get; }
    internal ThemedLogTextBox ResultText { get; }
    internal BackupComparison? Comparison { get; private set; }
    public double ZoomFactor => zoomFactor;

    BackupArchive? archive;
    CancellationTokenSource? operation;
    Task? activeWork;
    string statusKind = "Muted";
    string? comparedPath;
    bool busy, restoring, restoreCompleted, closeAfterOperation, allowClose, disposingDialog;

    public CompareRestoreDialog(ThemePalette palette, UiFonts fonts, double zoomFactor, string modsDir,
        string xivLauncherDir, string outputDir, string dataDir, string? initialBackupPath = null,
        RestoreService? restoreService = null)
    {
        this.palette = palette;
        this.fonts = fonts;
        this.zoomFactor = zoomFactor;
        this.modsDir = modsDir;
        this.xivLauncherDir = xivLauncherDir;
        this.outputDir = outputDir;
        this.dataDir = dataDir;
        this.restoreService = restoreService ?? new RestoreService();
        appIcon = AppIcon.Load();
        Icon = appIcon;

        Text = "Compare / Restore";
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF((float)(96.0 / zoomFactor), (float)(96.0 / zoomFactor));
        ClientSize = new Size(680, 560);
        MinimumSize = new Size(560, 440);
        BackColor = palette["Background"];
        Padding = new Padding(20);
        Font = fonts.Get(UiFontRole.Body);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize, Margin = Padding.Empty, Padding = Padding.Empty,
            Tag = "surface"
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 34));
        layout.RowStyles.Add(new(SizeType.Absolute, 64));
        layout.RowStyles.Add(new(SizeType.Absolute, 42));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        Controls.Add(layout);

        var intro = new Label
        {
            Text = "Choose a backup ZIP to compare with the current mods, collections and metadata.",
            Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty, AutoEllipsis = true
        };
        intro.Font = fonts.Get(UiFontRole.Caption);
        layout.Controls.Add(intro, 0, 0);

        var pathSection = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = Padding.Empty,
            Tag = "surface"
        };
        pathSection.ColumnStyles.Add(new(SizeType.Percent, 100));
        pathSection.RowStyles.Add(new(SizeType.Absolute, 18));
        pathSection.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(pathSection, 0, 1);
        var pathLabel = new Label
        {
            Text = "Backup ZIP", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };
        pathLabel.Font = fonts.Get(UiFontRole.Caption);
        pathSection.Controls.Add(pathLabel, 0, 0);

        var pathRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty,
            Tag = "surface"
        };
        pathRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new(SizeType.Absolute, 116));
        pathRow.RowStyles.Add(new(SizeType.Percent, 100));
        pathSection.Controls.Add(pathRow, 0, 1);
        PathBox = new TextBox
        {
            BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Margin = Padding.Empty,
            AccessibleName = "Backup ZIP path", Text = initialBackupPath ?? ""
        };
        PathBox.Font = fonts.Get(UiFontRole.Path);
        var pathFrame = new RoundedSurface
        {
            Tag = "input", CornerRadius = 4, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(8, 6, 8, 5)
        };
        pathFrame.Controls.Add(PathBox);
        PathBox.GotFocus += (_, _) => { pathFrame.Highlighted = true; pathFrame.Invalidate(); };
        PathBox.LostFocus += (_, _) => { pathFrame.Highlighted = false; pathFrame.Invalidate(); };
        pathRow.Controls.Add(pathFrame, 0, 0);
        BrowseButton = new ThemeButton
        {
            Text = "Browse", Icon = ButtonIcon.Folder, AccessibleName = "Browse for backup ZIP",
            Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0), TabIndex = 1
        };
        BrowseButton.Font = fonts.Get(UiFontRole.BodyStrong);
        pathRow.Controls.Add(BrowseButton, 1, 0);

        var compareLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty,
            Tag = "surface"
        };
        compareLayout.ColumnStyles.Add(new(SizeType.Absolute, 124));
        compareLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        compareLayout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(compareLayout, 0, 2);
        CompareButton = new ThemeButton
        {
            Text = "Compare", AccessibleName = "Compare backup", Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        CompareButton.Font = fonts.Get(UiFontRole.BodyStrong);
        compareLayout.Controls.Add(CompareButton, 0, 0);
        StatusLabel = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Margin = new Padding(12, 0, 0, 0), LiveSetting = AutomationLiveSetting.Polite
        };
        StatusLabel.Font = fonts.Get(UiFontRole.Body);
        compareLayout.Controls.Add(StatusLabel, 1, 0);

        var resultSurface = new RoundedSurface
        {
            Tag = "panel", CornerRadius = 6, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4),
            Padding = new Padding(1), TabIndex = 3
        };
        var resultLayout = new TableLayoutPanel
        {
            Tag = "log", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Margin = Padding.Empty,
            Padding = new Padding(12, 8, 12, 8)
        };
        resultLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        resultLayout.RowStyles.Add(new(SizeType.Percent, 100));
        ResultText = new ThemedLogTextBox
        {
            Tag = "log", AccessibleName = "Comparison results", BorderStyle = BorderStyle.None,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            Margin = Padding.Empty, TabIndex = 0
        };
        ResultText.Font = fonts.Get(UiFontRole.Log);
        resultLayout.Controls.Add(ResultText, 0, 0);
        resultSurface.Controls.Add(resultLayout);
        layout.Controls.Add(resultSurface, 0, 3);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty,
            Tag = "surface"
        };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 140));
        footer.ColumnStyles.Add(new(SizeType.Absolute, 132));
        footer.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(footer, 0, 4);
        CloseButton = new ThemeButton
        {
            Text = "Close", AccessibleName = "Close compare and restore", Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 8, 4)
        };
        CloseButton.Font = fonts.Get(UiFontRole.BodyStrong);
        footer.Controls.Add(CloseButton, 1, 0);
        RestoreButton = new ThemeButton
        {
            Text = "Restore", Tag = "primary", AccessibleName = "Restore from backup", Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        RestoreButton.Font = fonts.Get(UiFontRole.BodyStrong);
        footer.Controls.Add(RestoreButton, 2, 0);

        BrowseButton.Click += (_, _) => Browse();
        CompareButton.Click += (_, _) => BeginCompare();
        RestoreButton.Click += (_, _) => BeginRestore();
        CloseButton.Click += (_, _) => RequestClose();
        PathBox.TextChanged += (_, _) => OnPathChanged();
        PathBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            BeginCompare();
        };
        CancelButton = CloseButton;
        AcceptButton = CompareButton;
        FormClosing += OnFormClosing;
        Load += (_, _) => UiMotion.PrepareDialog(this);
        Shown += (_, _) =>
        {
            UiMotion.PlayDialogEntrance(this);
            PathBox.Focus();
            PathBox.SelectAll();
        };
        ApplyTheme();
        SetStatus("Choose a backup ZIP and select Compare.", "Muted");
        UpdateActions();
        ResumeLayout(true);
    }

    void ApplyTheme()
    {
        ThemeApplier.Apply(this, palette);
        StatusLabel.ForeColor = StatusColor(statusKind);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeApplier.TitleBar(this, palette.Name == "Dark");
    }

    Color StatusColor(string kind) => kind switch
    {
        "Failed" => palette["FailedText"],
        "Success" => palette["SuccessText"],
        "Running" => palette["RunningText"],
        "Warnings" => palette["WarningText"],
        _ => palette["Muted"]
    };

    void SetStatus(string text, string kind)
    {
        statusKind = kind;
        StatusLabel.Text = text;
        StatusLabel.ForeColor = StatusColor(kind);
    }

    void Browse()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "XivBackup archives (*.zip)|*.zip|All files (*.*)|*.*",
            DefaultExt = "zip",
            CheckFileExists = true
        };
        if (Directory.Exists(outputDir)) dialog.InitialDirectory = outputDir;
        if (dialog.ShowDialog(this) == DialogResult.OK) PathBox.Text = dialog.FileName;
    }

    string? PromptPassword(string fileName, string? error)
    {
        using var dialog = new BackupPasswordDialog(palette, fonts, zoomFactor, PasswordDialogMode.Prompt,
            "Encrypted backup", $"Enter the password to open {fileName}.", "Compare", error);
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.ResultPassword : null;
    }

    void UpdateActions()
    {
        PathBox.Enabled = !busy;
        BrowseButton.Enabled = !busy;
        CompareButton.Enabled = !busy;
        RestoreButton.Enabled = !busy && !restoreCompleted && Comparison is { RestoreAvailable: true } &&
            comparedPath is not null &&
            string.Equals(PathBox.Text.Trim(), comparedPath, StringComparison.OrdinalIgnoreCase);
        CloseButton.Text = busy ? (restoring ? "Cancel restore" : "Cancel") : "Close";
        CloseButton.AccessibleName = busy ? "Cancel current operation" : "Close compare and restore";
    }

    void BeginCompare()
    {
        if (busy || disposingDialog) return;
        Track(StartCompareAsync());
    }

    void BeginRestore()
    {
        if (busy || disposingDialog) return;
        Track(StartRestoreAsync());
    }

    void Track(Task task)
    {
        activeWork = task;
        if (task.IsCompleted)
        {
            activeWork = null;
            return;
        }
        _ = task.ContinueWith(t =>
        {
            if (ReferenceEquals(activeWork, t)) activeWork = null;
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    void OnPathChanged()
    {
        if (busy || disposedOrDisposing()) return;
        if (comparedPath is null) return;
        if (string.Equals(PathBox.Text.Trim(), comparedPath, StringComparison.OrdinalIgnoreCase)) return;
        ResetComparison();
        SetStatus("Backup path changed. Select Compare to compare it.", "Muted");
    }

    bool disposedOrDisposing() => disposingDialog || IsDisposed || Disposing;

    void SetBusy(bool value, bool restore)
    {
        busy = value;
        restoring = value && restore;
        UpdateActions();
    }

    void DisposeArchive()
    {
        archive?.Dispose();
        archive = null;
    }

    void ResetComparison()
    {
        DisposeArchive();
        Comparison = null;
        comparedPath = null;
        restoreCompleted = false;
        ResultText.Text = "";
        UpdateActions();
    }

    void FinishOperation(CancellationTokenSource source)
    {
        if (ReferenceEquals(operation, source)) operation = null;
        source.Dispose();
        if (closeAfterOperation && !restoring && !disposingDialog && !IsDisposed && !Disposing)
        {
            closeAfterOperation = false;
            allowClose = true;
            if (IsHandleCreated) BeginInvoke(new Action(Close));
            else Close();
        }
    }

    void RequestClose()
    {
        if (busy)
        {
            operation?.Cancel();
            return;
        }
        Close();
    }

    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose || !busy)
        {
            DisposeArchive();
            return;
        }
        e.Cancel = true;
        operation?.Cancel();
        if (!restoring) closeAfterOperation = true;
    }

    static bool IsExpectedException(Exception ex) => ex is BackupPasswordRequiredException or BackupPasswordException or
        BackupEncryptedDataException or InvalidDataException or IOException or UnauthorizedAccessException or
        NotSupportedException or InvalidOperationException or ArgumentException or System.Security.SecurityException or JsonException;

    async Task StartCompareAsync()
    {
        if (busy || disposingDialog) return;
        string path = PathBox.Text.Trim();
        if (path.Length == 0)
        {
            ResetComparison();
            SetStatus("Choose a backup ZIP first.", "Failed");
            return;
        }
        if (!File.Exists(path))
        {
            ResetComparison();
            SetStatus("Backup ZIP not found: " + path, "Failed");
            return;
        }
        ResetComparison();
        closeAfterOperation = false;
        SetBusy(true, restore: false);
        var source = new CancellationTokenSource();
        operation = source;
        var token = source.Token;
        SetStatus("Comparing...", "Running");
        BackupArchive? opened = null;
        try
        {
            string fileName = Path.GetFileName(path);
            opened = await CompareRestoreFlow.OpenArchiveAsync(path, (_, error) => PromptPassword(fileName, error), token);
            if (opened is null)
            {
                if (!token.IsCancellationRequested && !disposedOrDisposing())
                    SetStatus("Comparison canceled.", "Muted");
                return;
            }
            token.ThrowIfCancellationRequested();
            var result = await Task.Run(() => BackupComparer.CompareAsync(opened, modsDir, xivLauncherDir, token), token);
            token.ThrowIfCancellationRequested();
            if (disposedOrDisposing()) return;
            archive = opened;
            opened = null;
            Comparison = result;
            comparedPath = path;
            restoreCompleted = false;
            ResultText.Text = CompareTextFormatter.FormatComparison(result, fileName);
            ResultText.SelectionStart = 0;
            ResultText.SelectionLength = 0;
            SetStatus(result.RestoreAvailable ? "Comparison complete." : "Comparison complete; restore is unavailable.",
                result.RestoreAvailable ? "Success" : "Warnings");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (!disposedOrDisposing()) SetStatus("Comparison canceled.", "Muted");
        }
        catch (Exception ex) when (IsExpectedException(ex))
        {
            if (!token.IsCancellationRequested && !disposedOrDisposing())
            {
                ResetComparison();
                SetStatus(ex.Message, "Failed");
                MessageBox.Show(this, ex.Message, "Cannot compare backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            opened?.Dispose();
            if (!disposedOrDisposing()) SetBusy(false, restore: false);
            FinishOperation(source);
        }
    }

    async Task StartRestoreAsync()
    {
        if (busy || archive is null || comparedPath is null || Comparison is not { RestoreAvailable: true } || restoreCompleted)
            return;
        string backupPath = comparedPath;
        closeAfterOperation = false;
        SetBusy(true, restore: true);
        var source = new CancellationTokenSource();
        operation = source;
        var token = source.Token;
        try
        {
            SetStatus("Checking restore requirements...", "Running");
            var preflight = await Task.Run(() => restoreService.CheckPreflight(archive, xivLauncherDir, dataDir), token);
            token.ThrowIfCancellationRequested();
            if (!preflight.CanRestore)
            {
                string fatal = preflight.FatalReason ?? "Restore cannot start.";
                SetStatus(fatal, "Failed");
                if (!disposedOrDisposing())
                    MessageBox.Show(this, fatal, "Restore blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string fileName = Path.GetFileName(backupPath);
            string components = $"Penumbra files: {Comparison.Scope.PenumbraFileCount}\r\n" +
                $"Dalamud config: {(Comparison.Scope.IncludesDalamud ? "included" : "not included")}";
            string snapshotRoot = Path.Combine(dataDir, "snapshots");
            string message =
                $"Restore from {fileName}?\r\n\r\n" +
                $"Target: {xivLauncherDir}\r\n{components}\r\n\r\n" +
                "Files present in the backup will overwrite matching files or be added. Other current files are kept.\r\n" +
                $"A safety snapshot will be saved under {snapshotRoot} before any files change.\r\n\r\n" +
                "Mod folders and JustBackup archives are not restored.\r\n" +
                "Close FFXIV and XIVLauncher before restoring.";
            if (disposingDialog) return;
            if (MessageBox.Show(this, message, "Restore backup", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                SetStatus("Restore canceled.", "Muted");
                return;
            }
            SetStatus("Restoring...", "Running");
            var progress = new Progress<RestoreProgress>(p =>
            {
                if (!token.IsCancellationRequested && !disposedOrDisposing())
                    SetStatus(p.Message, "Running");
            });
            var result = await Task.Run(() => restoreService.RestoreAsync(archive, backupPath, xivLauncherDir,
                dataDir, progress, token), token);
            if (disposedOrDisposing()) return;
            string resultText = CompareTextFormatter.FormatRestoreResult(result);
            ResultText.AppendText(Environment.NewLine + Environment.NewLine + resultText + Environment.NewLine);
            if (result.Outcome == RestoreOutcome.Success)
            {
                restoreCompleted = true;
                SetStatus("Restore complete.", "Success");
                MessageBox.Show(this, resultText, "Restore backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (result.Outcome == RestoreOutcome.Canceled)
            {
                SetStatus("Restore canceled.", "Warnings");
                MessageBox.Show(this, resultText, "Restore canceled", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                SetStatus(result.RollbackAttempted && result.RollbackSucceeded
                    ? "Restore failed; changes were rolled back." : "Restore failed.", "Failed");
                MessageBox.Show(this, resultText, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (!disposedOrDisposing()) SetStatus("Restore canceled.", "Muted");
        }
        catch (Exception ex) when (IsExpectedException(ex))
        {
            if (!token.IsCancellationRequested && !disposedOrDisposing())
            {
                SetStatus(ex.Message, "Failed");
                MessageBox.Show(this, ex.Message, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            if (!disposedOrDisposing()) SetBusy(false, restore: false);
            FinishOperation(source);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposingDialog)
        {
            disposingDialog = true;
            operation?.Cancel();
            var work = activeWork;
            if (work is not null && !work.IsCompleted)
            {
                while (!work.IsCompleted)
                {
                    Application.DoEvents();
                    Thread.Sleep(5);
                }
            }
            if (work is not null)
            {
                try { work.GetAwaiter().GetResult(); }
                catch (Exception) { }
                if (ReferenceEquals(activeWork, work)) activeWork = null;
            }
            operation?.Dispose();
            operation = null;
            DisposeArchive();
            appIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
