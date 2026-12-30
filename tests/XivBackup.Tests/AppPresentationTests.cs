using System.Drawing;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using XivBackup.App;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class AppPresentationTests
{
    static readonly Dictionary<string, (string Light, string Dark)> ExpectedPalette = new()
    {
        ["Background"] = ("#F5F4F1", "#161615"),
        ["Surface"] = ("#FFFFFF", "#1E1E1C"),
        ["Input"] = ("#FAF9F7", "#252422"),
        ["Ink"] = ("#1C1B19", "#F3F1EC"),
        ["Muted"] = ("#636059", "#B4AFA6"),
        ["Border"] = ("#E2DFD9", "#302E2B"),
        ["BorderStrong"] = ("#8A857B", "#888379"),
        ["Accent"] = ("#6F3A78", "#DCA8E8"),
        ["PrimaryText"] = ("#FFFFFF", "#1C1020"),
        ["Hover"] = ("#EFECE7", "#2B2A27"),
        ["PrimaryHover"] = ("#5E3065", "#E8C2F2"),
        ["DisabledBack"] = ("#F0EEE9", "#252421"),
        ["DisabledText"] = ("#6B6760", "#959087"),
        ["Log"] = ("#FAF9F7", "#121211"),
        ["LogText"] = ("#2A2825", "#E7E5DF"),
        ["ReadyText"] = ("#6F3A78", "#DCA8E8"),
        ["SuccessText"] = ("#1E6B47", "#84D6A7"),
        ["WarningText"] = ("#7A5200", "#EDCF7B"),
        ["FailedText"] = ("#B3261E", "#FF9E97"),
        ["RunningText"] = ("#6F3A78", "#DCA8E8")
    };

    public static Task PaletteUsesExpectedTokens()
    {
        foreach (var (key, values) in ExpectedPalette)
        {
            Assert.Equal(ColorTranslator.FromHtml(values.Light).ToArgb(), ThemePalette.For("Light")[key].ToArgb());
            Assert.Equal(ColorTranslator.FromHtml(values.Dark).ToArgb(), ThemePalette.For("Dark")[key].ToArgb());
        }
        return Task.CompletedTask;
    }

    public static Task PaletteMeetsContrast()
    {
        var textPairs = new[] {
            ("Ink","Background"), ("Ink","Surface"), ("Ink","Input"), ("Ink","Hover"),
            ("Muted","Background"), ("Muted","Surface"), ("Muted","Input"),
            ("PrimaryText","Accent"), ("PrimaryText","PrimaryHover"), ("LogText","Log"),
            ("DisabledText","DisabledBack"), ("DisabledText","Surface"),
            ("ReadyText","Background"), ("ReadyText","Surface"),
            ("RunningText","Background"), ("RunningText","Surface"),
            ("SuccessText","Background"), ("SuccessText","Surface"),
            ("WarningText","Background"), ("WarningText","Surface"),
            ("FailedText","Background"), ("FailedText","Surface")
        };
        var uiPairs = new[] {
            ("Accent","Background"), ("Accent","Surface"), ("Accent","Input"),
            ("BorderStrong","Background"), ("BorderStrong","Surface"), ("BorderStrong","Input"), ("BorderStrong","Hover")
        };
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            foreach (var (fg, bg) in textPairs) Assert.True(Contrast(p[fg], p[bg]) >= 4.5);
            foreach (var (fg, bg) in uiPairs) Assert.True(Contrast(p[fg], p[bg]) >= 3.0);
        }
        return Task.CompletedTask;
    }

    public static Task ThemeButtonNonPrimaryOutlinedAtRest()
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            foreach (var tag in new[] { "", "secondary" })
            {
                using var host = new Panel { BackColor = p["Background"] };
                var button = new ThemeButton { Text = "Browse", Tag = tag, Size = new Size(120, 36) };
                host.Controls.Add(button);
                button.ApplyPalette(p);
                using var bitmap = new Bitmap(button.Width, button.Height);
                using var graphics = Graphics.FromImage(bitmap);
                var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, button.Size));
                typeof(ThemeButton).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [args]);
                Color interior = bitmap.GetPixel(8, button.Height / 2);
                Assert.Equal(p["Surface"].ToArgb(), interior.ToArgb());
                Color edge = bitmap.GetPixel(0, button.Height / 2);
                Assert.True(edge.ToArgb() != p["Background"].ToArgb() && edge.ToArgb() != p["Surface"].ToArgb());
            }
        }
        return Task.CompletedTask;
    }

    public static Task OptionCheckBoxIndentedChildAlignsWithParentLabel()
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            using var box = new OptionCheckBox { Indented = true, Size = new Size(320, 90) };
            box.ApplyPalette(p);
            int s(int n) => UiDrawing.Scale(box, n);
            int oldIndentSlot = s(8) + s(12) + s(1);
            int expectedLeft = s(8) + s(18) + s(10);
            using var bitmap = RenderControl(box);
            Assert.Equal(p["Surface"].ToArgb(), bitmap.GetPixel(oldIndentSlot, box.Height / 2).ToArgb());
            Assert.True(bitmap.GetPixel(expectedLeft, box.Height / 2).ToArgb() != p["Surface"].ToArgb());
        }
        return Task.CompletedTask;
    }

    public static Task MainFormConnectsOrphanedEntriesToModManifest()
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            using var temp = new TempDirectory();
            var config = BackupConfig.Defaults(temp.Path);
            config.Theme = theme;
            using var form = new MainForm(config, new BackupService(), temp.Path,
                null, new Version(1, 0, 0, 0), _ => true, () => false);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var mods = (OptionCheckBox)typeof(MainForm).GetField("includeMods", flags)!.GetValue(form)!;
            var orphans = (OptionCheckBox)typeof(MainForm).GetField("includeOrphans", flags)!.GetValue(form)!;
            mods.Dock = DockStyle.None; orphans.Dock = DockStyle.None;
            mods.Size = new Size(320, 90); orphans.Size = new Size(320, 90);
            int s(int n) => UiDrawing.Scale(mods, n);
            int size = s(18), cx = s(8) + size / 2;
            int top = (mods.Height - size) / 2, cy = top + size / 2;
            int branchX = s(8) + size + s(10) - s(6);
            using var parentBitmap = RenderControl(mods);
            using var childBitmap = RenderControl(orphans);
            Assert.True(parentBitmap.GetPixel(cx, mods.Height - 2).ToArgb() != p["Surface"].ToArgb());
            Assert.True(childBitmap.GetPixel(cx, 1).ToArgb() != p["Surface"].ToArgb());
            Color branch = childBitmap.GetPixel(branchX, cy);
            Assert.True(branch.ToArgb() != p["Surface"].ToArgb() && branch.ToArgb() != p["Input"].ToArgb());
        }
        return Task.CompletedTask;
    }

    public static Task MainFormUsesBrandMarkWindowIcon()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        AssertBrandMarkIcon(form.Icon);
        return Task.CompletedTask;
    }

    public static Task DialogsUseBrandMarkWindowIcon()
    {
        using var temp = new TempDirectory();
        string modsDir = Path.Combine(temp.Path, "mods");
        string launcher = Path.Combine(temp.Path, "launcher");
        string output = Path.Combine(temp.Path, "out");
        string dataDir = Path.Combine(temp.Path, "data");
        Directory.CreateDirectory(modsDir); Directory.CreateDirectory(launcher);
        Directory.CreateDirectory(output); Directory.CreateDirectory(dataDir);
        using var fonts = new UiFonts();
        using var compare = new CompareRestoreDialog(ThemePalette.For("Dark"), fonts, 1.0,
            modsDir, launcher, output, dataDir);
        AssertBrandMarkIcon(compare.Icon);
        using var password = new BackupPasswordDialog(ThemePalette.For("Light"), fonts, 1.0,
            PasswordDialogMode.Prompt, "Encrypted backup", "Enter the password.", "Compare");
        AssertBrandMarkIcon(password.Icon);
        return Task.CompletedTask;
    }

    static void AssertBrandMarkIcon(Icon? icon)
    {
        Assert.True(icon is not null);
        using var bitmap = icon!.ToBitmap();
        var palette = ThemePalette.For("Dark");
        int top = Math.Max(1, bitmap.Height / 10);
        Assert.Equal(palette["Accent"].ToArgb(), bitmap.GetPixel(bitmap.Width / 2, top).ToArgb());
        bool ink = false;
        for (int y = 0; y < bitmap.Height && !ink; y++)
            for (int x = 0; x < bitmap.Width && !ink; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                ink = pixel.R < 100 && pixel.G < 100 && pixel.B < 100;
            }
        Assert.True(ink);
    }

    static Bitmap RenderControl(Control control)
    {
        var bitmap = new Bitmap(control.Width, control.Height);
        using var graphics = Graphics.FromImage(bitmap);
        var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, control.Size));
        control.GetType().GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [args]);
        return bitmap;
    }

    public static Task UiFontsChooseInstalledFamiliesWithFallbacks()
    {
        static HashSet<string> Set(params string[] names) => new(names);
        var all = UiFontCatalog.Resolve(Set("Segoe UI Variable Display", "Segoe UI Variable Text", "Cascadia Mono", "Segoe UI", "Consolas"));
        Assert.Equal("Segoe UI Variable Display", all.Display);
        Assert.Equal("Segoe UI Variable Text", all.Text);
        Assert.Equal("Cascadia Mono", all.Mono);
        var fallback = UiFontCatalog.Resolve(Set("Segoe UI", "Consolas"));
        Assert.Equal("Segoe UI", fallback.Display);
        Assert.Equal("Segoe UI", fallback.Text);
        Assert.Equal("Consolas", fallback.Mono);
        var partial = UiFontCatalog.Resolve(Set("Segoe UI Variable Display", "Segoe UI", "Consolas"));
        Assert.Equal("Segoe UI Variable Display", partial.Display);
        Assert.Equal("Segoe UI", partial.Text);
        Assert.Equal("Consolas", partial.Mono);
        return Task.CompletedTask;
    }

    public static Task UiFontsScaleWithZoom()
    {
        using var normal = new UiFonts();
        using var zoomed = new UiFonts(1.5);
        using var compact = new UiFonts(0.8);
        Assert.True(Math.Abs(normal.Title.Size - 15f) < 0.001f);
        Assert.True(Math.Abs(zoomed.Title.Size / normal.Title.Size - 1.5f) < 0.001f);
        Assert.True(Math.Abs(zoomed.Body.Size / normal.Body.Size - 1.5f) < 0.001f);
        Assert.True(Math.Abs(zoomed.Path.Size / normal.Path.Size - 1.5f) < 0.001f);
        Assert.True(Math.Abs(compact.Log.Size / normal.Log.Size - 0.8f) < 0.001f);
        Assert.True(zoomed.Get(UiFontRole.BodyStrong).Size > normal.Get(UiFontRole.BodyStrong).Size);
        return Task.CompletedTask;
    }

    public static Task FontPointScaleComposesZoomWithMonitorDpi()
    {
        Assert.True(Math.Abs(UiFonts.PointScale(100, 96, 96) - 1.0) < 0.0001);
        Assert.True(Math.Abs(UiFonts.PointScale(150, 96, 96) - 1.5) < 0.0001);
        Assert.True(Math.Abs(UiFonts.PointScale(125, 120, 96) - 1.5625) < 0.0001);
        Assert.True(Math.Abs(UiFonts.PointScale(80, 144, 120) - 0.96) < 0.0001);
        using var scaled = new UiFonts(UiFonts.PointScale(125, 120, 96));
        using var normal = new UiFonts();
        Assert.True(Math.Abs(scaled.Body.Size / normal.Body.Size - 1.5625) < 0.001);
        return Task.CompletedTask;
    }

    public static Task MainFormFontsIncludeMonitorDpiFactor()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false, systemDpiOverride: 192);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var mods = (TextBox)typeof(MainForm).GetField("mods", flags)!.GetValue(form)!;
        Assert.True(Math.Abs(mods.Font.Size / 9.75 - UiFonts.PointScale(100, form.DeviceDpi, 192)) < 0.01);
        form.SetZoomPercent(150);
        Assert.True(Math.Abs(mods.Font.Size / 9.75 - UiFonts.PointScale(150, form.DeviceDpi, 192)) < 0.01);
        return Task.CompletedTask;
    }

    public static Task SetZoomRescalesHandleLayoutAndFonts()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        form.MinimumSize = new Size(300, 200);
        _ = form.Handle;
        form.Size = new Size(500, 350);
        form.PerformLayout();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
        var oldClient = form.ClientSize;
        var oldMin = form.MinimumSize;
        var oldFont = form.Font.Size;
        var oldRoot = root.Size;
        form.SetZoomPercent(150);
        Assert.True(Math.Abs(form.ClientSize.Width / (double)oldClient.Width - 1.5) < 0.03);
        Assert.True(Math.Abs(form.ClientSize.Height / (double)oldClient.Height - 1.5) < 0.03);
        Assert.True(form.MinimumSize.Width > oldMin.Width * 1.4);
        Assert.True(form.MinimumSize.Height > oldMin.Height * 1.3);
        Assert.True(Math.Abs(root.Width / (double)oldRoot.Width - 1.5) < 0.03);
        Assert.True(Math.Abs(root.Height / (double)oldRoot.Height - 1.5) < 0.03);
        Assert.True(Math.Abs(form.Font.Size / oldFont - 1.5) < 0.02);
        Assert.True(Math.Abs(form.AutoScaleDimensions.Width - form.DeviceDpi) < 0.01);
        return Task.CompletedTask;
    }

    public static Task UiLayoutScalesWithZoom()
    {
        Assert.True(Math.Abs(UiLayout.ScaleFactor(96, 100) - 1.0) < 0.0001);
        Assert.True(Math.Abs(UiLayout.ScaleFactor(96, 150) - 1.5) < 0.0001);
        Assert.True(Math.Abs(UiLayout.ScaleFactor(120, 125) - 1.5625) < 0.0001);
        Assert.True(Math.Abs(UiLayout.ScaleFactor(144, 80) - 1.2) < 0.0001);

        var normal = UiLayout.CalculateHeights(760, false, true, 1.0);
        var zoomed = UiLayout.CalculateHeights(1140, false, true, UiLayout.ScaleFactor(96, 150));
        Assert.Equal(normal.WorkspaceRowHeight * 3 / 2, zoomed.WorkspaceRowHeight);
        Assert.Equal(normal.LogBodyHeight * 3 / 2, zoomed.LogBodyHeight);

        var notice = UiLayout.CalculateHeights(760, true, true, 1.0);
        var zoomedNotice = UiLayout.CalculateHeights(1140, true, true, UiLayout.ScaleFactor(96, 150));
        Assert.Equal(notice.WorkspaceRowHeight * 3 / 2, zoomedNotice.WorkspaceRowHeight);
        Assert.Equal(notice.LogBodyHeight * 3 / 2, zoomedNotice.LogBodyHeight);

        var compact = UiLayout.CalculateHeights(800, false, true, UiLayout.ScaleFactor(96, 80));
        Assert.Equal(461, compact.WorkspaceRowHeight);
        Assert.Equal(192, compact.LogBodyHeight);
        var compactNotice = UiLayout.CalculateHeights(800, true, true, UiLayout.ScaleFactor(96, 80));
        Assert.Equal(461, compactNotice.WorkspaceRowHeight);
        Assert.Equal(144, compactNotice.LogBodyHeight);
        return Task.CompletedTask;
    }

    public static Task UiDrawingScaleFollowsDpiAndZoom()
    {
        Assert.Equal(15, UiDrawing.Scale(96, 10, 1.5));
        Assert.Equal(8, UiDrawing.Scale(96, 10, 0.8));
        Assert.Equal(16, UiDrawing.Scale(120, 10, 1.25));
        Assert.Equal(15, UiDrawing.Scale(144, 10, 1.0));
        return Task.CompletedTask;
    }

    public static Task MainFormUsesNormalizedZoomAndScale()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ZoomPercent = 150;
        using var form = new MainForm(config, new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        Assert.Equal(150, form.ZoomPercent);
        Assert.True(Math.Abs(form.ZoomFactor - 1.5) < 0.0001);
        config.ZoomPercent = 110;
        using var invalid = new MainForm(config, new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        Assert.Equal(100, invalid.ZoomPercent);
        Assert.Equal(100, config.ZoomPercent);
        return Task.CompletedTask;
    }

    public static Task SetZoomPersistsOnlyZoomAndLeavesUnsavedEdits()
    {
        using var temp = new TempDirectory();
        var initial = BackupConfig.Defaults(temp.Path);
        initial.ModsDir = @"D:\SavedMods";
        initial.Theme = "System";
        ConfigStore.Save(temp.Path, initial);
        var config = ConfigStore.Load(temp.Path);
        using var form = new MainForm(config, new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var mods = (TextBox)typeof(MainForm).GetField("mods", flags)!.GetValue(form)!;
        float beforePathFont = mods.Font.Size;
        mods.Text = @"D:\UnsavedTyping";
        form.SetZoomPercent(125);
        Assert.Equal(125, form.ZoomPercent);
        Assert.True(Math.Abs(form.ZoomFactor - 1.25) < 0.0001);
        Assert.True(Math.Abs(mods.Font.Size / beforePathFont - 1.25f) < 0.01f);
        var saved = ConfigStore.Load(temp.Path);
        Assert.Equal(125, saved.ZoomPercent);
        Assert.Equal("System", saved.Theme);
        Assert.Equal(@"D:\SavedMods", saved.ModsDir);
        var readConfig = (BackupConfig)typeof(MainForm).GetMethod("ReadConfig", flags)!.Invoke(form, null)!;
        Assert.Equal(125, readConfig.ZoomPercent);
        return Task.CompletedTask;
    }

    public static Task SetZoomNormalizesUnsupportedAndHandlesCurrent()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        form.SetZoomPercent(110);
        Assert.Equal(100, form.ZoomPercent);
        form.SetZoomPercent(125);
        form.SetZoomPercent(125);
        Assert.Equal(125, form.ZoomPercent);
        Assert.Equal(125, ConfigStore.Load(temp.Path).ZoomPercent);
        return Task.CompletedTask;
    }

    public static Task ViewZoomMenuListsPresetsAndRaisesSelection()
    {
        using var menu = new ViewZoomMenu(ThemePalette.For("Light"), 125);
        string[] expected = ["80%", "90%", "100%", "125%", "150%"];
        Assert.Equal(expected.Length, menu.Items.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], menu.Items[i]!.Text);
            Assert.Equal($"Zoom {expected[i]}", menu.Items[i]!.AccessibleName);
        }
        Assert.True(((ToolStripMenuItem)menu.Items[3]!).Checked);
        Assert.True(!((ToolStripMenuItem)menu.Items[0]!).Checked);
        int? selected = null;
        menu.ZoomSelected += percent => selected = percent;
        ((ToolStripMenuItem)menu.Items[1]!).PerformClick();
        Assert.Equal(90, selected);
        menu.SetZoom(80);
        Assert.True(((ToolStripMenuItem)menu.Items[0]!).Checked);
        Assert.True(!((ToolStripMenuItem)menu.Items[3]!).Checked);
        return Task.CompletedTask;
    }

    public static Task ViewZoomMenuAppliesPaletteAndReflectsCheckedState()
    {
        var dark = ThemePalette.For("Dark");
        using var menu = new ViewZoomMenu(ThemePalette.For("Light"), 100);
        menu.ApplyPalette(dark);
        Assert.Equal(dark["Surface"], menu.BackColor);
        Assert.Equal(dark["Ink"], menu.ForeColor);
        Assert.True(((ToolStripMenuItem)menu.Items[2]!).Checked);
        Assert.Equal("Zoom 100%", menu.Items[2]!.AccessibleName);
        return Task.CompletedTask;
    }

    public static Task FormShowsViewZoomButtonAndUpdatesOnSelection()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ZoomPercent = 150;
        using var form = new MainForm(config, new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var button = (ThemeButton)typeof(MainForm).GetField("viewZoom", flags)!.GetValue(form)!;
        Assert.Equal("View 150%", button.Text);
        Assert.Equal("View zoom, 150%", button.AccessibleName);
        form.SetZoomPercent(80);
        Assert.Equal("View 80%", button.Text);
        Assert.Equal("View zoom, 80%", button.AccessibleName);
        Assert.Equal(80, ConfigStore.Load(temp.Path).ZoomPercent);
        return Task.CompletedTask;
    }

    public static Task ExpandedLogBodyFollowsHeightBudget()
    {
        Assert.Equal(144, UiLayout.ExpandedLogBodyHeight(681, false, 1.0));
        Assert.Equal(113, UiLayout.ExpandedLogBodyHeight(681, true, 1.0));
        Assert.Equal(144, UiLayout.ExpandedLogBodyHeight(760, true, 1.0));
        Assert.Equal(144, UiLayout.ExpandedLogBodyHeight(1200, true, 1.0));
        Assert.Equal(72, UiLayout.ExpandedLogBodyHeight(500, true, 1.0));
        Assert.Equal(170, UiLayout.ExpandedLogBodyHeight(1022, true, 1.5));
        Assert.Equal(216, UiLayout.ExpandedLogBodyHeight(1022, false, 1.5));
        return Task.CompletedTask;
    }

    public static Task ScaledLayoutMetricsFollowDpi()
    {
        Assert.Equal(44, UiLayout.Scaled(UiLayout.ActivityHeaderHeight, 1.0));
        Assert.Equal(66, UiLayout.Scaled(UiLayout.ActivityHeaderHeight, 1.5));
        Assert.Equal(60, UiLayout.Scaled(UiLayout.NoticeRowHeight, 1.0));
        Assert.Equal(90, UiLayout.Scaled(UiLayout.NoticeRowHeight, 1.5));
        Assert.Equal(4, UiLayout.Scaled(UiLayout.ProgressRowHeight, 1.0));
        Assert.Equal(6, UiLayout.Scaled(UiLayout.ProgressRowHeight, 1.5));
        return Task.CompletedTask;
    }

    public static Task BoundedLayoutHeightsLimitStretch()
    {
        var d = UiLayout.CalculateHeights(760, false, false, 1.0);
        Assert.Equal(576, d.WorkspaceRowHeight); Assert.Equal(0, d.LogBodyHeight);
        var dn = UiLayout.CalculateHeights(760, true, false, 1.0);
        Assert.Equal(516, dn.WorkspaceRowHeight); Assert.Equal(0, dn.LogBodyHeight);
        var e = UiLayout.CalculateHeights(760, false, true, 1.0);
        Assert.Equal(432, e.WorkspaceRowHeight); Assert.Equal(144, e.LogBodyHeight);
        var min = UiLayout.CalculateHeights(681, true, true, 1.0);
        Assert.Equal(324, min.WorkspaceRowHeight); Assert.Equal(113, min.LogBodyHeight);
        var tallCollapsed = UiLayout.CalculateHeights(1408, false, false, 1.0);
        Assert.Equal(576, tallCollapsed.WorkspaceRowHeight); Assert.Equal(0, tallCollapsed.LogBodyHeight);
        var tallExpanded = UiLayout.CalculateHeights(1408, false, true, 1.0);
        Assert.Equal(576, tallExpanded.WorkspaceRowHeight); Assert.Equal(320, tallExpanded.LogBodyHeight);
        var mid = UiLayout.CalculateHeights(1000, false, true, 1.0);
        Assert.Equal(576, mid.WorkspaceRowHeight); Assert.Equal(240, mid.LogBodyHeight);
        var near = UiLayout.CalculateHeights(900, false, true, 1.0);
        Assert.Equal(572, near.WorkspaceRowHeight); Assert.Equal(144, near.LogBodyHeight);
        return Task.CompletedTask;
    }

    public static Task HistoryLayoutUsesSlackAboveWorkspaceMinimum()
    {
        var h1 = UiLayout.CalculateHistoryHeights(760, false, true, 1.0);
        Assert.Equal(324, h1.WorkspaceRowHeight);
        Assert.Equal(252, h1.LogBodyHeight);
        var h2 = UiLayout.CalculateHistoryHeights(760, true, true, 1.0);
        Assert.Equal(324, h2.WorkspaceRowHeight);
        Assert.Equal(192, h2.LogBodyHeight);
        var h3 = UiLayout.CalculateHistoryHeights(681, true, true, 1.0);
        Assert.Equal(324, h3.WorkspaceRowHeight);
        Assert.Equal(113, h3.LogBodyHeight);
        var h4 = UiLayout.CalculateHistoryHeights(1408, false, true, 1.0);
        Assert.Equal(576, h4.WorkspaceRowHeight);
        Assert.Equal(320, h4.LogBodyHeight);
        var collapsed = UiLayout.CalculateHistoryHeights(760, false, false, 1.0);
        Assert.Equal(576, collapsed.WorkspaceRowHeight);
        Assert.Equal(0, collapsed.LogBodyHeight);
        var scaled = UiLayout.CalculateHistoryHeights(1140, false, true, 1.5);
        Assert.Equal(486, scaled.WorkspaceRowHeight);
        Assert.Equal(378, scaled.LogBodyHeight);
        return Task.CompletedTask;
    }

    public static Task FormUsesBoundedContentColumn()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var shell = (TableLayoutPanel)typeof(MainForm).GetField("shellLayout", flags)!.GetValue(form)!;
        var root = (TableLayoutPanel)typeof(MainForm).GetField("rootLayout", flags)!.GetValue(form)!;
        var update = typeof(MainForm).GetMethod("UpdateResponsiveLayout", flags)!;
        form.ClientSize = new Size(2560, 1408);
        update.Invoke(form, null);
        Assert.Equal(1120, (int)shell.ColumnStyles[1].Width);
        Assert.Equal(576, (int)root.RowStyles[2].Height);
        Assert.Equal(44, (int)root.RowStyles[4].Height);
        form.ClientSize = new Size(1080, 760);
        update.Invoke(form, null);
        Assert.Equal(1032, (int)shell.ColumnStyles[1].Width);
        Assert.Equal(576, (int)root.RowStyles[2].Height);
        Assert.Equal(44, (int)root.RowStyles[4].Height);
        return Task.CompletedTask;
    }

    public static Task FormUsesDpiAutoScaling()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        Assert.Equal(AutoScaleMode.Dpi, form.AutoScaleMode);
        return Task.CompletedTask;
    }

    public static Task ActivityContentClipsToPanelOutline()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        using var form = new MainForm(config, new BackupService(), temp.Path, null, new Version(1, 0, 0, 0), _ => true, () => false);
        form.ClientSize = new Size(1080, 760);
        _ = form.Handle;
        form.PerformLayout();
        Application.DoEvents();
        var field = typeof(MainForm).GetField("activityLayout", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field is null) throw new Exception("activityLayout field missing");
        var layout = field.GetValue(form) as TableLayoutPanel;
        if (layout is null) throw new Exception("activityLayout is not a TableLayoutPanel");
        if (!(layout.Width > 10 && layout.Height > 10)) throw new Exception($"activityLayout too small: {layout.Width}x{layout.Height}");
        var region = layout.Region;
        if (region is null) throw new Exception("activityLayout.Region is null");
        using var graphics = Graphics.FromHwnd(form.Handle);
        var bounds = region.GetBounds(graphics);
        if (!(bounds.Left >= 1.5 && bounds.Top >= 1.5)) throw new Exception($"region bounds not inset: {bounds}");
        if (!(bounds.Right <= layout.Width - 1.5 && bounds.Bottom <= layout.Height - 1.5)) throw new Exception($"region bounds too large: {bounds} in {layout.Width}x{layout.Height}");
        return Task.CompletedTask;
    }

    public static Task ProgressBarExposesAccessibleValue()
    {
        using var bar = new ThemeProgressBar { AccessibleName = "Backup progress" };
        var accessible = bar.AccessibilityObject;
        Assert.Equal("Backup progress", accessible.Name);
        Assert.Equal(AccessibleRole.ProgressBar, accessible.Role);
        Assert.Equal("0%", accessible.Value);
        bar.SetFraction(0.42);
        Assert.Equal("42%", accessible.Value);
        bar.SetFraction(null);
        Assert.Equal("In progress", accessible.Value);
        bar.SetState(false, isComplete: true);
        Assert.Equal("100%", accessible.Value);
        return Task.CompletedTask;
    }

    static BackupHistoryEntry HistoryEntry(
        string fileName = "FFXIV-Backup-2026-12-30_140200.zip",
        BackupReportStatus status = BackupReportStatus.Ok,
        int warnings = 0, int errors = 0,
        BackupChecksumState checksums = BackupChecksumState.Sha256,
        long sizeBytes = 512, string detail = "") =>
        new(Path.Combine(@"C:\backups", fileName), fileName, new DateTime(2026, 12, 30, 14, 2, 0),
            sizeBytes, status, warnings, errors, checksums, detail);

    static BackupVerificationResult Verification(BackupVerificationOutcome outcome) =>
        new(outcome, outcome == BackupVerificationOutcome.Verified, 3, [], outcome.ToString());

    public static Task HistoryListFormatsRowsAndAccessibleSummary()
    {
        Assert.Equal("2026-12-30 14:02", BackupHistoryList.FormatDate(new DateTime(2026, 12, 30, 14, 2, 0)));
        Assert.Equal("512 B", BackupHistoryList.FormatSize(512));
        Assert.Equal("1.5 KB", BackupHistoryList.FormatSize(1536));
        Assert.Equal("18.4 MB", BackupHistoryList.FormatSize(19_293_798));
        Assert.Equal("OK", BackupHistoryList.ReportText(HistoryEntry()));
        Assert.Equal("Warnings (2)", BackupHistoryList.ReportText(HistoryEntry(status: BackupReportStatus.Warnings, warnings: 2)));
        Assert.Equal("Failed", BackupHistoryList.ReportText(HistoryEntry(status: BackupReportStatus.Failed, errors: 1)));
        Assert.Equal("Unknown", BackupHistoryList.ReportText(HistoryEntry(status: BackupReportStatus.Unknown)));
        Assert.Equal("SHA-256", BackupHistoryList.ChecksText(BackupChecksumState.Sha256));
        Assert.Equal("Legacy", BackupHistoryList.ChecksText(BackupChecksumState.Legacy));
        Assert.Equal("Unknown", BackupHistoryList.ChecksText(BackupChecksumState.Unknown));
        Assert.Equal("—", BackupHistoryList.VerifyText(null));
        Assert.Equal("Verified", BackupHistoryList.VerifyText(Verification(BackupVerificationOutcome.Verified)));
        Assert.Equal("Legacy OK", BackupHistoryList.VerifyText(Verification(BackupVerificationOutcome.LegacyVerified)));
        Assert.Equal("Failed", BackupHistoryList.VerifyText(Verification(BackupVerificationOutcome.Failed)));
        var row = new BackupHistoryListRow(
            HistoryEntry(fileName: "FFXIV-Backup-2026-12-30_140200.zip", status: BackupReportStatus.Warnings, warnings: 2,
                checksums: BackupChecksumState.Legacy),
            Verification(BackupVerificationOutcome.Failed));
        var summary = BackupHistoryList.AccessibleSummary(row);
        Assert.True(summary.Contains("FFXIV-Backup-2026-12-30_140200.zip") && summary.Contains("2026-12-30 14:02") &&
            summary.Contains("512 B") && summary.Contains("Warnings (2)") && summary.Contains("Legacy") &&
            summary.Contains("Failed"));
        return Task.CompletedTask;
    }

    public static Task HistoryListFormatsEncryptedEntries()
    {
        var entry = new BackupHistoryEntry(@"C:\backups\FFXIV-Backup-2026-12-30_140200.zip", "FFXIV-Backup-2026-12-30_140200.zip",
            new DateTime(2026, 12, 30, 14, 2, 0), 512, BackupReportStatus.Encrypted, 0, 0,
            BackupChecksumState.Encrypted, "Password required", true);
        Assert.Equal("Encrypted", BackupHistoryList.ReportText(entry));
        Assert.Equal("Encrypted", BackupHistoryList.ChecksText(BackupChecksumState.Encrypted));
        string summary = BackupHistoryList.AccessibleSummary(new BackupHistoryListRow(entry, null));
        Assert.True(summary.Contains("Encrypted"));
        Assert.True(summary.Contains("Password required"));
        return Task.CompletedTask;
    }

    public static Task HistoryListSelectionAndEmptyState()
    {
        using var list = new BackupHistoryList { Size = new Size(600, 200) };
        list.ApplyPalette(ThemePalette.For("Light"));
        var rows = new[]
        {
            new BackupHistoryListRow(HistoryEntry("FFXIV-Backup-2026-12-30_140200.zip"), null),
            new BackupHistoryListRow(HistoryEntry("FFXIV-Backup-2026-12-29_140200.zip"), Verification(BackupVerificationOutcome.Verified)),
            new BackupHistoryListRow(HistoryEntry("FFXIV-Backup-2026-12-28_140200.zip"), null)
        };
        int events = 0;
        list.SelectionChanged += (_, _) => events++;
        list.SetRows(rows, "No backups");
        Assert.Equal(AccessibleRole.List, list.AccessibleRole);
        Assert.Equal(0, list.SelectedIndex);
        Assert.Equal(rows[0].Entry.Path, list.SelectedPath);
        Assert.True(list.AccessibleDescription!.Contains(rows[0].Entry.FileName));
        list.SelectedIndex = 2;
        Assert.Equal(2, list.SelectedIndex);
        Assert.True(events >= 1);
        Assert.Equal(rows[2].Entry.Path, list.SelectedPath);
        Assert.True(list.AccessibleDescription!.Contains(rows[2].Entry.FileName));
        Assert.True(list.SelectPath(rows[1].Entry.Path));
        Assert.Equal(1, list.SelectedIndex);
        Assert.True(!list.SelectPath(@"C:\backups\missing.zip"));
        Assert.True(!list.SelectPath(null));
        list.SetRows([], "No backups found in this output folder.");
        Assert.True(list.SelectedRow is null);
        Assert.Equal(-1, list.SelectedIndex);
        using var bitmap = new Bitmap(600, 200);
        using var graphics = Graphics.FromImage(bitmap);
        var args = new PaintEventArgs(graphics, new Rectangle(0, 0, 600, 200));
        typeof(BackupHistoryList).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [args]);
        return Task.CompletedTask;
    }

    public static Task HistoryRowPaletteMeetsContrast()
    {
        var textPairs = new[]
        {
            ("Ink", "Hover"), ("Muted", "Hover"), ("SuccessText", "Hover"), ("WarningText", "Hover"),
            ("FailedText", "Hover"), ("SuccessText", "Surface"), ("WarningText", "Surface"), ("FailedText", "Surface")
        };
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            foreach (var (fg, bg) in textPairs) Assert.True(Contrast(p[fg], p[bg]) >= 4.5);
        }
        return Task.CompletedTask;
    }

    public static Task HistoryOperationSlotCancelsAndSupersedes()
    {
        using var slot = new HistoryOperationSlot();
        var (epoch1, source1) = slot.Begin();
        Assert.True(slot.IsCurrent(epoch1));
        Assert.True(slot.IsActive);
        var (epoch2, source2) = slot.Begin();
        Assert.True(source1.Token.IsCancellationRequested);
        Assert.True(!slot.IsCurrent(epoch1));
        Assert.True(slot.IsCurrent(epoch2));
        slot.Cancel();
        Assert.True(source2.Token.IsCancellationRequested);
        Assert.True(!slot.IsCurrent(epoch2));
        Assert.True(!slot.IsActive);
        source1.Dispose();
        source2.Dispose();
        return Task.CompletedTask;
    }

    public static Task HistoryModeSwitchesHeaderControlsAndLayout()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        form.ClientSize = new Size(1080, 760);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var update = typeof(MainForm).GetMethod("UpdateResponsiveLayout", flags)!;
        update.Invoke(form, null);
        T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
        static bool OwnVisible(Control control)
        {
            var stateType = typeof(Control).GetNestedType("States", BindingFlags.NonPublic)!;
            var getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return (bool)getState.Invoke(control, [Enum.Parse(stateType, "Visible")])!;
        }
        var heading = Field<Label>("activityHeading");
        var openLog = Field<ThemeButton>("openLog");
        var toggle = Field<ThemeButton>("activityToggle");
        var modeButton = Field<ThemeButton>("recentBackupsToggle");
        var refresh = Field<ThemeButton>("refreshBackups");
        var logLayout = Field<TableLayoutPanel>("logLayout");
        var historyLayout = Field<TableLayoutPanel>("historyLayout");
        var list = Field<BackupHistoryList>("backupList");
        var root = Field<TableLayoutPanel>("rootLayout");
        Assert.Equal("Activity log", heading.Text);
        Assert.True(OwnVisible(openLog));
        Assert.True(!OwnVisible(refresh));
        Assert.True(!OwnVisible(historyLayout));
        Assert.True(OwnVisible(logLayout));
        Assert.Equal(576, (int)root.RowStyles[2].Height);
        Assert.Equal(44, (int)root.RowStyles[4].Height);

        form.ShowRecentBackups();
        Assert.True(form.RecentBackupsMode);
        Assert.Equal("Recent backups", heading.Text);
        Assert.Equal("Activity log", modeButton.Text);
        Assert.Equal("Back to activity log", modeButton.AccessibleName);
        Assert.True(OwnVisible(refresh));
        Assert.True(!OwnVisible(openLog));
        Assert.Equal("Hide", toggle.Text);
        Assert.True(toggle.AccessibleName!.Contains("recent backups", StringComparison.OrdinalIgnoreCase));
        Assert.True(OwnVisible(historyLayout));
        Assert.True(!OwnVisible(logLayout));
        Assert.True(OwnVisible(list));
        update.Invoke(form, null);
        Assert.Equal(324, (int)root.RowStyles[2].Height);
        Assert.Equal(44 + 252, (int)root.RowStyles[4].Height);

        form.ShowActivityLog();
        Assert.True(!form.RecentBackupsMode);
        Assert.Equal("Activity log", heading.Text);
        Assert.Equal("Recent backups", modeButton.Text);
        Assert.Equal("Open recent backups", modeButton.AccessibleName);
        Assert.True(OwnVisible(openLog));
        Assert.True(!OwnVisible(refresh));
        Assert.True(OwnVisible(logLayout));
        Assert.True(!OwnVisible(historyLayout));
        update.Invoke(form, null);
        Assert.Equal(432, (int)root.RowStyles[2].Height);
        Assert.Equal(44 + 144, (int)root.RowStyles[4].Height);
        return Task.CompletedTask;
    }

    public static Task RetentionPreferenceSavesOnlyKeepLastBackups()
    {
        using var temp = new TempDirectory();
        var initial = BackupConfig.Defaults(temp.Path);
        initial.ModsDir = @"D:\SavedMods";
        initial.Theme = "System";
        ConfigStore.Save(temp.Path, initial);
        var config = ConfigStore.Load(temp.Path);
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var mods = (TextBox)typeof(MainForm).GetField("mods", flags)!.GetValue(form)!;
        var field = (TextBox)typeof(MainForm).GetField("keepLastBackups", flags)!.GetValue(form)!;
        mods.Text = @"D:\UnsavedTyping";
        form.SetKeepLastBackups(5);
        Assert.Equal(5, config.KeepLastBackups);
        Assert.Equal("5", field.Text);
        var saved = ConfigStore.Load(temp.Path);
        Assert.Equal(5, saved.KeepLastBackups);
        Assert.Equal("System", saved.Theme);
        Assert.Equal(@"D:\SavedMods", saved.ModsDir);
        var readConfig = (BackupConfig)typeof(MainForm).GetMethod("ReadConfig", flags)!.Invoke(form, null)!;
        Assert.Equal(5, readConfig.KeepLastBackups);
        field.Text = "abc";
        form.CommitRetentionInput();
        Assert.Equal("5", field.Text);
        field.Text = "-2";
        form.CommitRetentionInput();
        Assert.Equal("5", field.Text);
        field.Text = "7";
        form.CommitRetentionInput();
        Assert.Equal(7, config.KeepLastBackups);
        Assert.Equal(7, ConfigStore.Load(temp.Path).KeepLastBackups);
        form.SetKeepLastBackups(-3);
        Assert.Equal(0, config.KeepLastBackups);
        Assert.Equal("0", field.Text);
        Assert.Equal(0, ConfigStore.Load(temp.Path).KeepLastBackups);
        return Task.CompletedTask;
    }

    static void CreateHistoryBackup(string path, string generated)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = zip.CreateEntry("manifest/backup-report.txt");
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(
            $"XivBackup Report\nGenerated: {generated}\nWarnings (0):\nErrors (0):\n"));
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

    public static Task HistoryListHoverHitTesting()
    {
        using var list = new BackupHistoryList { Size = new Size(600, 200) };
        list.ApplyPalette(ThemePalette.For("Light"));
        var rows = new[]
        {
            new BackupHistoryListRow(HistoryEntry(), null),
            new BackupHistoryListRow(HistoryEntry("FFXIV-Backup-2026-12-29_091000.zip"), null)
        };
        list.SetRows(rows, "empty");
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        int header = (int)typeof(BackupHistoryList).GetProperty("HeaderHeight", flags)!.GetValue(list)!;
        int rowHeight = (int)typeof(BackupHistoryList).GetProperty("RowHeight", flags)!.GetValue(list)!;
        var rowIndexAt = typeof(BackupHistoryList).GetMethod("RowIndexAt", flags)!;
        Assert.Equal(-1, (int)rowIndexAt.Invoke(list, [new Point(10, 1)])!);
        Assert.Equal(0, (int)rowIndexAt.Invoke(list, [new Point(10, header + 1)])!);
        Assert.Equal(1, (int)rowIndexAt.Invoke(list, [new Point(10, header + rowHeight + 1)])!);
        Assert.Equal(-1, (int)rowIndexAt.Invoke(list, [new Point(10, header + rowHeight * 5)])!);
        var onMouseMove = typeof(BackupHistoryList).GetMethod("OnMouseMove", flags)!;
        onMouseMove.Invoke(list, [new MouseEventArgs(MouseButtons.None, 0, 10, header + rowHeight + 1, 0)]);
        Assert.Equal(1, (int)typeof(BackupHistoryList).GetProperty("HoveredIndex", flags)!.GetValue(list)!);
        return Task.CompletedTask;
    }

    public static Task CancelVerificationRestoresPreviousStatus()
    {
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var status = (Label)typeof(MainForm).GetField("status", flags)!.GetValue(form)!;
        typeof(MainForm).GetField("verifyingBackup", flags)!.SetValue(form, true);
        typeof(MainForm).GetField("statusBeforeVerifyKind", flags)!.SetValue(form, "Success");
        typeof(MainForm).GetField("statusBeforeVerifyText", flags)!
            .SetValue(form, "Backup verified: 2 entries match SHA-256.");
        typeof(MainForm).GetMethod("SetStatus", flags)!.Invoke(form, ["Running", "Verifying x.zip..."]);
        form.ShowActivityLog();
        Assert.Equal("Backup verified: 2 entries match SHA-256.", status.Text);
        Assert.Equal("Success", (string)typeof(MainForm).GetField("statusKind", flags)!.GetValue(form)!);
        Assert.Equal(false, (bool)typeof(MainForm).GetField("verifyingBackup", flags)!.GetValue(form)!);
        return Task.CompletedTask;
    }

    public static Task MainFormEncryptionOptionReadsAndSavesPreference()
    {
        foreach (bool enabled in new[] { false, true })
        {
            using var temp = new TempDirectory();
            var config = BackupConfig.Defaults(temp.Path);
            config.EncryptBackups = enabled;
            using var form = new MainForm(config, new BackupService(), temp.Path,
                null, new Version(1, 0, 0, 0), _ => true, () => false);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var box = (OptionCheckBox)typeof(MainForm).GetField("encryptBackup", flags)!.GetValue(form)!;
            Assert.Equal("Encrypt backup", box.Text);
            Assert.True(box.Detail.Contains("AES-256-GCM"));
            Assert.Equal(enabled, box.Checked);
            box.Checked = !enabled;
            var read = (BackupConfig)typeof(MainForm).GetMethod("ReadConfig", flags)!.Invoke(form, null)!;
            Assert.Equal(!enabled, read.EncryptBackups);
        }
        return Task.CompletedTask;
    }

    public static Task PasswordDialogValidatesAndMasks()
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var palette = ThemePalette.For(theme);
            using var fonts = new UiFonts();
            using var dialog = new BackupPasswordDialog(palette, fonts, 1.5, PasswordDialogMode.Create,
                "Encrypt backup", "Enter a password.", "Create Backup");
            Assert.Equal(AutoScaleMode.Dpi, dialog.AutoScaleMode);
            Assert.True(Math.Abs(dialog.ZoomFactor - 1.5) < 0.0001);
            Assert.True(dialog.PasswordBox.UseSystemPasswordChar && dialog.ConfirmBox!.UseSystemPasswordChar);
            Assert.Equal("Backup password", dialog.PasswordBox.AccessibleName);
            Assert.Equal("Confirm backup password", dialog.ConfirmBox!.AccessibleName);
            Assert.Equal(palette["Background"].ToArgb(), dialog.BackColor.ToArgb());
            Assert.Equal(palette["FailedText"].ToArgb(), dialog.ErrorLabel.ForeColor.ToArgb());
            Assert.True(dialog.AcceptButton == dialog.PrimaryButton);
            Assert.True(dialog.CancelButton == dialog.CancelButtonControl);

            dialog.PasswordBox.Text = "";
            dialog.ConfirmBox.Text = "";
            Assert.True(!dialog.ValidateAndCapture());
            Assert.Equal("Enter a password.", dialog.ErrorLabel.Text);
            Assert.True(dialog.ResultPassword is null);
            dialog.PasswordBox.Text = "short";
            dialog.ConfirmBox.Text = "short";
            Assert.True(!dialog.ValidateAndCapture());
            Assert.Equal("Use at least 8 characters.", dialog.ErrorLabel.Text);
            dialog.PasswordBox.Text = "password1";
            dialog.ConfirmBox.Text = "password2";
            Assert.True(!dialog.ValidateAndCapture());
            Assert.Equal("Passwords do not match.", dialog.ErrorLabel.Text);
            dialog.PasswordBox.Text = "password1";
            dialog.ConfirmBox.Text = "password1";
            Assert.True(dialog.ValidateAndCapture());
            Assert.Equal("", dialog.ErrorLabel.Text);
            Assert.Equal("password1", dialog.ResultPassword);
        }

        var light = ThemePalette.For("Light");
        using var promptFonts = new UiFonts();
        using var prompt = new BackupPasswordDialog(light, promptFonts, 1.0, PasswordDialogMode.Prompt,
            "Verify encrypted backup", "Enter the password.", "Verify",
            "Incorrect password, or the encrypted header is damaged.");
        Assert.True(prompt.ConfirmBox is null);
        Assert.Equal("Incorrect password, or the encrypted header is damaged.", prompt.ErrorLabel.Text);
        Assert.True(prompt.PasswordBox.UseSystemPasswordChar);
        prompt.PasswordBox.Text = "";
        Assert.True(!prompt.ValidateAndCapture());
        Assert.Equal("Enter the password.", prompt.ErrorLabel.Text);
        prompt.PasswordBox.Text = "x";
        Assert.True(prompt.ValidateAndCapture());
        Assert.Equal("x", prompt.ResultPassword);
        return Task.CompletedTask;
    }

    public static Task PasswordDialogScalesWithZoom()
    {
        var palette = ThemePalette.For("Light");
        using var fonts = new UiFonts(1.5);
        using var dialog = new BackupPasswordDialog(palette, fonts, 1.5, PasswordDialogMode.Create,
            "Encrypt backup", "Enter a password for this backup. It is not saved and cannot be recovered.",
            "Create Backup", "Incorrect password, or the encrypted header is damaged.");
        _ = dialog.Handle;
        dialog.PerformLayout();
        Application.DoEvents();
        Check(dialog.ClientSize.Width >= 600, $"width {dialog.ClientSize.Width}");
        Check(dialog.ClientSize.Height >= 450, $"height {dialog.ClientSize.Height}");
        int text = TextRenderer.MeasureText(dialog.PrimaryButton.Text, dialog.PrimaryButton.Font).Width;
        Check(dialog.PrimaryButton.ClientSize.Width >= text + 16,
            $"button {dialog.PrimaryButton.ClientSize.Width} text {text}");
        int errorText = TextRenderer.MeasureText(dialog.ErrorLabel.Text, dialog.ErrorLabel.Font).Width;
        Check(dialog.ErrorLabel.ClientSize.Width >= errorText, $"error {dialog.ErrorLabel.ClientSize.Width} text {errorText}");
        return Task.CompletedTask;
    }

    public static Task EncryptionLayoutFitsAtZoomAndMinimumSize()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var screen = Screen.PrimaryScreen?.WorkingArea ?? Rectangle.Empty;
            foreach (int zoom in new[] { 80, 90, 125, 150 })
            {
                int minWidth = (int)Math.Ceiling(920 * zoom / 100.0);
                int minHeight = (int)Math.Ceiling(720 * zoom / 100.0);
                if (zoom > 90 && (screen.Width < minWidth || screen.Height < minHeight)) continue;
                using var temp = new TempDirectory();
                var config = BackupConfig.Defaults(temp.Path);
                config.ZoomPercent = zoom;
                using var form = new MainForm(config, new BackupService(), temp.Path,
                    null, new Version(1, 0, 0, 0), _ => true, () => false);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                _ = form.Handle;
                form.ShowRecentBackups();
                form.Size = form.MinimumSize;
                typeof(MainForm).GetMethod("UpdateResponsiveLayout", flags)!.Invoke(form, null);
                form.PerformLayout();
                Application.DoEvents();
                T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
                foreach (string name in new[] { "includeMods", "includeOrphans", "includePenumbra", "includeJustBackup", "includeDalamud", "encryptBackup" })
                {
                    var option = Field<OptionCheckBox>(name);
                    Check(option.Height > 0, $"zoom {zoom} {name} height {option.Height}");
                    int s(int n) => UiDrawing.Scale(option, n);
                    int titleHeight = option.Height / 2 + s(3);
                    int detailHeight = option.Height - titleHeight + s(2);
                    using var detailFont = new Font(option.Font.FontFamily, Math.Max(8f, option.Font.Size - 1.5f), FontStyle.Regular);
                    int titleNeed = TextRenderer.MeasureText(option.Text, option.Font).Height;
                    int detailNeed = TextRenderer.MeasureText(option.Detail, detailFont).Height;
                    Check(titleHeight >= titleNeed && detailHeight >= detailNeed,
                        $"zoom {zoom} {name} height {option.Height}, title {titleHeight}/{titleNeed}, detail {detailHeight}/{detailNeed}");
                }
                foreach (string name in new[] { "verifyBackup", "openReport", "decryptBackup", "revealBackup", "deleteBackup", "cleanUpBackups", "compareRestore" })
                {
                    var button = Field<ThemeButton>(name);
                    int text = TextRenderer.MeasureText(button.Text, button.Font).Width;
                    int pad = UiDrawing.Scale(button, 8);
                    Check(button.ClientSize.Width >= text + pad,
                        $"zoom {zoom} {name} width {button.ClientSize.Width}, text {text} + {pad}");
                }
            }
            return Task.CompletedTask;
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    public static Task HistoryDecryptEnablementFollowsSelection()
    {
        using var temp = new TempDirectory();
        using var form = new MainForm(BackupConfig.Defaults(temp.Path), new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var list = (BackupHistoryList)typeof(MainForm).GetField("backupList", flags)!.GetValue(form)!;
        var decrypt = (ThemeButton)typeof(MainForm).GetField("decryptBackup", flags)!.GetValue(form)!;
        var update = typeof(MainForm).GetMethod("UpdateHistoryActions", flags)!;
        Assert.Equal("Decrypt", decrypt.Text);
        Assert.Equal("Decrypt selected backup", decrypt.AccessibleName);
        Assert.True(!decrypt.Enabled);
        var encrypted = new BackupHistoryEntry(@"C:\backups\FFXIV-Backup-2026-12-30_140200.zip",
            "FFXIV-Backup-2026-12-30_140200.zip", new DateTime(2026, 12, 30, 14, 2, 0), 512,
            BackupReportStatus.Encrypted, 0, 0, BackupChecksumState.Encrypted, "Password required", true);
        list.SetRows([new BackupHistoryListRow(encrypted, null)], "empty");
        update.Invoke(form, null);
        Assert.True(decrypt.Enabled);
        var plain = new BackupHistoryEntry(@"C:\backups\FFXIV-Backup-2026-12-29_140200.zip",
            "FFXIV-Backup-2026-12-29_140200.zip", new DateTime(2026, 12, 29, 14, 2, 0), 512,
            BackupReportStatus.Ok, 0, 0, BackupChecksumState.Sha256, "");
        list.SetRows([new BackupHistoryListRow(plain, null)], "empty");
        update.Invoke(form, null);
        Assert.True(!decrypt.Enabled);
        return Task.CompletedTask;
    }

    public static async Task EncryptedReportExtractionUsesPassword()
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            using var temp = new TempDirectory();
            string path = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-29_091000.zip");
            const string password = "correct horse";
            await new VerifiedZipWriter { EncryptionIterationsOverride = 1000 }.WriteAsync(path,
                [new("RESTORE.md", Content: Encoding.UTF8.GetBytes("restore"), Required: true)],
                _ => "Encrypted report body", default, new BackupEncryption(password));
            string report = await MainForm.ExtractReportToTempAsync(path, password, default);
            Assert.Equal("Encrypted report body", File.ReadAllText(report));
            await Assert.ThrowsAsync<BackupPasswordException>(() =>
                MainForm.ExtractReportToTempAsync(path, "wrong password", default));
            await Assert.ThrowsAsync<BackupPasswordRequiredException>(() =>
                MainForm.ExtractReportToTempAsync(path, null, default));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    public static Task HistoryScanEnablesActionsAfterCompletion()
    {
        using var temp = new TempDirectory();
        string outDir = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(outDir);
        CreateHistoryBackup(Path.Combine(outDir, "FFXIV-Backup-2026-12-29_091000.zip"), "2026-12-29 09:10:00");
        CreateHistoryBackup(Path.Combine(outDir, "FFXIV-Backup-2026-12-28_091000.zip"), "2026-12-28 09:10:00");
        var config = BackupConfig.Defaults(temp.Path);
        config.OutputDir = outDir;
        config.KeepLastBackups = 1;
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            _ = form.Handle;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
            form.ShowRecentBackups();
            var list = Field<BackupHistoryList>("backupList");
            var verify = Field<ThemeButton>("verifyBackup");
            var open = Field<ThemeButton>("openReport");
            var reveal = Field<ThemeButton>("revealBackup");
            var delete = Field<ThemeButton>("deleteBackup");
            var cleanup = Field<ThemeButton>("cleanUpBackups");
            Assert.True(PumpUntil(() => list.SelectedRow is not null && verify.Enabled));
            Assert.True(open.Enabled && reveal.Enabled && delete.Enabled);
            Assert.True(cleanup.Enabled);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
        return Task.CompletedTask;
    }

    public static Task HistoryRefreshAfterOutputChangeUsesNewFolder()
    {
        using var temp = new TempDirectory();
        string dirA = Path.Combine(temp.Path, "a"), dirB = Path.Combine(temp.Path, "b");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        CreateHistoryBackup(Path.Combine(dirA, "FFXIV-Backup-2026-12-29_091000.zip"), "2026-12-29 09:10:00");
        CreateHistoryBackup(Path.Combine(dirB, "FFXIV-Backup-2026-12-28_203100.zip"), "2026-12-28 20:31:00");
        var config = BackupConfig.Defaults(temp.Path);
        config.OutputDir = dirA;
        using var form = new MainForm(config, new BackupService(), temp.Path,
            null, new Version(1, 0, 0, 0), _ => true, () => false);
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            _ = form.Handle;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(MainForm).GetField(name, flags)!.GetValue(form)!;
            form.ShowRecentBackups();
            var list = Field<BackupHistoryList>("backupList");
            var output = Field<TextBox>("output");
            var verify = Field<ThemeButton>("verifyBackup");
            Assert.True(PumpUntil(() => list.SelectedRow?.Entry.FileName == "FFXIV-Backup-2026-12-29_091000.zip"));
            output.Text = dirB;
            var refresh = typeof(MainForm).GetMethod("RefreshHistoryAfterOutputChange", flags)!;
            refresh.Invoke(form, null);
            Assert.True(PumpUntil(() => list.SelectedRow?.Entry.FileName == "FFXIV-Backup-2026-12-28_203100.zip"));
            Assert.True(verify.Enabled);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
        return Task.CompletedTask;
    }

    public static Task ExtractReportToTempWritesReportText()
    {
        using var temp = new TempDirectory();
        var zipPath = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-29_091000.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("manifest/backup-report.txt");
            using var stream = entry.Open();
            var bytes = Encoding.UTF8.GetBytes("Report body");
            stream.Write(bytes);
        }
        var reportPath = MainForm.ExtractReportToTemp(zipPath);
        Assert.True(File.Exists(reportPath) && File.ReadAllText(reportPath) == "Report body");
        var bad = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-28_091000.zip");
        File.WriteAllText(bad, "not a zip");
        bool threw = false;
        try { MainForm.ExtractReportToTemp(bad); } catch (InvalidDataException) { threw = true; }
        Assert.True(threw);
        return Task.CompletedTask;
    }

    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    static double Contrast(Color a, Color b)
    {
        double first = Luminance(a), second = Luminance(b);
        if (first < second) (first, second) = (second, first);
        return (first + 0.05) / (second + 0.05);
    }

    static double Luminance(Color color) =>
        0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);

    static double Channel(byte value)
    {
        var channel = value / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
