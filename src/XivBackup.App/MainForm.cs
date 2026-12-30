using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms.Automation;
using XivBackup.Core;

namespace XivBackup.App;

internal sealed partial class MainForm : Form
{
    readonly BackupConfig config;
    readonly BackupService service;
    readonly string dataDir;
    readonly int systemDpi;
    UiFonts fonts;
    readonly Icon appIcon;
    readonly List<(Control Control, UiFontRole Role)> fontBindings = [];
    readonly ToolTip tips = new();
    readonly TableLayoutPanel shellLayout;
    readonly TableLayoutPanel rootLayout;
    readonly TableLayoutPanel feedback;
    readonly TextBox mods = new(), launcher = new(), justBackup = new(), archive = new(), output = new();
    readonly OptionCheckBox includeMods = new() { Text = "Mod manifest", Detail = "mods.md, mods.json and mods.html", ConnectorBelow = true };
    readonly OptionCheckBox includePenumbra = new() { Text = "Penumbra state", Detail = "Collections and settings" };
    readonly OptionCheckBox includeOrphans = new() { Text = "Orphaned entries", Detail = "Include uninstalled mods", Indented = true, ConnectorFromAbove = true };
    readonly OptionCheckBox includeJustBackup = new() { Text = "JustBackup archive", Detail = "Latest .zip or .7z" };
    readonly OptionCheckBox includeDalamud = new() { Text = "Dalamud settings", Detail = "dalamudConfig.json" };
    readonly OptionCheckBox encryptBackup = new() { Text = "Encrypt backup", Detail = "Password-protected (AES-256-GCM)" };
    readonly ThemeButton theme = new() { Tag = "theme", Dock = DockStyle.Fill, Margin = new(0, 8, 0, 8), AccessibleName = "Switch theme" };
    readonly ThemeButton viewZoom = new() { Dock = DockStyle.Fill, Margin = new(0, 8, 8, 8) };
    readonly ViewZoomMenu zoomMenu;
    readonly ThemeButton run = new() { Text = "Create Backup", Tag = "primary", Icon = ButtonIcon.Backup, Dock = DockStyle.Fill };
    readonly ThemeButton compareRestore = new() { Text = "Compare / Restore", Dock = DockStyle.Fill, AccessibleName = "Compare and restore from a backup" };
    readonly ThemeButton openOutput = new() { Text = "Open Output", Dock = DockStyle.Fill };
    readonly ThemeButton openLog = new() { Text = "Open Log", Dock = DockStyle.Fill, Enabled = false };
    readonly Label status = new() { Text = "Ready to back up.", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, LiveSetting = AutomationLiveSetting.Polite };
    readonly StatusMark statusMark = new() { Dock = DockStyle.Fill };
    readonly ThemeProgressBar progress = new() { Dock = DockStyle.Fill, Height = 4, AccessibleName = "Backup progress", Visible = false };
    readonly ThemedLogTextBox log = new() { Tag = "log", AccessibleName = "Activity log output", BorderStyle = BorderStyle.None, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.None, Dock = DockStyle.Fill };
    readonly ThemeButton activityToggle = new() { Text = "Show", Dock = DockStyle.Fill };
    readonly Label activityHint = new() { Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = new(8, 0, 8, 0) };
    readonly TableLayoutPanel activityLayout;
    readonly TableLayoutPanel logLayout;
    TableLayoutPanel? activityBody;
    string statusKind = "Ready", lastLog = "", lastZip = "";
    ThemePalette palette;
    int zoomPercent;
    RoundedSurface? activityPanel;
    UiMotionHandle? layoutMotion;
    Action? layoutCancelCleanup;
    UiMotionHandle? viewMotion;
    UiMotionOverlay? viewOverlay;
    bool noticeTargetVisible;
    CancellationTokenSource? cancellation;
    Task<BackupResult>? active;
    bool closing, allowClose, activityExpanded;

    internal int ZoomPercent => zoomPercent;
    internal double ZoomFactor => zoomPercent / 100.0;
    internal bool IsAnimatingLayout => layoutMotion is { Done: false };
    internal bool IsAnimatingViewTransition => viewMotion is { Done: false };
    internal bool HasViewOverlay => viewOverlay is not null;

    public MainForm(BackupConfig config, BackupService service, string dataDir, UpdateChecker? checker = null,
        Version? currentVersion = null, Func<string, bool>? launchInstaller = null, Func<bool?>? isWindowsDark = null,
        int? systemDpiOverride = null)
    {
        this.config = config; this.service = service; this.dataDir = dataDir;
        systemDpi = systemDpiOverride is > 0 ? systemDpiOverride.Value : WindowsDpi.SystemDpi();
        zoomPercent = BackupConfig.NormalizeZoomPercent(config.ZoomPercent);
        config.ZoomPercent = zoomPercent;
        fonts = new UiFonts(UiFonts.PointScale(zoomPercent, DeviceDpi, systemDpi));
        InitializeUpdateServices(checker, currentVersion, launchInstaller);
        var readWindowsTheme = isWindowsDark ?? new Func<bool?>(WindowsTheme.IsDarkAppTheme);
        palette = ThemePalette.For(ThemeResolver.Resolve(config.Theme, readWindowsTheme));
        appIcon = AppIcon.Load();
        Icon = appIcon;
        Text = "XivBackup"; ClientSize = new(1080, 760); MinimumSize = new(920, 720);
        StartPosition = FormStartPosition.CenterScreen;
        SuspendLayout();
        BindFont(this, UiFontRole.Body);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF((float)(96.0 / ZoomFactor), (float)(96.0 / ZoomFactor));
        zoomMenu = new ViewZoomMenu(palette, zoomPercent);
        zoomMenu.ZoomSelected += SetZoomPercent;
        BindFont(zoomMenu, UiFontRole.Body);
        BindFont(viewZoom, UiFontRole.BodyStrong);
        zoomMenu.ApplyScale(ZoomFactor);
        zoomMenu.Closed += (_, e) =>
        {
            if (!closing && e.CloseReason is ToolStripDropDownCloseReason.ItemClicked or ToolStripDropDownCloseReason.Keyboard)
                viewZoom.Focus();
        };

        shellLayout = Grid(3, 1); shellLayout.Dock = DockStyle.Fill; shellLayout.Padding = new(24, 16, 24, 16);
        shellLayout.ColumnStyles.Add(new(SizeType.Percent, 50));
        shellLayout.ColumnStyles.Add(new(SizeType.Absolute, 0));
        shellLayout.ColumnStyles.Add(new(SizeType.Percent, 50));
        shellLayout.RowStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(shellLayout);

        rootLayout = Grid(1, 6); rootLayout.Dock = DockStyle.Fill; rootLayout.Margin = Padding.Empty; rootLayout.Padding = Padding.Empty;
        rootLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        rootLayout.RowStyles.Add(new(SizeType.Absolute, 48));
        rootLayout.RowStyles.Add(new(SizeType.Absolute, 0));
        rootLayout.RowStyles.Add(new(SizeType.Absolute, 576));
        rootLayout.RowStyles.Add(new(SizeType.Absolute, 60));
        rootLayout.RowStyles.Add(new(SizeType.Absolute, 44));
        rootLayout.RowStyles.Add(new(SizeType.Percent, 100));
        shellLayout.Controls.Add(rootLayout, 1, 0);

        var header = Grid(5, 1); header.Dock = DockStyle.Fill; header.TabIndex = 0;
        header.ColumnStyles.Add(new(SizeType.Absolute, 48));
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.Absolute, 124));
        header.ColumnStyles.Add(new(SizeType.Absolute, 112));
        header.ColumnStyles.Add(new(SizeType.Absolute, 32));
        header.RowStyles.Add(new(SizeType.Percent, 100));
        rootLayout.Controls.Add(header, 0, 0);
        header.Controls.Add(new BrandMark { Dock = DockStyle.Fill, Margin = new(0, 4, 8, 4) }, 0, 0);
        var brand = Grid(1, 2); brand.Dock = DockStyle.Fill; brand.Margin = new(8, 2, 0, 2);
        brand.ColumnStyles.Add(new(SizeType.Percent, 100));
        brand.RowStyles.Add(new(SizeType.Absolute, 26));
        brand.RowStyles.Add(new(SizeType.Percent, 100));
        header.Controls.Add(brand, 1, 0);
        var brandTitle = new Label { Text = "XivBackup", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(brandTitle, UiFontRole.Title);
        brand.Controls.Add(brandTitle, 0, 0);
        var brandSubtitle = new Label { Text = "Final Fantasy XIV backup workspace", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(brandSubtitle, UiFontRole.Caption);
        brand.Controls.Add(brandSubtitle, 0, 1);
        viewZoom.TabIndex = 1;
        viewZoom.Click += (_, _) => ShowZoomMenu();
        tips.SetToolTip(viewZoom, "Change view zoom");
        header.Controls.Add(viewZoom, 3, 0);
        theme.TabIndex = 2;
        header.Controls.Add(theme, 4, 0);
        InitializeUpdateControls(header, rootLayout);
        checkUpdates.TabIndex = 0;

        var workspace = new RoundedSurface { Tag = "panel", CornerRadius = 6, Dock = DockStyle.Fill, Margin = new(0, 0, 0, 12), Padding = new(16, 8, 16, 8), TabIndex = 2 };
        rootLayout.Controls.Add(workspace, 0, 2);
        var workspaceLayout = Grid(1, 3); workspaceLayout.Tag = "surface"; workspaceLayout.Dock = DockStyle.Fill; workspaceLayout.Margin = Padding.Empty;
        workspaceLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        workspaceLayout.RowStyles.Add(new(SizeType.Percent, 100));
        workspaceLayout.RowStyles.Add(new(SizeType.Absolute, 1));
        workspaceLayout.RowStyles.Add(new(SizeType.Absolute, 46));
        workspace.Controls.Add(workspaceLayout);

        var top = Grid(3, 1); top.Tag = "surface"; top.Dock = DockStyle.Fill; top.Margin = Padding.Empty;
        top.ColumnStyles.Add(new(SizeType.Percent, 58));
        top.ColumnStyles.Add(new(SizeType.Absolute, 1));
        top.ColumnStyles.Add(new(SizeType.Percent, 42));
        top.RowStyles.Add(new(SizeType.Percent, 100));
        workspaceLayout.Controls.Add(top, 0, 0);
        top.Controls.Add(new Panel { Tag = "hairline", Dock = DockStyle.Fill, Margin = Padding.Empty }, 1, 0);

        var leftSection = Grid(1, 2); leftSection.Tag = "surface"; leftSection.Dock = DockStyle.Fill; leftSection.Margin = Padding.Empty; leftSection.Padding = new(0, 0, 16, 0); leftSection.TabIndex = 0;
        leftSection.ColumnStyles.Add(new(SizeType.Percent, 100));
        leftSection.RowStyles.Add(new(SizeType.Absolute, 22));
        leftSection.RowStyles.Add(new(SizeType.Percent, 100));
        top.Controls.Add(leftSection, 0, 0);
        var leftHeading = new Label { Text = "Backup locations", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(leftHeading, UiFontRole.Section);
        leftSection.Controls.Add(leftHeading, 0, 0);
        var leftBody = Grid(1, 4); leftBody.Tag = "surface"; leftBody.Dock = DockStyle.Fill; leftBody.Margin = Padding.Empty; leftBody.TabIndex = 0;
        leftBody.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) leftBody.RowStyles.Add(new(SizeType.Percent, 25));
        leftSection.Controls.Add(leftBody, 0, 1);
        PathRow(leftBody, 0, "Mods folder", mods, config.ModsDir);
        PathRow(leftBody, 1, "XIVLauncher folder", launcher, config.XIVLauncherDir);
        PathRow(leftBody, 2, "JustBackup folder", justBackup, config.JustBackupDir);
        PathRow(leftBody, 3, "Archive override (once)", archive, "", true);
        tips.SetToolTip(archive, "Optional one-off archive. Leave blank to use the newest archive.");

        var rightSection = Grid(1, 2); rightSection.Tag = "surface"; rightSection.Dock = DockStyle.Fill; rightSection.Margin = Padding.Empty; rightSection.Padding = new(16, 0, 0, 0); rightSection.TabIndex = 1;
        rightSection.ColumnStyles.Add(new(SizeType.Percent, 100));
        rightSection.RowStyles.Add(new(SizeType.Absolute, 22));
        rightSection.RowStyles.Add(new(SizeType.Percent, 100));
        top.Controls.Add(rightSection, 2, 0);
        var rightHeading = new Label { Text = "Backup contents", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(rightHeading, UiFontRole.Section);
        rightSection.Controls.Add(rightHeading, 0, 0);
        var options = Grid(1, 6); options.Tag = "surface"; options.Dock = DockStyle.Fill; options.Margin = Padding.Empty; options.TabIndex = 0;
        options.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 6; i++) options.RowStyles.Add(new(SizeType.Percent, 100f / 6));
        rightSection.Controls.Add(options, 0, 1);
        AddCheck(options, includeMods, 0, config.IncludeMods);
        AddCheck(options, includeOrphans, 1, config.IncludeOrphans);
        AddCheck(options, includePenumbra, 2, config.IncludePenumbra);
        AddCheck(options, includeJustBackup, 3, config.IncludeJustBackup);
        AddCheck(options, includeDalamud, 4, config.IncludeDalamud);
        AddCheck(options, encryptBackup, 5, config.EncryptBackups);
        includeMods.CheckedChanged += (_, _) => SyncOrphanOption();
        SyncOrphanOption();

        workspaceLayout.Controls.Add(new Panel { Tag = "hairline", Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 1);
        var destination = Grid(4, 1); destination.Tag = "surface"; destination.Dock = DockStyle.Fill; destination.Margin = Padding.Empty; destination.Padding = new(0, 6, 0, 0); destination.TabIndex = 1;
        destination.ColumnStyles.Add(new(SizeType.Absolute, 104));
        destination.ColumnStyles.Add(new(SizeType.Percent, 100));
        destination.ColumnStyles.Add(new(SizeType.Absolute, 100));
        destination.ColumnStyles.Add(new(SizeType.Absolute, 116));
        destination.RowStyles.Add(new(SizeType.Percent, 100));
        workspaceLayout.Controls.Add(destination, 0, 2);
        var outputLabel = new Label { Text = "Output folder", Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(outputLabel, UiFontRole.Caption);
        destination.Controls.Add(outputLabel, 0, 0);
        var outputFrame = FieldFrame(output, "Output folder");
        output.Text = config.OutputDir;
        outputFrame.Margin = new(8, 4, 0, 4);
        outputFrame.TabIndex = 0;
        destination.Controls.Add(outputFrame, 1, 0);
        var outputBrowse = new ThemeButton { Text = "Browse", Icon = ButtonIcon.Folder, AccessibleName = "Browse Output folder", Dock = DockStyle.Fill, Margin = new(8, 4, 0, 4), TabIndex = 1 };
        BindFont(outputBrowse, UiFontRole.BodyStrong);
        outputBrowse.Click += (_, _) =>
        {
            string before = output.Text;
            BrowseFor(output, file: false);
            if (output.Text != before) RefreshHistoryAfterOutputChange();
        };
        destination.Controls.Add(outputBrowse, 2, 0);
        BindFont(openOutput, UiFontRole.BodyStrong);
        openOutput.AccessibleName = "Open Output"; openOutput.Margin = new(8, 4, 0, 4); openOutput.TabIndex = 2;
        tips.SetToolTip(openOutput, "Open the output folder or select the last backup");
        destination.Controls.Add(openOutput, 3, 0);

        var actions = Grid(3, 1); actions.Dock = DockStyle.Fill; actions.Margin = new(0, 0, 0, 12); actions.TabIndex = 3;
        actions.ColumnStyles.Add(new(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new(SizeType.Absolute, 176));
        actions.ColumnStyles.Add(new(SizeType.Absolute, 156));
        actions.RowStyles.Add(new(SizeType.Percent, 100));
        rootLayout.Controls.Add(actions, 0, 3);
        feedback = Grid(2, 2); feedback.Dock = DockStyle.Fill; feedback.Margin = Padding.Empty;
        feedback.ColumnStyles.Add(new(SizeType.Absolute, 16));
        feedback.ColumnStyles.Add(new(SizeType.Percent, 100));
        feedback.RowStyles.Add(new(SizeType.Percent, 100));
        feedback.RowStyles.Add(new(SizeType.Absolute, 0));
        status.Margin = Padding.Empty; statusMark.Margin = Padding.Empty; progress.Margin = Padding.Empty;
        feedback.Controls.Add(statusMark, 0, 0); feedback.Controls.Add(status, 1, 0);
        feedback.Controls.Add(progress, 0, 1); feedback.SetColumnSpan(progress, 2);
        actions.Controls.Add(feedback, 0, 0);
        BindFont(compareRestore, UiFontRole.BodyStrong);
        compareRestore.Margin = new(16, 6, 0, 6); compareRestore.TabIndex = 0;
        tips.SetToolTip(compareRestore, "Compare a backup ZIP with the current mods and restore Penumbra or Dalamud settings");
        actions.Controls.Add(compareRestore, 1, 0);
        BindFont(run, UiFontRole.BodyStrong);
        run.Margin = new(8, 6, 0, 6); run.TabIndex = 1;
        actions.Controls.Add(run, 2, 0);

        activityPanel = new RoundedSurface { Tag = "panel", CornerRadius = 6, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty, TabIndex = 4 };
        rootLayout.Controls.Add(activityPanel, 0, 4);
        activityLayout = Grid(1, 2); activityLayout.Tag = "surface"; activityLayout.Dock = DockStyle.Fill; activityLayout.Margin = Padding.Empty; activityLayout.TabIndex = 0;
        activityLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        activityLayout.RowStyles.Add(new(SizeType.Absolute, 44));
        activityLayout.RowStyles.Add(new(SizeType.Percent, 100));
        activityLayout.Resize += (_, _) => UpdateActivityRegion();
        activityPanel.Controls.Add(activityLayout);
        var activityHeader = Grid(6, 1); activityHeader.Tag = "surface"; activityHeader.Dock = DockStyle.Fill; activityHeader.Margin = Padding.Empty; activityHeader.Padding = new(16, 0, 8, 0); activityHeader.TabIndex = 0;
        activityHeader.ColumnStyles.Add(new(SizeType.Absolute, 140));
        activityHeader.ColumnStyles.Add(new(SizeType.Percent, 100));
        activityHeader.ColumnStyles.Add(new(SizeType.Absolute, 92));
        activityHeader.ColumnStyles.Add(new(SizeType.Absolute, 92));
        activityHeader.ColumnStyles.Add(new(SizeType.Absolute, 128));
        activityHeader.ColumnStyles.Add(new(SizeType.Absolute, 68));
        activityHeader.RowStyles.Add(new(SizeType.Percent, 100));
        activityLayout.Controls.Add(activityHeader, 0, 0);
        BindFont(activityHeading, UiFontRole.Section);
        activityHeader.Controls.Add(activityHeading, 0, 0);
        activityHeader.Controls.Add(activityHint, 1, 0);
        BindFont(openLog, UiFontRole.BodyStrong);
        openLog.AccessibleName = "Open Log"; openLog.Margin = new(4, 6, 4, 6); openLog.TabIndex = 0;
        activityHeader.Controls.Add(openLog, 2, 0);
        refreshBackups.TabIndex = 1;
        activityHeader.Controls.Add(refreshBackups, 3, 0);
        recentBackupsToggle.TabIndex = 2;
        activityHeader.Controls.Add(recentBackupsToggle, 4, 0);
        BindFont(activityToggle, UiFontRole.BodyStrong);
        activityToggle.AccessibleName = "Show activity log"; activityToggle.Margin = new(4, 6, 4, 6); activityToggle.TabIndex = 3;
        activityHeader.Controls.Add(activityToggle, 5, 0);
        activityBody = Grid(1, 2); activityBody.Tag = "surface"; activityBody.Dock = DockStyle.Fill; activityBody.Margin = Padding.Empty; activityBody.TabIndex = 1;
        activityBody.ColumnStyles.Add(new(SizeType.Percent, 100));
        activityBody.RowStyles.Add(new(SizeType.Absolute, 1));
        activityBody.RowStyles.Add(new(SizeType.Percent, 100));
        activityLayout.Controls.Add(activityBody, 0, 1);
        activityBody.Controls.Add(new Panel { Tag = "hairline", Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        logLayout = Grid(2, 1); logLayout.Tag = "log"; logLayout.Dock = DockStyle.Fill; logLayout.Margin = Padding.Empty; logLayout.Padding = new(12, 8, 6, 8); logLayout.TabIndex = 0;
        logLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        logLayout.ColumnStyles.Add(new(SizeType.Absolute, 12));
        logLayout.RowStyles.Add(new(SizeType.Percent, 100));
        activityBody.Controls.Add(logLayout, 0, 1);
        log.TabIndex = 0;
        logLayout.Controls.Add(log, 0, 0);
        logLayout.Controls.Add(new LogScrollBar(log) { Dock = DockStyle.Fill, Margin = Padding.Empty }, 1, 0);
        InitializeHistoryPanel(activityBody);

        BindFont(status, UiFontRole.BodyStrong);
        BindFont(log, UiFontRole.Log);
        theme.Click += (_, _) => ToggleTheme();
        run.Click += async (_, _) => await RunBackup();
        compareRestore.Click += (_, _) => ShowCompareRestoreDialog();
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
        activityToggle.Click += (_, _) => SetActivityExpanded(!activityExpanded);
        log.TextChanged += (_, _) => UpdateActivityHint();
        Resize += (_, _) => UpdateResponsiveLayout();
        FormClosing += OnClosing;
        UpdateZoomPresentation();
        ResumeLayout(true);
        ApplyTheme();
        SetActivityExpanded(false);
        UpdateActivityRegion();
        UpdateResponsiveLayout();
    }

    static TableLayoutPanel Grid(int cols, int rows) => new() { ColumnCount = cols, RowCount = rows, GrowStyle = TableLayoutPanelGrowStyle.FixedSize, Margin = Padding.Empty };

    void BindFont(Control control, UiFontRole role)
    {
        fontBindings.Add((control, role));
        control.Font = fonts.Get(role);
    }

    void ApplyFonts()
    {
        foreach (var (control, role) in fontBindings) control.Font = fonts.Get(role);
    }

    RoundedSurface FieldFrame(TextBox box, string accessibleName)
    {
        var frame = new RoundedSurface { Tag = "input", CornerRadius = 4, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(8, 6, 8, 5) };
        box.AccessibleName = accessibleName;
        box.BorderStyle = BorderStyle.None;
        box.Dock = DockStyle.Fill;
        box.Margin = Padding.Empty;
        BindFont(box, UiFontRole.Path);
        frame.Controls.Add(box);
        box.GotFocus += (_, _) => { frame.Highlighted = true; frame.Invalidate(); };
        box.LostFocus += (_, _) => { frame.Highlighted = false; frame.Invalidate(); };
        return frame;
    }

    void PathRow(TableLayoutPanel grid, int row, string label, TextBox box, string value, bool file = false)
    {
        var rowLayout = Grid(1, 2); rowLayout.Tag = "surface"; rowLayout.Anchor = AnchorStyles.Left | AnchorStyles.Right; rowLayout.Height = 46; rowLayout.Margin = Padding.Empty; rowLayout.TabIndex = row;
        rowLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
        rowLayout.RowStyles.Add(new(SizeType.Absolute, 16));
        rowLayout.RowStyles.Add(new(SizeType.Percent, 100));
        grid.Controls.Add(rowLayout, 0, row);
        var rowLabel = new Label { Text = label, Tag = "muted", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        BindFont(rowLabel, UiFontRole.Caption);
        rowLayout.Controls.Add(rowLabel, 0, 0);
        var fields = Grid(2, 1); fields.Tag = "surface"; fields.Dock = DockStyle.Fill; fields.Margin = Padding.Empty; fields.TabIndex = 0;
        fields.ColumnStyles.Add(new(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new(SizeType.Absolute, 88));
        fields.RowStyles.Add(new(SizeType.Percent, 100));
        rowLayout.Controls.Add(fields, 0, 1);
        var frame = FieldFrame(box, label);
        box.Text = value;
        fields.Controls.Add(frame, 0, 0);
        var browse = new ThemeButton { Text = "Browse", Icon = ButtonIcon.Folder, AccessibleName = "Browse " + label, Dock = DockStyle.Fill, Margin = new(8, 0, 0, 0), TabIndex = 1 };
        BindFont(browse, UiFontRole.BodyStrong);
        browse.Click += (_, _) => BrowseFor(box, file);
        fields.Controls.Add(browse, 1, 0);
    }

    void AddCheck(TableLayoutPanel grid, OptionCheckBox box, int row, bool value)
    {
        box.Checked = value; box.Dock = DockStyle.Fill; box.Margin = Padding.Empty; box.TabIndex = row;
        BindFont(box, UiFontRole.BodyStrong); box.AccessibleDescription = box.Detail;
        grid.Controls.Add(box, 0, row);
    }

    static void BrowseFor(TextBox box, bool file)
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
    }

    void SyncOrphanOption()
    {
        includeOrphans.Enabled = includeMods.Checked;
        includeOrphans.Detail = includeMods.Checked ? "Include uninstalled mods" : "Requires Mod manifest";
        includeOrphans.AccessibleDescription = includeOrphans.Detail;
        includeOrphans.Invalidate();
    }

    void ShowBackupProgress(bool visible)
    {
        progress.Visible = visible;
        feedback.RowStyles[1].Height = visible ? UiDrawing.Scale(this, UiLayout.ProgressRowHeight) : 0;
    }

    void SetActivityExpanded(bool expanded)
    {
        bool changed = activityExpanded != expanded;
        activityExpanded = expanded;
        UpdateTogglePresentation();
        UpdateActivityHint();
        if (!changed)
        {
            if (viewMotion is null) UpdateResponsiveLayout();
            return;
        }
        if (expanded && activityBody is not null) activityBody.Visible = true;
        AnimateLayoutTo(noticeTargetVisible, noticeTargetVisible ? UiDrawing.Scale(this, UiLayout.NoticeRowHeight) : 0);
    }

    void UpdateActivityHint()
    {
        if (recentBackupsMode)
        {
            activityHint.Text = historyHintText;
            return;
        }
        activityHint.Text = log.TextLength == 0
            ? "Run a backup to see progress and log output."
            : "Show to view the activity log.";
    }

    void UpdateZoomPresentation()
    {
        viewZoom.Text = $"View {zoomPercent}%";
        viewZoom.AccessibleName = $"View zoom, {zoomPercent}%";
        zoomMenu.SetZoom(zoomPercent);
        zoomMenu.ApplyScale(ZoomFactor);
        viewZoom.Invalidate();
    }

    void ShowZoomMenu()
    {
        zoomMenu.SetZoom(zoomPercent);
        zoomMenu.ApplyScale(ZoomFactor);
        zoomMenu.Show(viewZoom, new Point(0, viewZoom.Height));
    }

    void UpdateActivityRegion()
    {
        if (activityLayout.Width <= 0 || activityLayout.Height <= 0) return;
        int inset = UiDrawing.Scale(this, 2);
        int width = activityLayout.Width - inset * 2;
        int height = activityLayout.Height - inset * 2;
        if (width <= 0 || height <= 0) return;
        using var path = UiDrawing.Rounded(new Rectangle(inset, inset, width, height), UiDrawing.Scale(this, 4));
        var old = activityLayout.Region;
        activityLayout.Region = new Region(path);
        old?.Dispose();
    }

    LayoutHeights TargetHeights(bool noticeVisible)
    {
        double scale = UiLayout.ScaleFactor(DeviceDpi, ZoomPercent);
        return recentBackupsMode
            ? UiLayout.CalculateHistoryHeights(ClientSize.Height, noticeVisible, activityExpanded, scale)
            : UiLayout.CalculateHeights(ClientSize.Height, noticeVisible, activityExpanded, scale);
    }

    void UpdateContentColumnWidth()
    {
        if (shellLayout is null) return;
        int availableWidth = Math.Max(0, ClientSize.Width - shellLayout.Padding.Horizontal);
        shellLayout.ColumnStyles[1].Width = Math.Min(availableWidth, UiDrawing.Scale(this, UiLayout.MaxContentWidth));
    }

    void ApplyLayoutHeights(LayoutHeights heights)
    {
        if (rootLayout is null) return;
        rootLayout.RowStyles[2].Height = heights.WorkspaceRowHeight;
        rootLayout.RowStyles[4].Height = UiDrawing.Scale(this, UiLayout.ActivityHeaderHeight) + heights.LogBodyHeight;
    }

    void CancelLayoutAnimation()
    {
        layoutMotion?.Cancel();
        layoutMotion = null;
        var cleanup = layoutCancelCleanup;
        layoutCancelCleanup = null;
        cleanup?.Invoke();
    }

    void UpdateResponsiveLayout()
    {
        if (rootLayout is null || shellLayout is null) return;
        CancelLayoutAnimation();
        CancelViewTransition();
        UpdateContentColumnWidth();
        var heights = TargetHeights(noticeTargetVisible);
        rootLayout.RowStyles[1].Height = noticeTargetVisible ? UiDrawing.Scale(this, UiLayout.NoticeRowHeight) : 0;
        if (updateSurface is not null) updateSurface.Visible = noticeTargetVisible;
        ApplyLayoutHeights(heights);
        if (activityBody is not null) activityBody.Visible = activityExpanded;
        UpdateActivityRegion();
    }

    void AnimateLayoutTo(bool noticeVisible, int noticeHeight, Action? onCompleted = null,
        int durationMs = UiMotion.BaseMs, Func<double, double>? easing = null, Action? onCancel = null)
    {
        if (rootLayout is null || shellLayout is null) { onCompleted?.Invoke(); return; }
        CancelLayoutAnimation();
        CancelViewTransition();
        UpdateContentColumnWidth();
        int startW = (int)rootLayout.RowStyles[2].Height;
        int startA = (int)rootLayout.RowStyles[4].Height;
        int startN = (int)rootLayout.RowStyles[1].Height;
        var target = TargetHeights(noticeVisible);
        int targetW = target.WorkspaceRowHeight;
        int targetA = UiDrawing.Scale(this, UiLayout.ActivityHeaderHeight) + target.LogBodyHeight;
        if (!UiMotion.ShouldAnimate(this) || (startW == targetW && startA == targetA && startN == noticeHeight))
        {
            rootLayout.RowStyles[1].Height = noticeHeight;
            ApplyLayoutHeights(target);
            if (activityBody is not null) activityBody.Visible = activityExpanded;
            UpdateActivityRegion();
            onCompleted?.Invoke();
            return;
        }
        layoutCancelCleanup = onCancel;
        var handle = UiMotion.Animate(this, 0, 1, durationMs, easing ?? UiMotion.Emphasized, t =>
        {
            if (rootLayout is null) return;
            rootLayout.RowStyles[1].Height = (int)Math.Round(startN + (noticeHeight - startN) * t);
            rootLayout.RowStyles[2].Height = (int)Math.Round(startW + (targetW - startW) * t);
            rootLayout.RowStyles[4].Height = (int)Math.Round(startA + (targetA - startA) * t);
            UpdateActivityRegion();
        }, () =>
        {
            layoutMotion = null;
            layoutCancelCleanup = null;
            if (rootLayout is null) { onCompleted?.Invoke(); return; }
            rootLayout.RowStyles[1].Height = noticeHeight;
            ApplyLayoutHeights(target);
            if (activityBody is not null) activityBody.Visible = activityExpanded;
            UpdateActivityRegion();
            onCompleted?.Invoke();
        });
        layoutMotion = handle.Done ? null : handle;
        if (handle.Done) layoutCancelCleanup = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelLayoutAnimation();
            CancelViewTransition();
            historySlot.Dispose(); zoomMenu.Dispose(); tips.Dispose(); fonts.Dispose(); appIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    void ApplyTheme()
    {
        ThemeApplier.Apply(this, palette);
        zoomMenu.ApplyPalette(palette);
        backupList.ApplyPalette(palette);
        string mode = palette.Name == "Dark" ? "Switch to light mode" : "Switch to dark mode";
        theme.AccessibleName = mode;
        theme.Text = "";
        theme.Icon = palette.Name == "Dark" ? ButtonIcon.Sun : ButtonIcon.Moon;
        tips.SetToolTip(theme, mode);
        theme.Invalidate();
        ThemeApplier.Status(status, statusMark, palette, statusKind);
        ThemeApplier.TitleBar(this, palette.Name == "Dark");
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeApplier.TitleBar(this, palette?.Name == "Dark");
        UpdateResponsiveLayout();
    }
    void ToggleTheme()
    {
        config.Theme = ThemeResolver.Toggle(palette.Name);
        palette = ThemePalette.For(config.Theme); ApplyTheme();
        try { var saved = ConfigStore.Load(dataDir); saved.Theme = config.Theme; ConfigStore.Save(dataDir, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.AppendText($"[WARN] Cannot save theme: {ex.Message}\r\n"); }
    }
    internal void SetZoomPercent(int percent)
    {
        int normalized = BackupConfig.NormalizeZoomPercent(percent);
        if (normalized == zoomPercent) return;
        int oldPercent = zoomPercent;
        zoomPercent = normalized;
        config.ZoomPercent = zoomPercent;
        var oldFonts = fonts;
        fonts = new UiFonts(UiFonts.PointScale(zoomPercent, DeviceDpi, systemDpi));
        SuspendLayout();
        try
        {
            ApplyFonts();
            if (IsHandleCreated)
            {
                double ratio = zoomPercent / (double)oldPercent;
                var state = WindowState;
                AutoScaleDimensions = new SizeF((float)(DeviceDpi / ratio), (float)(DeviceDpi / ratio));
                PerformAutoScale();
                if (state == FormWindowState.Maximized) WindowState = state;
            }
        }
        finally { ResumeLayout(true); }
        oldFonts.Dispose();
        UpdateZoomPresentation();
        viewZoom.Flash();
        UpdateResponsiveLayout();
        Invalidate(true);
        SaveZoom();
    }
    void SaveZoom()
    {
        try { var saved = ConfigStore.Load(dataDir); saved.ZoomPercent = zoomPercent; ConfigStore.Save(dataDir, saved); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.AppendText($"[WARN] Cannot save zoom: {ex.Message}\r\n"); }
    }
    void SetStatus(string kind, string message)
    {
        bool changed = !string.Equals(kind, statusKind, StringComparison.Ordinal);
        statusKind = kind; status.Text = message; ThemeApplier.Status(status, statusMark, palette, kind);
        if (changed && (kind is "Success" or "Warnings" or "Failed")) statusMark.Pulse();
    }
    BackupConfig ReadConfig() => new()
    {
        ModsDir = mods.Text.Trim(), XIVLauncherDir = launcher.Text.Trim(), JustBackupDir = justBackup.Text.Trim(),
        OutputDir = output.Text.Trim(), LogDir = config.LogDir, Theme = config.Theme, ZoomPercent = zoomPercent,
        KeepLastBackups = config.KeepLastBackups,
        IncludeMods = includeMods.Checked, IncludePenumbra = includePenumbra.Checked, IncludeOrphans = includeOrphans.Checked,
        IncludeJustBackup = includeJustBackup.Checked, IncludeDalamud = includeDalamud.Checked,
        EncryptBackups = encryptBackup.Checked
    };
    async Task RunBackup()
    {
        if (active is not null || installFlow || closing || manifestBusy) return;
        string? backupPassword = null;
        if (encryptBackup.Checked)
        {
            backupPassword = PromptCreateBackupPassword();
            if (backupPassword is null) return;
        }
        BackupEncryption? encryption = null;
        if (backupPassword is not null)
        {
            try { encryption = new BackupEncryption(backupPassword); }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message, "Encrypt backup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        var snapshot = ReadConfig();
        try { ConfigStore.Save(dataDir, snapshot); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, "Cannot save settings", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        historySlot.Cancel();
        ResetVerificationStatusIfNeeded();
        historyBusy = false;
        if (recentBackupsMode) ShowActivityLog();
        SetActivityExpanded(true);
        log.Clear(); lastLog = lastZip = ""; openLog.Enabled = false; run.Enabled = false;
        ShowBackupProgress(true);
        progress.SetState(true); SetStatus("Running", "Starting backup...");
        cancellation = new();
        var updates = new Progress<BackupProgress>(p => { if (active is not null) SetStatus("Running", p.Message); });
        var lines = new Progress<string>(line => log.AppendText(line + Environment.NewLine));
        var token = cancellation.Token; var overrideFile = archive.Text.Trim();
        try
        {
            active = Task.Run(() => service.RunAsync(snapshot, overrideFile, updates, token,
                line => ((IProgress<string>)lines).Report(line), encryption), token);
            RefreshUpdateActions();
            UpdateHistoryActions();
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
            ShowBackupProgress(false);
            RefreshUpdateActions(); openLog.Enabled = File.Exists(lastLog);
            UpdateHistoryActions();
            if (recentBackupsMode && IsHandleCreated && !IsDisposed && !Disposing) _ = RefreshHistoryAsync();
        }
    }
    async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (allowClose || (active is null && updateWork is null && manifestWork is null)) return;
        e.Cancel = true;
        if (closing) return;
        if (active is not null && MessageBox.Show(this, "A backup is running. Cancel it and close?", "XivBackup", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        closing = true;
        cancellation?.Cancel(); updateCancellation?.Cancel();
        if (manifestWork is not null) historySlot.Cancel();
        UpdateHistoryActions();
        RefreshUpdateActions();
        try { if (active is not null) await active; } catch (Exception) { }
        try { if (updateWork is not null) await updateWork; } catch (Exception) { }
        try { if (manifestWork is not null) await manifestWork; } catch (Exception) { }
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

    internal void ShowCompareRestoreDialog(string? initialBackupPath = null)
    {
        if (active is not null || installFlow || closing || manifestBusy) return;
        string? initial = initialBackupPath ?? (recentBackupsMode ? backupList.SelectedPath : null);
        using var dialog = new CompareRestoreDialog(palette, fonts, ZoomFactor, mods.Text.Trim(), launcher.Text.Trim(),
            output.Text.Trim(), dataDir, initial);
        dialog.ShowDialog(this);
    }
}
