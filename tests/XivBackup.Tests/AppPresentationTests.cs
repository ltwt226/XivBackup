using System.Drawing;
using System.Windows.Forms;
using XivBackup.App;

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
            ("BorderStrong","Surface"), ("BorderStrong","Input")
        };
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var p = ThemePalette.For(theme);
            foreach (var (fg, bg) in textPairs) Assert.True(Contrast(p[fg], p[bg]) >= 4.5);
            foreach (var (fg, bg) in uiPairs) Assert.True(Contrast(p[fg], p[bg]) >= 3.0);
        }
        return Task.CompletedTask;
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
