using System.Diagnostics;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed class MainForm : Form
{
    readonly BackupConfig config;
    readonly BackupService service;
    readonly string dataDir;
    readonly TextBox mods = new(), launcher = new(), justBackup = new(), archive = new(), output = new();
    readonly CheckBox includeMods = new() { Text = "Mod manifest (mods.md + mods.json)" };
    readonly CheckBox includePenumbra = new() { Text = "Penumbra state (collections & config)" };
    readonly CheckBox includeOrphans = new() { Text = "Orphaned Penumbra entries (uninstalled mods)" };
    readonly CheckBox includeJustBackup = new() { Text = "Latest JustBackup archive" };
    readonly CheckBox includeDalamud = new() { Text = "Dalamud config (dalamudConfig.json)" };
    readonly ThemeButton theme = new() { Tag = "theme", Dock = DockStyle.Fill };
    readonly ThemeButton run = new() { Text = "Create Backup", Tag = "primary", Dock = DockStyle.Fill };
    readonly ThemeButton openOutput = new() { Text = "Open Output", Dock = DockStyle.Fill };
    readonly ThemeButton openLog = new() { Text = "Open Log", Dock = DockStyle.Fill, Enabled = false };
    readonly Label status = new() { Text = "Ready.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new(12, 0, 12, 0) };
    readonly ThemeProgressBar progress = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 14 };
    readonly TextBox log = new() { Tag = "log", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new("Consolas", 9) };
    string statusKind = "Ready", lastLog = "", lastZip = "";
    ThemePalette palette;
    CancellationTokenSource? cancellation;
    Task<BackupResult>? active;
    bool closing, allowClose;

    public MainForm(BackupConfig config, BackupService service, string dataDir)
    {
        this.config = config; this.service = service; this.dataDir = dataDir;
        palette = ThemePalette.For(config.Theme);
        Text = "XivBackup"; ClientSize = new(860, 760); MinimumSize = new(800, 700);
        StartPosition = FormStartPosition.CenterScreen; Font = new("Segoe UI", 9);
        AutoScaleMode = AutoScaleMode.Font;

        var root = Grid(1, 6);
        root.Dock = DockStyle.Fill; root.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var h in new[] { 86, 252, 146, 58, 48 }) root.RowStyles.Add(new(SizeType.Absolute, h));
        root.RowStyles.Add(new(SizeType.Percent, 100)); Controls.Add(root);

        var header = Grid(3, 1); header.Tag = "header"; header.Dock = DockStyle.Fill;
        header.ColumnStyles.Add(new(SizeType.Absolute, 6)); header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 156)); header.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(header, 0, 0);
        header.Controls.Add(new Panel { Tag = "stripe", Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        var brand = Grid(1, 2); brand.Tag = "header"; brand.Dock = DockStyle.Fill; brand.Padding = new(18, 5, 0, 5);
        brand.ColumnStyles.Add(new(SizeType.Percent, 100)); brand.RowStyles.Add(new(SizeType.Absolute, 43)); brand.RowStyles.Add(new(SizeType.Percent, 100));
        header.Controls.Add(brand, 1, 0);
        brand.Controls.Add(new Label { Text = "XivBackup", Tag = "title", Font = new("Segoe UI Semibold", 23), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        brand.Controls.Add(new Label { Text = "Final Fantasy XIV backup workspace", Tag = "subtitle", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        theme.Margin = new(0, 22, 24, 22); header.Controls.Add(theme, 2, 0);

        var paths = Section(root, 1, "Backup locations", 3, 5);
        paths.ColumnStyles.Add(new(SizeType.Absolute, 164)); paths.ColumnStyles.Add(new(SizeType.Percent, 100)); paths.ColumnStyles.Add(new(SizeType.Absolute, 84));
        for (int i = 0; i < 5; i++) paths.RowStyles.Add(new(SizeType.Percent, 20));
        PathRow(paths, 0, "Mods folder", mods, config.ModsDir);
        PathRow(paths, 1, "XIVLauncher folder", launcher, config.XIVLauncherDir);
        PathRow(paths, 2, "JustBackup folder", justBackup, config.JustBackupDir);
        PathRow(paths, 3, "Archive override (once)", archive, "", true);
        PathRow(paths, 4, "Output folder", output, config.OutputDir);
        var tip = new ToolTip(); tip.SetToolTip(archive, "Optional one-off archive. Leave blank to use the newest archive.");
        Disposed += (_, _) => tip.Dispose();

        var options = Section(root, 2, "Backup contents", 2, 3);
        options.ColumnStyles.Add(new(SizeType.Percent, 55)); options.ColumnStyles.Add(new(SizeType.Percent, 45));
        for (int i = 0; i < 3; i++) options.RowStyles.Add(new(SizeType.Percent, 33.333f));
        AddCheck(options, includeMods, 0, 0, config.IncludeMods);
        AddCheck(options, includePenumbra, 0, 1, config.IncludePenumbra);
        AddCheck(options, includeOrphans, 0, 2, config.IncludeOrphans); includeOrphans.Margin = new(16, 0, 0, 0);
        AddCheck(options, includeJustBackup, 1, 0, config.IncludeJustBackup);
        AddCheck(options, includeDalamud, 1, 1, config.IncludeDalamud);
        includeOrphans.Enabled = includeMods.Checked;
        includeMods.CheckedChanged += (_, _) => includeOrphans.Enabled = includeMods.Checked;

        var actions = Grid(4, 1); actions.Dock = DockStyle.Fill; actions.Margin = new(24, 10, 24, 0);
        foreach (int width in new[] { 156, 112, 100 }) actions.ColumnStyles.Add(new(SizeType.Absolute, width));
        actions.ColumnStyles.Add(new(SizeType.Percent, 100)); actions.RowStyles.Add(new(SizeType.Percent, 100)); root.Controls.Add(actions, 0, 3);
        foreach (var (button, col) in new[] { (run, 0), (openOutput, 1), (openLog, 2) })
        { button.Margin = new(0, 0, 10, 0); actions.Controls.Add(button, col, 0); }
        progress.Margin = new(12, 0, 0, 0); actions.Controls.Add(progress, 3, 0);
        status.Margin = new(24, 8, 24, 0); root.Controls.Add(status, 0, 4);
        var activity = Grid(1, 2); activity.Dock = DockStyle.Fill; activity.Margin = new(24, 8, 24, 20);
        activity.ColumnStyles.Add(new(SizeType.Percent, 100)); activity.RowStyles.Add(new(SizeType.Absolute, 32)); activity.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(activity, 0, 5);
        activity.Controls.Add(new Label { Text = "Activity log", Font = new("Segoe UI Semibold", 12), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
        activity.Controls.Add(log, 0, 1);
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
    static TableLayoutPanel Section(TableLayoutPanel root, int row, string title, int cols, int rows)
    {
        var section = Grid(1, 2); section.Tag = "section"; section.BorderStyle = BorderStyle.FixedSingle;
        section.Padding = new(16, 8, 16, 10); section.Margin = new(24, 12, 24, 0); section.Dock = DockStyle.Fill;
        section.ColumnStyles.Add(new(SizeType.Percent, 100)); section.RowStyles.Add(new(SizeType.Absolute, 32)); section.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(section, 0, row);
        section.Controls.Add(new Label { Text = title, Font = new("Segoe UI Semibold", 12), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var body = Grid(cols, rows); body.Tag = "section"; body.Dock = DockStyle.Fill; section.Controls.Add(body, 0, 1);
        return body;
    }
    static void PathRow(TableLayoutPanel grid, int row, string label, TextBox box, string value, bool file = false)
    {
        grid.Controls.Add(new Label { Text = label, Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, row);
        box.Text = value; box.Anchor = AnchorStyles.Left | AnchorStyles.Right; box.Margin = new(0, 3, 10, 3); grid.Controls.Add(box, 1, row);
        var browse = new ThemeButton { Text = "Browse", Dock = DockStyle.Fill, Margin = new(0, 3, 0, 3) };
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
        grid.Controls.Add(browse, 2, row);
    }
    static void AddCheck(TableLayoutPanel grid, CheckBox box, int col, int row, bool value)
    { box.Checked = value; box.Dock = DockStyle.Fill; box.Margin = Padding.Empty; grid.Controls.Add(box, col, row); }

    void ApplyTheme()
    {
        ThemeApplier.Apply(this, palette);
        theme.Text = palette.Name == "Dark" ? "Light mode" : "Dark mode";
        ThemeApplier.Status(status, palette, statusKind);
        ThemeApplier.TitleBar(this, palette.Name == "Dark");
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ThemeApplier.TitleBar(this, palette?.Name == "Dark"); }
    void ToggleTheme()
    {
        config.Theme = palette.Name == "Dark" ? "Light" : "Dark";
        palette = ThemePalette.For(config.Theme); ApplyTheme();
        try { var saved = ConfigStore.Load(dataDir); saved.Theme = config.Theme; ConfigStore.Save(dataDir, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.AppendText($"[WARN] Cannot save theme: {ex.Message}\r\n"); }
    }
    void SetStatus(string kind, string message) { statusKind = kind; status.Text = message; ThemeApplier.Status(status, palette, kind); }
    BackupConfig ReadConfig() => new()
    {
        ModsDir = mods.Text.Trim(), XIVLauncherDir = launcher.Text.Trim(), JustBackupDir = justBackup.Text.Trim(),
        OutputDir = output.Text.Trim(), LogDir = config.LogDir, Theme = config.Theme,
        IncludeMods = includeMods.Checked, IncludePenumbra = includePenumbra.Checked, IncludeOrphans = includeOrphans.Checked,
        IncludeJustBackup = includeJustBackup.Checked, IncludeDalamud = includeDalamud.Checked
    };
    async Task RunBackup()
    {
        if (active is not null) return;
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
            var result = await active;
            lastLog = result.LogPath ?? ""; lastZip = result.ZipPath ?? "";
            progress.SetState(false, result.ExitCode != 2);
            SetStatus(result.Status, result.SummaryMessage);
        }
        catch (OperationCanceledException) { SetStatus("Warnings", "Backup canceled."); }
        catch (Exception ex) { SetStatus("Failed", ex.Message); log.AppendText("[ERROR] " + ex.Message + Environment.NewLine); }
        finally
        {
            active = null; cancellation.Dispose(); cancellation = null;
            if (progress.Running) progress.SetState(false);
            run.Enabled = true; openLog.Enabled = File.Exists(lastLog);
        }
    }
    async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose || active is null) return;
        e.Cancel = true;
        if (closing) return;
        if (MessageBox.Show(this, "A backup is running. Cancel it and close?", "XivBackup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        closing = true; cancellation?.Cancel();
        try { await active; } catch (Exception) { }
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
