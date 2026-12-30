using System.Drawing;
using System.Windows.Forms;
using XivBackup.App;

namespace XivBackup.Tests;

internal static class AppPresentationTests
{
    public static Task PaletteInputBordersMeetContrast()
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var palette = ThemePalette.For(theme);
            foreach (var background in new[] { "Surface", "Input" })
                Assert.True(Contrast(palette["BorderStrong"], palette[background]) >= 3.0);
        }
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
