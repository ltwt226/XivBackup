using XivBackup.Core;

namespace XivBackup.Tests;

internal static class ThemeTests
{
    public static Task ExplicitPreferencesSkipWindowsProbe()
    {
        Assert.Equal("Light", ThemeResolver.Resolve("Light", () => throw new InvalidOperationException("Probe should not run.")));
        Assert.Equal("Dark", ThemeResolver.Resolve("Dark", () => throw new InvalidOperationException("Probe should not run.")));
        return Task.CompletedTask;
    }

    public static Task SystemFollowsWindowsAppTheme()
    {
        Assert.Equal("Dark", ThemeResolver.Resolve("System", () => true));
        Assert.Equal("Light", ThemeResolver.Resolve("System", () => false));
        Assert.Equal("Dark", ThemeResolver.Resolve(null, () => true));
        Assert.Equal("Dark", ThemeResolver.Resolve("unknown", () => true));
        return Task.CompletedTask;
    }

    public static Task UnavailableWindowsThemeFallsBackToLight()
    {
        Assert.Equal("Light", ThemeResolver.Resolve("System", () => null));
        Assert.Equal("Light", ThemeResolver.Resolve("System", () => throw new UnauthorizedAccessException("Simulated registry failure.")));
        return Task.CompletedTask;
    }

    public static Task TogglingFromResolvedPaletteChoosesOpposite()
    {
        Assert.Equal("Light", ThemeResolver.Toggle("Dark"));
        Assert.Equal("Dark", ThemeResolver.Toggle("Light"));
        return Task.CompletedTask;
    }

    public static Task WindowsRegistryValueInterpretation()
    {
        Assert.Equal<bool?>(true, ThemeResolver.InterpretRegistryValue(0));
        Assert.Equal<bool?>(false, ThemeResolver.InterpretRegistryValue(1));
        Assert.Equal<bool?>(null, ThemeResolver.InterpretRegistryValue(2));
        Assert.Equal<bool?>(null, ThemeResolver.InterpretRegistryValue("0"));
        Assert.Equal<bool?>(null, ThemeResolver.InterpretRegistryValue(null));
        return Task.CompletedTask;
    }
}
