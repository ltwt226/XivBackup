# Default Windows Theme Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make XivBackup follow the Windows app theme on every launch until the user saves an explicit Light or Dark choice.

**Architecture:** Extend `BackupConfig.Theme` with a `System` preference and keep the configured preference separate from the resolved palette. Core normalizes preferences and resolves `System` through an injectable probe; the WinForms app supplies the registry probe and exposes an injectable probe through the existing UI smoke seam.

**Tech Stack:** .NET 10, WinForms, `System.Text.Json`, Windows registry (`Microsoft.Win32.Registry`), existing console test runner and UI smoke launcher.

**Spec:** `docs/superpowers/specs/2026-12-30-windows-theme-default-design.md`

## Global Constraints

- Read `AppsUseLightTheme` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`; `0` means dark, `1` means light, and every other or unavailable value falls back to light.
- Existing valid saved `Light` and `Dark` preferences stay explicit, including values written by older backup runs.
- Starting a backup while the preference is `System` must preserve `System`; never write the resolved palette into `config.json`.
- Do not follow Windows theme changes while the app is open, and do not add a third visible theme control.
- Keep backup contents, paths, update checks and settings-save behavior unchanged.

## Review Focus

- Existing configs holding `Light` or `Dark` must not start following Windows after an upgrade.
- A backup started while still automatic must save `System`, not the resolved palette.
- Missing, wrong-type, out-of-range or unreadable `AppsUseLightTheme` values must fall back to Light.
- Clicking the theme button from a system-dark window must save explicit `Light`, and from a system-light window explicit `Dark`.
- Explicit preferences must resolve without consulting the Windows probe.

---

### Task 1: Add the `System` preference to configuration

**Files:** modify `src/XivBackup.Core/BackupConfig.cs`, `tests/XivBackup.Tests/ConfigTests.cs`, `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** `BackupConfig.Theme` defaults to `"System"`; `BackupConfig.NormalizeTheme(string? theme) -> string` returns `"Dark"`, `"Light"` or `"System"`.

- [ ] **Step 1: Update and add the failing configuration tests**

In `ConfigTests.cs`, rename `LegacyConfigDefaultsToLight` to `LegacyConfigDefaultsToSystem` and `InvalidThemeDefaultsToLight` to `InvalidThemeDefaultsToSystem`, expecting `"System"` in both. Add:

```csharp
public static Task FreshConfigDefaultsToSystem()
{
    using var temp = new TempDirectory();
    Assert.Equal("System", BackupConfig.Defaults(temp.Path).Theme);
    Assert.Equal("System", ConfigStore.Load(temp.Path).Theme);
    return Task.CompletedTask;
}

public static Task NormalizeThemeCanonicalizesValues()
{
    Assert.Equal("Light", BackupConfig.NormalizeTheme("light"));
    Assert.Equal("Dark", BackupConfig.NormalizeTheme("DARK"));
    Assert.Equal("System", BackupConfig.NormalizeTheme("system"));
    Assert.Equal("System", BackupConfig.NormalizeTheme(null));
    Assert.Equal("System", BackupConfig.NormalizeTheme("unknown"));
    return Task.CompletedTask;
}

public static Task ExplicitSavedThemeStaysExplicit()
{
    using var temp = new TempDirectory();
    foreach (var theme in new[] { "Light", "Dark" })
    {
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), $"{{\"Theme\":\"{theme}\"}}");
        Assert.Equal(theme, ConfigStore.Load(temp.Path).Theme);
    }
    return Task.CompletedTask;
}

public static Task SystemThemeRoundTripsThroughSave()
{
    using var temp = new TempDirectory();
    ConfigStore.Save(temp.Path, BackupConfig.Defaults(temp.Path));
    Assert.Equal("System", ConfigStore.Load(temp.Path).Theme);
    Assert.True(File.ReadAllText(Path.Combine(temp.Path, "config.json")).Contains("\"Theme\": \"System\""));
    return Task.CompletedTask;
}
```

In `Program.cs`, replace the two old config entries and add the new ones:

```csharp
("Fresh config defaults to system", ConfigTests.FreshConfigDefaultsToSystem),
("Legacy config defaults to system", ConfigTests.LegacyConfigDefaultsToSystem),
("Invalid theme defaults to system", ConfigTests.InvalidThemeDefaultsToSystem),
("Normalization canonicalizes theme values", ConfigTests.NormalizeThemeCanonicalizesValues),
("Explicit saved theme stays explicit", ConfigTests.ExplicitSavedThemeStaysExplicit),
("Round trip preserves theme and paths", ConfigTests.RoundTripPreservesThemeAndPaths),
("System theme round trips through save", ConfigTests.SystemThemeRoundTripsThroughSave),
```

- [ ] **Step 2: Run the tests and confirm the new expectations fail**

Run: `dotnet run --project tests/XivBackup.Tests`

Expected: failures for `Fresh config defaults to system`, `Legacy config defaults to system`, `Invalid theme defaults to system`, `Normalization canonicalizes theme values`, and `System theme round trips through save`.

- [ ] **Step 3: Implement the `System` normalization**

In `BackupConfig.cs`, set the default to `"System"` and normalize `"Dark"`/`"Light"` case-insensitively, returning `"System"` for every other value including null:

```csharp
public string Theme { get; set; } = "System";

public static string NormalizeTheme(string? theme) =>
    string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) ? "Dark" :
    string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "System";
```

- [ ] **Step 4: Run the tests and confirm they pass**

Run: `dotnet run --project tests/XivBackup.Tests` — expected `33/33 passed`.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupConfig.cs tests/XivBackup.Tests/ConfigTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Add System theme preference to config"
```

---

### Task 2: Resolve theme preferences in Core

**Files:** create `src/XivBackup.Core/ThemeResolver.cs`, create `tests/XivBackup.Tests/ThemeTests.cs`, modify `tests/XivBackup.Tests/Program.cs`.

**Interfaces:** produces `ThemeResolver.Resolve(string? preference, Func<bool?> isWindowsDark) -> string`, `ThemeResolver.InterpretRegistryValue(object? value) -> bool?`, and `ThemeResolver.Toggle(string activeTheme) -> string`.

- [ ] **Step 1: Write the failing tests**

Create `ThemeTests.cs`:

```csharp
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
```

Register these in `Program.cs` after the config tests:

```csharp
("Explicit preferences skip Windows probe", ThemeTests.ExplicitPreferencesSkipWindowsProbe),
("System follows Windows app theme", ThemeTests.SystemFollowsWindowsAppTheme),
("Unavailable Windows theme falls back to light", ThemeTests.UnavailableWindowsThemeFallsBackToLight),
("Toggling from resolved palette chooses opposite", ThemeTests.TogglingFromResolvedPaletteChoosesOpposite),
("Windows registry value interpretation", ThemeTests.WindowsRegistryValueInterpretation),
```

- [ ] **Step 2: Run the tests and confirm the build fails**

Run: `dotnet run --project tests/XivBackup.Tests` — expected compile error `CS0103` for missing `ThemeResolver`.

- [ ] **Step 3: Implement `ThemeResolver`**

Create `ThemeResolver.cs` as a public static class in `XivBackup.Core`:

- `Resolve`: normalize the preference; return explicit `Light`/`Dark` immediately. For `System`, call the probe inside `try`/`catch (Exception)`, returning `"Dark"` only when it returns `true`, otherwise `"Light"`.
- `InterpretRegistryValue`: return `true` for int `0`, `false` for int `1`, and `null` for anything else.
- `Toggle`: return `"Light"` for `"Dark"`, otherwise `"Dark"`.

- [ ] **Step 4: Run the tests and confirm they pass**

Run: `dotnet run --project tests/XivBackup.Tests` — expected `38/38 passed`.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/ThemeResolver.cs tests/XivBackup.Tests/ThemeTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Resolve system theme preference"
```

---

### Task 3: Wire the Windows theme probe into the WinForms app

**Files:** create `src/XivBackup.App/WindowsTheme.cs`, modify `src/XivBackup.App/MainForm.cs`, modify `tests/XivBackup.UiSmoke/Program.cs`.

**Interfaces:** consumes the three `ThemeResolver` methods; produces `WindowsTheme.IsDarkAppTheme() -> bool?` and an optional `Func<bool?>? isWindowsDark = null` last constructor parameter on `MainForm`.

- [ ] **Step 1: Add the registry probe**

Create `WindowsTheme.cs` with internal static `bool? IsDarkAppTheme()`:

- Open `Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")`.
- Return `ThemeResolver.InterpretRegistryValue(key?.GetValue("AppsUseLightTheme"))`.
- Catch `SecurityException`, `UnauthorizedAccessException`, `IOException`, and `PlatformNotSupportedException`, returning `null`.

- [ ] **Step 2: Resolve the palette in `MainForm` while keeping the preference**

Add the trailing constructor parameter `Func<bool?>? isWindowsDark = null` and replace `palette = ThemePalette.For(config.Theme);` with:

```csharp
var readWindowsTheme = isWindowsDark ?? new Func<bool?>(WindowsTheme.IsDarkAppTheme);
palette = ThemePalette.For(ThemeResolver.Resolve(config.Theme, readWindowsTheme));
```

Leave `config.Theme` unchanged and leave `ReadConfig` unchanged so backup saves preserve `System`. In `ToggleTheme`, replace `config.Theme = palette.Name == "Dark" ? "Light" : "Dark";` with `config.Theme = ThemeResolver.Toggle(palette.Name);`; the existing load-modify-save flow after it stays the same.

- [ ] **Step 3: Add the deterministic `system-dark` UI smoke scenario**

In `tests/XivBackup.UiSmoke/Program.cs`, add `"system-dark"` to the allowed scenario check, its error message, and the combo box items. Pass `isWindowsDark: () => scenario == "system-dark"` as the last named argument to `new MainForm(...)`. All other scenarios keep resolving `System` to Light through the injected probe.

- [ ] **Step 4: Build the solution**

Run: `dotnet build XivBackup.slnx` — expected success.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.App/WindowsTheme.cs src/XivBackup.App/MainForm.cs tests/XivBackup.UiSmoke/Program.cs
git commit -m "Use Windows app theme until user chooses"
```

---

### Task 4: Update documentation and verify the complete change

**Files:** modify `README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`.

- [ ] **Step 1: Update the documentation**

- `README.md`: append `Until you choose one, XivBackup follows the Windows app theme on each launch.` to the **Dark mode** and **Light mode** bullet.
- `docs/user-guide.md`: replace `Starting with no saved preference uses light mode. The theme button saves your choice for the next launch.` with `With no saved preference, XivBackup follows the Windows app theme on each launch and falls back to light mode if Windows' setting cannot be read. The theme button saves an explicit light or dark choice for the next launch.`
- `docs/development.md`: replace the `## Theme behavior` section with: a new config stores `Theme: "System"`; each launch resolves `System` from `AppsUseLightTheme` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` (`0` = dark, `1` = light), falling back to light when unavailable or unexpected; switching themes saves explicit `Light` or `Dark` immediately without saving other edits; backup saves preserve `System`; the app does not follow Windows theme changes while open.
- `docs/ui-smoke-checklist.md`: add a `## Default theme` section with unchecked items to (a) launch with a fresh `--data-dir` in dark Windows, confirm dark, switch to light, restart and confirm light persists; (b) run `dotnet run --project tests/XivBackup.UiSmoke -- system-dark`, confirm the workspace and title bar open dark and the button offers **Light mode**.

- [ ] **Step 2: Run the complete verification**

Run:

```text
dotnet run --project tests/XivBackup.Tests
dotnet build XivBackup.slnx
```

Expected: `38/38 passed` with no `FAIL` lines, and a successful build. When a Windows desktop is available, also run `dotnet run --project tests/XivBackup.UiSmoke -- system-dark` and confirm the dark workspace and **Light mode** button.

- [ ] **Step 3: Commit**

```bash
git add README.md docs/user-guide.md docs/development.md docs/ui-smoke-checklist.md
git commit -m "Document Windows theme default"
```
