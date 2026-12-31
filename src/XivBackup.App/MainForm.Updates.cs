using System.Diagnostics;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed partial class MainForm
{
    readonly ThemeButton checkUpdates = new() { Text = "Check updates", Dock = DockStyle.Fill, Margin = new(0, 8, 8, 8) };
    readonly ThemeButton updateAction = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    readonly Label updateMessage = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Padding.Empty };
    readonly TableLayoutPanel updateBanner = Grid(2, 2);
    readonly ThemeProgressBar updateProgress = new() { Dock = DockStyle.Fill, Margin = Padding.Empty, Visible = false, AccessibleName = "Update download progress" };
    RoundedSurface? updateSurface;
    TableLayoutPanel? updateRoot;
    HttpClient? updateHttpClient;
    UpdateChecker updateChecker = null!;
    Version appVersion = null!;
    Func<string, bool> startInstaller = null!;
    UpdateRelease? availableUpdate;
    CancellationTokenSource? updateCancellation;
    Task? updateWork;
    bool installFlow, closeAfterUpdate;

    void InitializeUpdateServices(UpdateChecker? checker, Version? version, Func<string, bool>? launcher)
    {
        if (checker is null)
        {
            updateHttpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            checker = new UpdateChecker(updateHttpClient);
        }
        updateChecker = checker;
        appVersion = version ?? typeof(MainForm).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        startInstaller = launcher ?? (path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }) is not null);
    }

    void InitializeUpdateControls(TableLayoutPanel header, TableLayoutPanel root)
    {
        updateRoot = root;
        header.Controls.Add(checkUpdates, 2, 0);
        BindFont(checkUpdates, UiFontRole.BodyStrong);
        checkUpdates.Click += (_, _) => StartUpdateCheck(manual: true);
        updateSurface = new RoundedSurface { Tag = "notice", CornerRadius = 6, Dock = DockStyle.Fill, Margin = new(0, 0, 0, 12), Padding = new(12, 5, 8, 5), Visible = false, TabIndex = 1 };
        updateBanner.Tag = "surface";
        updateBanner.Dock = DockStyle.Fill;
        updateBanner.Margin = Padding.Empty;
        updateBanner.Padding = Padding.Empty;
        updateBanner.ColumnStyles.Add(new(SizeType.Percent, 100));
        updateBanner.ColumnStyles.Add(new(SizeType.Absolute, 164));
        updateBanner.RowStyles.Add(new(SizeType.Percent, 100));
        updateBanner.RowStyles.Add(new(SizeType.Absolute, 0));
        BindFont(updateMessage, UiFontRole.Body);
        updateAction.Tag = "secondary"; BindFont(updateAction, UiFontRole.BodyStrong); updateAction.Margin = new(8, 3, 0, 3);
        updateBanner.Controls.Add(updateMessage, 0, 0);
        updateBanner.Controls.Add(updateAction, 1, 0);
        updateBanner.Controls.Add(updateProgress, 0, 1);
        updateBanner.SetColumnSpan(updateProgress, 2);
        updateSurface.Controls.Add(updateBanner);
        root.Controls.Add(updateSurface, 0, 1);
        updateAction.Click += (_, _) => OnUpdateAction();
        Shown += (_, _) => StartUpdateCheck(manual: false);
    }

    void StartUpdateCheck(bool manual) => StartUpdate(async token =>
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var result = await updateChecker.CheckAsync(appVersion, timeout.Token);
        token.ThrowIfCancellationRequested();
        availableUpdate = result;
        ShowUpdateNotice();
        if (manual && result is null)
            MessageBox.Show(this, "You are using the latest version of XivBackup.", "Check updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }, install: false, reportErrors: manual);

    void StartUpdate(Func<CancellationToken, Task> work, bool install, bool reportErrors)
    {
        if (updateWork is not null || closing || (install && (active is not null || manifestBusy))) return;
        installFlow = install;
        closeAfterUpdate = false;
        updateCancellation = new CancellationTokenSource();
        updateWork = RunUpdateOperation(work, updateCancellation, reportErrors);
        RefreshUpdateActions();
    }

    async Task RunUpdateOperation(Func<CancellationToken, Task> work, CancellationTokenSource source, bool reportErrors)
    {
        // Let StartUpdate assign updateWork before a synchronously completing response is handled.
        await Task.Yield();
        try { await work(source.Token); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (reportErrors && !closing && !IsDisposed)
                MessageBox.Show(this, "The update operation could not finish.\r\n\r\n" + ex.Message,
                    "XivBackup updates", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            source.Dispose();
            updateCancellation = null;
            updateWork = null;
            installFlow = false;
            if (!IsDisposed && !Disposing)
            {
                ShowUpdateNotice();
                RefreshUpdateActions();
                if (closeAfterUpdate) { allowClose = true; BeginInvoke(Close); }
            }
        }
    }

    void ShowUpdateNotice()
    {
        if (updateRoot is null) return;
        bool show = availableUpdate is not null;
        bool wasVisible = noticeTargetVisible;
        noticeTargetVisible = show;
        if (availableUpdate is { } release)
        {
            updateMessage.Text = $"XivBackup {release.Version.ToString(3)} is available.";
            updateAction.Text = release.InstallerUrl is null ? "View release" : "Download and install";
        }
        updateProgress.Visible = false;
        updateProgress.SetState(false);
        updateBanner.RowStyles[1].Height = 0;
        if (updateSurface is null)
        {
            AnimateLayoutTo(show, show ? UiDrawing.Scale(this, UiLayout.NoticeRowHeight) : 0);
            return;
        }
        if (show)
        {
            updateSurface.Visible = true;
            AnimateLayoutTo(true, UiDrawing.Scale(this, UiLayout.NoticeRowHeight), () => updateSurface.Visible = true);
        }
        else if (!wasVisible && !updateSurface.Visible && (int)updateRoot.RowStyles[1].Height == 0)
        {
            UpdateResponsiveLayout();
        }
        else
        {
            AnimateLayoutTo(false, 0, () => updateSurface.Visible = false, UiMotion.ExitMs, UiMotion.Exit,
                () => updateSurface.Visible = false);
        }
    }

    void RefreshUpdateActions()
    {
        checkUpdates.Enabled = updateWork is null && !closing;
        updateAction.Enabled = !closing && (installFlow || (updateWork is null && (active is null || availableUpdate?.InstallerUrl is null) && !manifestBusy));
        run.Enabled = active is null && !installFlow && !closing && !manifestBusy;
        compareRestore.Enabled = active is null && !installFlow && !closing && !manifestBusy;
        UpdateHistoryActions();
    }

    void OnUpdateAction()
    {
        if (installFlow) { updateCancellation?.Cancel(); return; }
        if (updateWork is not null || availableUpdate is not { } release) return;
        if (release.InstallerUrl is null)
        {
            try { Process.Start(new ProcessStartInfo(release.ReleaseUrl.ToString()) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cannot open release", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            return;
        }
        StartUpdate(token => DownloadAndInstall(release, token), install: true, reportErrors: true);
    }

    async Task DownloadAndInstall(UpdateRelease release, CancellationToken token)
    {
        bool portable = !File.Exists(Path.Combine(AppContext.BaseDirectory, LaunchOptions.InstalledMarkerFileName));
        string note = portable ? "\r\n\r\nSetup installs the per-user app. Your portable settings remain in their current data directory." : "";
        if (MessageBox.Show(this, $"Download XivBackup {release.Version.ToString(3)}?{note}", "Download update",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        string directory = Path.Combine(Path.GetTempPath(), "XivBackup-Update-" + Guid.NewGuid().ToString("N"));
        string? installer = null;
        bool launched = false;
        try
        {
            updateAction.Text = "Cancel download";
            updateMessage.Text = "Downloading update...";
            updateProgress.Visible = true;
            updateBanner.RowStyles[1].Height = UiDrawing.Scale(this, UiLayout.ProgressRowHeight);
            updateProgress.SetFraction(null);
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                if (!installFlow || IsDisposed || token.IsCancellationRequested) return;
                updateMessage.Text = p.TotalBytes is > 0
                    ? $"Downloading update... {Math.Min(100, 100.0 * p.BytesReceived / p.TotalBytes.Value):F0}%"
                    : $"Downloading update... {p.BytesReceived / 1024:N0} KB";
                updateProgress.SetFraction(p.TotalBytes is > 0 ? (double)p.BytesReceived / p.TotalBytes.Value : null);
            });
            installer = await updateChecker.DownloadInstallerAsync(release, directory, progress, token);
            token.ThrowIfCancellationRequested();
            updateProgress.SetState(false, isComplete: true);
            updateAction.Text = "Download and install";
            updateMessage.Text = $"XivBackup {release.Version.ToString(3)} is ready to install.";
            if (MessageBox.Show(this, "Launch the installer now? XivBackup will close.", "Install update",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (active is not null || closing) return;
            if (!startInstaller(installer)) throw new InvalidOperationException("The installer could not be started.");
            launched = true;
            closeAfterUpdate = true;
        }
        finally
        {
            if (!launched)
            {
                try
                {
                    if (installer is not null) File.Delete(installer);
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        updateCancellation?.Cancel();
        updateHttpClient?.Dispose();
        base.OnFormClosed(e);
    }
}
