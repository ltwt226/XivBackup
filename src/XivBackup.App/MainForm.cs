using System.Diagnostics;
using System.Windows.Forms.Automation;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed partial class MainForm : Form
{
    readonly BackupConfig config;
    readonly BackupService service;
    readonly string dataDir;
    readonly TextBox mods = new(), launcher = new(), justBackup = new(), archive = new(), output = new();
    readonly OptionCheckBox includeMods = new() { Text = "Mod manifest", Detail = "mods.md and mods.json" };
    readonly OptionCheckBox includePenumbra = new() { Text = "Penumbra state", Detail = "Collections and settings" };
    readonly OptionCheckBox includeOrphans = new() { Text = "Orphaned entries", Detail = "Include uninstalled mods", Indented = true };
    readonly OptionCheckBox includeJustBackup = new() { Text = "JustBackup archive", Detail = "Latest .zip or .7z" };
    readonly OptionCheckBox includeDalamud = new() { Text = "Dalamud settings", Detail = "dalamudConfig.json" };
    readonly ThemeButton theme = new() { Tag = "theme", Anchor = AnchorStyles.Right, Size = new(136, 38) };
    readonly ThemeButton run = new() { Text = "Create Backup", Tag = "primary", Icon = ButtonIcon.Backup, Dock = DockStyle.Fill };
    readonly ThemeButton openOutput = new() { Text = "Open Output", Dock = DockStyle.Fill };
    readonly ThemeButton openLog = new() { Text = "Open Log", Dock = DockStyle.Fill, Enabled = false };
    readonly Label status = new() { Text = "Ready to back up.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, LiveSetting = AutomationLiveSetting.Polite, Font = new("Segoe UI Semibold", 10) };
    readonly StatusMark statusMark = new() { Dock = DockStyle.Fill };
    readonly ThemeProgressBar progress = new() { Dock = DockStyle.Fill, Height = 6, AccessibleName = "Backup progress" };
    readonly ThemedLogTextBox log = new() { Tag = "log", AccessibleName = "Activity log output", BorderStyle = BorderStyle.None, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.None, Dock = DockStyle.Fill, Font = new("Consolas", 9) };
    string statusKind = "Ready", lastLog = "", lastZip = "";
    ThemePalette palette;
    CancellationTokenSource? cancellation;
    Task<BackupResult>? active;
    bool closing, allowClose;

    public MainForm(BackupConfig config, BackupService service, string dataDir, UpdateChecker? checker = null,
        Version? currentVersion = null, Func<string, bool>? launchInstaller = null, Func<bool?>? isWindowsDark = null)
    {
        this.config = config; this.service = service; this.dataDir = dataDir;
        InitializeUpdateServices(checker, currentVersion, launchInstaller);
        var readWindowsTheme = isWindowsDark ?? new Func<bool?>(WindowsTheme.IsDarkAppTheme);
        palette = ThemePalette.For(ThemeResolver.Resolve(config.Theme, readWindowsTheme));
        Text = "XivBackup"; ClientSize = new(1080, 760); MinimumSize = new(920, 720);
        StartPosition = FormStartPosition.CenterScreen; Font = new("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Font;

        var root = Grid(1, 5); root.Dock = DockStyle.Fill; root.Padding = new(24, 12, 24, 20);
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[] { 72, 0, 366, 66 }) root.RowStyles.Add(new(SizeType.Absolute, height));
        root.RowStyles.Add(new(SizeType.Percent, 100)); Controls.Add(root);

        var header = Grid(4, 1); header.Dock = DockStyle.Fill;
        header.ColumnStyles.Add(new(SizeType.Absolute, 64)); header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 150)); header.ColumnStyles.Add(new(SizeType.Absolute, 140)); header.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(header, 0, 0);
        header.Controls.Add(new BrandMark { Size = new(48, 48), Anchor = AnchorStyles.Left, Margin = Padding.Empty }, 0, 0);
        var brand = Grid(1, 2); brand.Dock = DockStyle.Fill; brand.Margin = new(0, 5, 0, 7);
        brand.ColumnStyles.Add(new(SizeType.Percent, 100)); brand.RowStyles.Add(new(SizeType.Absolute, 36)); brand.RowStyles.Add(new(SizeType.Percent, 100));
        header.Controls.Add(brand, 1, 0);
        brand.Controls.Add(new Label { Text = "XivBackup", Font = new("Segoe UI Semibold", 22), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
        brand.Controls.Add(new Label { Text = "Final Fantasy XIV  /  Backup workspace", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 1);
        theme.Margin = Padding.Empty; header.Controls.Add(theme, 3, 0);
        InitializeUpdateControls(header, root);

        var workspace = Grid(2, 1); workspace.Dock = DockStyle.Fill;
        workspace.ColumnStyles.Add(new(SizeType.Percent, 62)); workspace.ColumnStyles.Add(new(SizeType.Percent, 38));
        workspace.RowStyles.Add(new(SizeType.Percent, 100)); root.Controls.Add(workspace, 0, 2);
        var paths = Card(workspace, 0, 0, "Backup locations", new(0, 0, 8, 0));
        paths.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) paths.RowStyles.Add(new(SizeType.Percent, 20));
        PathRow(paths, 0, "Mods folder", mods, config.ModsDir);
        PathRow(paths, 1, "XIVLauncher folder", launcher, config.XIVLauncherDir);
        PathRow(paths, 2, "JustBackup folder", justBackup, config.JustBackupDir);
        PathRow(paths, 3, "Archive override (once)", archive, "", true);
        PathRow(paths, 4, "Output folder", output, config.OutputDir);
        var tip = new ToolTip(); tip.SetToolTip(archive, "Optional one-off archive. Leave blank to use the newest archive.");
        Disposed += (_, _) => tip.Dispose();

        var options = Card(workspace, 1, 0, "Backup contents", new(8, 0, 0, 0));
        options.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) options.RowStyles.Add(new(SizeType.Percent, 20));
        AddCheck(options, includeMods, 0, config.IncludeMods);
        AddCheck(options, includeOrphans, 1, config.IncludeOrphans);
        AddCheck(options, includePenumbra, 2, config.IncludePenumbra);
        AddCheck(options, includeJustBackup, 3, config.IncludeJustBackup);
        AddCheck(options, includeDalamud, 4, config.IncludeDalamud);
        includeOrphans.Enabled = includeMods.Checked;
        includeMods.CheckedChanged += (_, _) => includeOrphans.Enabled = includeMods.Checked;

        var actions = Grid(4, 1); actions.Dock = DockStyle.Fill; actions.Margin = new(0, 10, 0, 10);
        actions.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (int width in new[] { 112, 100, 158 }) actions.ColumnStyles.Add(new(SizeType.Absolute, width));
        actions.RowStyles.Add(new(SizeType.Percent, 100)); root.Controls.Add(actions, 0, 3);
        var feedback = Grid(2, 2); feedback.Dock = DockStyle.Fill; feedback.Margin = new(0, 0, 16, 0);
        feedback.ColumnStyles.Add(new(SizeType.Absolute, 16)); feedback.ColumnStyles.Add(new(SizeType.Percent, 100));
        feedback.RowStyles.Add(new(SizeType.Percent, 100)); feedback.RowStyles.Add(new(SizeType.Absolute, 6));
        status.Margin = Padding.Empty; statusMark.Margin = Padding.Empty; progress.Margin = Padding.Empty;
        feedback.Controls.Add(statusMark, 0, 0); feedback.Controls.Add(status, 1, 0);
        feedback.Controls.Add(progress, 0, 1); feedback.SetColumnSpan(progress, 2); actions.Controls.Add(feedback, 0, 0);
        foreach (var (button, col) in new[] { (openOutput, 1), (openLog, 2), (run, 3) })
        { button.Margin = new(6, 2, 0, 2); actions.Controls.Add(button, col, 0); }

        var activity = Card(root, 0, 4, "Activity log", Padding.Empty);
        activity.RowCount = 1;
        activity.ColumnStyles.Add(new(SizeType.Percent, 100)); activity.RowStyles.Add(new(SizeType.Percent, 100));
        var logFrame = new RoundedSurface { Tag = "logframe", CornerRadius = 9, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(12, 10, 10, 10) };
        activity.Controls.Add(logFrame, 0, 0);
        var logLayout = Grid(2, 1); logLayout.Tag = "loglayout"; logLayout.Dock = DockStyle.Fill;
        logLayout.ColumnStyles.Add(new(SizeType.Percent, 100)); logLayout.ColumnStyles.Add(new(SizeType.Absolute, 12));
        logLayout.RowStyles.Add(new(SizeType.Percent, 100)); logFrame.Controls.Add(logLayout);
        logLayout.Controls.Add(log, 0, 0); logLayout.Controls.Add(new LogScrollBar(log) { Dock = DockStyle.Fill, Margin = Padding.Empty }, 1, 0);
        theme.Click += (_, _) => ToggleTheme();
        run.Click += async (_, _) => await RunBackup();
        openOutput.Click += (_, _) =>
        {
            if (File.Exists(lastZip))
            {
                var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                start.ArgumentList.Add("/select," + lastZip);
                try { Process.Start(start); }
                catch (System.ComponentModel.Win32Exception ex) { MessageBox.Show(this, ex.Message, "XivBackup"); }
            }
            else
            {
                var path = output.Text.Trim();
                if (string.IsNullOrWhiteSpace(path)) { MessageBox.Show(this, "Choose an output folder first.", "XivBackup"); return; }
                try { Directory.CreateDirectory(path); OpenPath(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                { MessageBox.Show(this, ex.Message, "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        };
        openLog.Click += (_, _) => OpenPath(lastLog);
        FormClosing += OnClosing;
        ApplyTheme();
    }

    static TableLayoutPanel Grid(int cols, int rows) => new() { ColumnCount = cols, RowCount = rows, GrowStyle = TableLayoutPanelGrowStyle.FixedSize, Margin = Padding.Empty };
    static TableLayoutPanel Card(TableLayoutPanel parent, int column, int row, string title, Padding margin)
    {
        var card = new RoundedSurface { Tag = "card", Dock = DockStyle.Fill, Margin = margin, Padding = new(18, 12, 18, 16) };
        parent.Controls.Add(card, column, row);
        var layout = Grid(1, 2); layout.Tag = "cardbody"; layout.Dock = DockStyle.Fill;
        layout.ColumnStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.Absolute, 38)); layout.RowStyles.Add(new(SizeType.Percent, 100));
        card.Controls.Add(layout);
        layout.Controls.Add(new Label { Text = title, Font = new("Segoe UI Semibold", 14), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
        var body = Grid(1, 5); body.Tag = "cardbody"; body.Dock = DockStyle.Fill; layout.Controls.Add(body, 0, 1);
        return body;
    }
    static void PathRow(TableLayoutPanel grid, int row, string label, TextBox box, string value, bool file = false)
    {
        var rowLayout = Grid(1, 2); rowLayout.Tag = "cardbody"; rowLayout.Dock = DockStyle.Fill; rowLayout.Margin = new(0, 0, 0, 4);
        rowLayout.ColumnStyles.Add(new(SizeType.Percent, 100)); rowLayout.RowStyles.Add(new(SizeType.Absolute, 20)); rowLayout.RowStyles.Add(new(SizeType.Percent, 100));
        grid.Controls.Add(rowLayout, 0, row);
        rowLayout.Controls.Add(new Label { Text = label, Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
        var fields = Grid(2, 1); fields.Tag = "cardbody"; fields.Dock = DockStyle.Fill;
        fields.ColumnStyles.Add(new(SizeType.Percent, 100)); fields.ColumnStyles.Add(new(SizeType.Absolute, 90)); fields.RowStyles.Add(new(SizeType.Percent, 100));
        rowLayout.Controls.Add(fields, 0, 1);
        var frame = new RoundedSurface { Tag = "input", CornerRadius = 8, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(10, 7, 10, 5) };
        fields.Controls.Add(frame, 0, 0);
        box.Text = value; box.AccessibleName = label; box.BorderStyle = BorderStyle.None; box.Dock = DockStyle.Fill; box.Margin = Padding.Empty;
        frame.Controls.Add(box);
        box.GotFocus += (_, _) => { frame.Highlighted = true; frame.Invalidate(); };
        box.LostFocus += (_, _) => { frame.Highlighted = false; frame.Invalidate(); };
        var browse = new ThemeButton { Text = "Browse", Icon = ButtonIcon.Folder, AccessibleName = "Browse " + label, Dock = DockStyle.Fill, Margin = new(6, 0, 0, 0) };
        browse.Click += (_, _) =>
        {
            if (file)
            {
                using var dialog = new OpenFileDialog { Filter = "Backup archives (*.7z;*.zip)|*.7z;*.zip|All files (*.*)|*.*" };
                if (dialog.ShowDialog() == DialogResult.OK) box.Text = dialog.FileName;
            }
            else
            {
                using var dialog = new FolderBrowserDialog { SelectedPath = box.Text };
                if (dialog.ShowDialog() == DialogResult.OK) box.Text = dialog.SelectedPath;
            }
        };
        fields.Controls.Add(browse, 1, 0);
    }
    static void AddCheck(TableLayoutPanel grid, OptionCheckBox box, int row, bool value)
    {
        box.Checked = value; box.Dock = DockStyle.Fill; box.Margin = new(0, 1, 0, 1);
        box.Font = new("Segoe UI Semibold", 10); box.AccessibleDescription = box.Detail;
        grid.Controls.Add(box, 0, row);
    }

    void ApplyTheme()
    {
        ThemeApplier.Apply(this, palette);
        theme.Text = palette.Name == "Dark" ? "Light mode" : "Dark mode";
        theme.Icon = palette.Name == "Dark" ? ButtonIcon.Sun : ButtonIcon.Moon;
        theme.Invalidate();
        ThemeApplier.Status(status, statusMark, palette, statusKind);
        ThemeApplier.TitleBar(this, palette.Name == "Dark");
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ThemeApplier.TitleBar(this, palette?.Name == "Dark"); }
    void ToggleTheme()
    {
        config.Theme = ThemeResolver.Toggle(palette.Name);
        palette = ThemePalette.For(config.Theme); ApplyTheme();
        try { var saved = ConfigStore.Load(dataDir); saved.Theme = config.Theme; ConfigStore.Save(dataDir, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.AppendText($"[WARN] Cannot save theme: {ex.Message}\r\n"); }
    }
    void SetStatus(string kind, string message) { statusKind = kind; status.Text = message; ThemeApplier.Status(status, statusMark, palette, kind); }
    BackupConfig ReadConfig() => new()
    {
        ModsDir = mods.Text.Trim(), XIVLauncherDir = launcher.Text.Trim(), JustBackupDir = justBackup.Text.Trim(),
        OutputDir = output.Text.Trim(), LogDir = config.LogDir, Theme = config.Theme,
        IncludeMods = includeMods.Checked, IncludePenumbra = includePenumbra.Checked, IncludeOrphans = includeOrphans.Checked,
        IncludeJustBackup = includeJustBackup.Checked, IncludeDalamud = includeDalamud.Checked
    };
    async Task RunBackup()
    {
        if (active is not null || installFlow || closing) return;
        var snapshot = ReadConfig();
        try { ConfigStore.Save(dataDir, snapshot); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, "Cannot save settings", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        log.Clear(); lastLog = lastZip = ""; openLog.Enabled = false; run.Enabled = false;
        progress.SetState(true); SetStatus("Running", "Starting backup...");
        cancellation = new();
        var updates = new Progress<BackupProgress>(p => { if (active is not null) SetStatus("Running", p.Message); });
        var lines = new Progress<string>(line => log.AppendText(line + Environment.NewLine));
        var token = cancellation.Token; var overrideFile = archive.Text.Trim();
        try
        {
            active = Task.Run(() => service.RunAsync(snapshot, overrideFile, updates, token, line => ((IProgress<string>)lines).Report(line)), token);
            RefreshUpdateActions();
            var result = await active;
            lastLog = result.LogPath ?? ""; lastZip = result.ZipPath ?? "";
            progress.SetState(false, result.ExitCode != 2);
            SetStatus(result.Status, result.SummaryMessage);
        }
        catch (BackupCanceledException ex) { lastLog = ex.LogPath ?? ""; SetStatus("Warnings", "Backup canceled."); }
        catch (OperationCanceledException) { SetStatus("Warnings", "Backup canceled."); }
        catch (Exception ex) { SetStatus("Failed", ex.Message); log.AppendText("[ERROR] " + ex.Message + Environment.NewLine); }
        finally
        {
            active = null; cancellation.Dispose(); cancellation = null;
            if (progress.Running) progress.SetState(false);
            RefreshUpdateActions(); openLog.Enabled = File.Exists(lastLog);
        }
    }
    async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose || (active is null && updateWork is null)) return;
        e.Cancel = true;
        if (closing) return;
        if (active is not null && MessageBox.Show(this, "A backup is running. Cancel it and close?", "XivBackup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        closing = true; cancellation?.Cancel(); updateCancellation?.Cancel();
        try { if (active is not null) await active; } catch (Exception) { }
        try { if (updateWork is not null) await updateWork; } catch (Exception) { }
        allowClose = true; BeginInvoke(Close);
    }
    void OpenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (Directory.Exists(path) || File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        { MessageBox.Show(this, ex.Message, "XivBackup", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
