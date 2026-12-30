# UI Modernization Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Rebuild the XivBackup WinForms workspace as a flat, dense Windows 11 utility with a plum signal color, neutral surfaces, clear action hierarchy, and a collapsible neutral activity panel.

**Architecture:** Keep all work in `src/XivBackup.App`. Replace the palette and restyle the custom controls first, add font/layout helpers with pure tests, then recompose `MainForm` around a five-row root grid and finish with the collapsible activity panel and update-notice restyle. `XivBackup.Core`, backup formats and expected fixtures do not change.

**Tech Stack:** .NET 10, WinForms custom painting, `System.Drawing`, existing console test runner and UI smoke launcher.

**Spec:** `docs/superpowers/specs/2026-12-30-ui-modernization-design.md`

## Global Constraints

- Keep `ClientSize = 1080×760` and `MinimumSize = 920×720`; keep Per-Monitor V2 DPI awareness and scale all custom-drawn geometry through `UiDrawing.Scale`/`DeviceDpi`.
- Use the exact palette values and typography roles in the spec. Never hard-code hex colors in controls; surfaces stay neutral, with plum only for primary action, selection, focus, running/ready status and brand.
- Do not change backup, report, ZIP, update-checking, logging or `config.json` behavior. Preserve theme rules: `System` is the launch default, explicit Light/Dark saves immediately without saving path edits, and saving settings during a backup preserves `System`.
- Keep **Create Backup** the only accent-filled button. No Mica, no new packages, no persisted activity state, no new zoom/history features.
- All tests and smoke runs use temporary data directories and synthetic inputs; never touch live FFXIV/mod folders.
- Update docs and refresh `docs/images/workspace-light.png` and `docs/images/workspace-dark.png`; update expected backup fixtures only if a test proves an intentional output change (none expected).

## Review Focus

- Opening the `minimum` window (920×720 outer) with an update notice visible and the activity log expanded must keep the full settings surface visible and never overlap the notice; the log body flexes 72–144px instead.
- Windows without Segoe UI Variable or Cascadia Mono must not fall back to missing-family substitution; fonts must resolve to Segoe UI and Consolas.
- The now icon-only theme button must still preserve `System` launch resolution, immediate explicit save without touching unsaved paths, and preserve `System` on backup saves; its tooltip/accessible name must say which mode it switches to.
- Starting a backup must auto-expand a collapsed activity log and show progress; hiding it during a run must stay hidden until the next run, progress must disappear when idle, and the hint must distinguish empty vs hidden content.
- Unchecking **Mod manifest** must disable **Orphaned entries**, show `Requires Mod manifest`, and re-checking must restore both the enabled state and `Include uninstalled mods`.

---

### Task 1: Plum and neutral palette with a flat brand mark

**Files:**
- Modify: `src/XivBackup.App/ThemePalette.cs`, `src/XivBackup.App/ModernControls.cs` (`BrandMark` only), `tests/XivBackup.Tests/AppPresentationTests.cs`, `tests/XivBackup.Tests/Program.cs`
- Test: `tests/XivBackup.Tests/AppPresentationTests.cs`

**Interfaces:**
- Consumes: existing `ThemePalette.For(string theme)` and `ThemePalette[string key]`.
- Produces: `ThemePalette` with the 20 keys and exact Light/Dark values in the spec palette table; `BrandStart`/`BrandEnd` are removed. `BrandMark.ApplyPalette(ThemePalette p)` paints a flat `Accent` square with a `PrimaryText` icon.

- [x] **Step 1: Write the failing palette tests**

In `AppPresentationTests.cs`, replace `PaletteInputBordersMeetContrast` with two tests. `PaletteUsesExpectedTokens` builds expected Light/Dark dictionaries for all 20 palette keys with the exact hex values from the spec table and asserts `ColorTranslator.FromHtml(...).ToArgb()` equals `ThemePalette.For(theme)[key].ToArgb()` for each. `PaletteMeetsContrast` keeps the existing `Contrast` helper and asserts:

```csharp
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
```

In `Program.cs`, replace the `Palette input borders meet contrast` entry with:

```csharp
("Palette uses plum and neutral tokens", AppPresentationTests.PaletteUsesExpectedTokens),
("Palette meets contrast requirements", AppPresentationTests.PaletteMeetsContrast),
```

- [x] **Step 2: Run the tests to verify failure**

Run: `dotnet run --project tests/XivBackup.Tests`
Expected: the new palette token test fails on the old indigo values.

- [x] **Step 3: Implement the new palette and flat `BrandMark`**

Replace the two palette dictionaries in `ThemePalette.cs` with the exact Light/Dark table from the spec (20 keys; delete `BrandStart` and `BrandEnd`). In `ModernControls.cs`, change `BrandMark` to store only `accent` and `ink`; `ApplyPalette` reads `p["Accent"]` and `p["PrimaryText"]`; `OnPaint` fills a rounded square with radius `UiDrawing.Scale(this, 8)` using a solid `SolidBrush`, then draws the existing stacked-layers geometry with the `PrimaryText` pen. Remove the `LinearGradientBrush`.

- [x] **Step 4: Run the tests to verify they pass**

Run: `dotnet run --project tests/XivBackup.Tests`
Expected: all tests pass, including the two palette tests (`55/55 passed`).

- [x] **Step 5: Commit**

```powershell
git add src/XivBackup.App/ThemePalette.cs src/XivBackup.App/ModernControls.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Adopt plum and neutral palette"
```

---

### Task 2: Font helper with Windows fallback selection

**Files:**
- Create: `src/XivBackup.App/UiFonts.cs`
- Test: `tests/XivBackup.Tests/AppPresentationTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces: `UiFontCatalog.Resolve(IReadOnlySet<string> installed)` returning `UiFontFamilies(string Display, string Text, string Mono)`; `UiFonts : IDisposable` with `Title`, `Section`, `Body`, `BodyStrong`, `Caption`, `Path`, `Log` `Font` properties.

- [x] **Step 1: Write the failing font-selection test**

Add to `AppPresentationTests.cs`:

```csharp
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
```

Register `("UI fonts choose installed families with fallbacks", AppPresentationTests.UiFontsChooseInstalledFamiliesWithFallbacks)` in `Program.cs`.

- [x] **Step 2: Run the tests to verify failure**

Run: `dotnet run --project tests/XivBackup.Tests`
Expected: build fails because `UiFontCatalog`/`UiFontFamilies` do not exist yet.

- [x] **Step 3: Implement `UiFonts.cs`**

Create the file with `UiFontFamilies`, `UiFontCatalog.Resolve` (choose Segoe UI Variable Display/Text when present, otherwise Segoe UI; choose Cascadia Mono when present, otherwise Consolas), and `UiFonts`:

```csharp
internal sealed class UiFonts : IDisposable
{
    public Font Title { get; }       // 15pt   Display bold
    public Font Section { get; }     // 10.5pt Text bold
    public Font Body { get; }        // 10.5pt Text regular
    public Font BodyStrong { get; }  // 10.5pt Text bold
    public Font Caption { get; }     // 9pt    Text regular
    public Font Path { get; }        // 9.75pt Mono regular
    public Font Log { get; }         // 9pt    Mono regular
    public UiFonts() { /* resolve installed families and create Point-size fonts */ }
    public void Dispose() { /* dispose all seven fonts */ }
}
```

Read installed family names from `new InstalledFontCollection().Families` (dispose the collection). Use `GraphicsUnit.Point` so the sizes render at the spec's pixel ramp at 96 DPI.

- [x] **Step 4: Run the tests to verify they pass**

Run: `dotnet run --project tests/XivBackup.Tests`
Expected: all tests pass (`56/56 passed`).

- [x] **Step 5: Commit**

```powershell
git add src/XivBackup.App/UiFonts.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Add UI font fallback helper"
```

---

### Task 3: Restyle shared controls and theme applier roles

**Files:**
- Modify: `src/XivBackup.App/ThemeButton.cs`, `src/XivBackup.App/ThemeProgressBar.cs`, `src/XivBackup.App/ModernControls.cs` (`RoundedSurface`, `OptionCheckBox`, `StatusMark`), `src/XivBackup.App/ThemeApplier.cs`

**Interfaces:**
- Consumes: `ThemePalette` keys from Task 1; existing `UiDrawing.Scale`/`Rounded`.
- Produces: `ThemeButton` variants by `Tag` (`"primary"`, `"secondary"`, anything else = ghost); `OptionCheckBox.Detail` becomes settable; `ThemeProgressBar` draws a 4px rounded `Border` track with `Accent` fill; `ThemeApplier.Apply` supports roles `"surface"`, `"hairline"`, `"log"`, `"muted"`, `"input"`, panel/notice surfaces, and `OptionCheckBox` surface backgrounds.

- [x] **Step 1: Implement `ThemeButton` variants**

In `ThemeButton.OnPaint` use `UiDrawing.Scale(this, 4)` corners. Ghost: transparent fill (clear `Parent?.BackColor`), `Ink` text/icon, `Hover` fill while hovered/pressed, no outline, `DisabledText` when disabled. Primary: `Accent` fill, `PrimaryText` text/icon, `PrimaryHover` on hover/press, `DisabledBack`/`DisabledText` when disabled. Secondary: `Surface` fill, 1px `BorderStrong` outline, `Ink` text/icon, `Hover` on hover/press, `DisabledBack`/`DisabledText` when disabled, and `BorderStrong` outline. Keep the 16px icon, 6px icon gap, centered content, and ellipsis. When `Text` is empty, center the icon only. Draw a 2px inset focus ring using `Accent` (ghost/secondary) or `PrimaryText` (primary).

- [x] **Step 2: Restyle `OptionCheckBox`, `StatusMark`, `RoundedSurface`, and `ThemeProgressBar`**

- `OptionCheckBox`: change `Detail` to `internal string Detail { get; set; } = "";`. Paint on `p["Surface"]`; hover `Hover` fill at radius 4 only when enabled; 18px box at radius 4; checked+enabled = `Accent` fill and `PrimaryText` check; unchecked+enabled = `Input` fill + `BorderStrong` outline; disabled = `DisabledBack` fill + `DisabledText` outline/check; enabled title `Ink`, enabled detail `Muted`, disabled title/detail `DisabledText`; detail font is `Font.Size - 1.5f`; 2px `Accent` focus outline inset 1px at radius 4.
- `StatusMark`: 8px dot via `UiDrawing.Scale(this, 8)`.
- `RoundedSurface`: keep `CornerRadius`, `Highlighted`, and fill/edge behavior; no default change required.
- `ThemeProgressBar`: in `OnPaint`, fill a rounded 4px-high track with `Border` and the active/completed portion with `Accent` (use rounded clipping for the fill and indeterminate segment); remove the rectangular outline. In `ApplyPalette`, use `track = palette["Border"]; fill = palette["Accent"];`. Keep the accessible role/value behavior unchanged.

- [x] **Step 3: Update `ThemeApplier` roles**

Apply palette recursively. For `RoundedSurface`: `role == "input"` uses `Input`/`BorderStrong`, otherwise `Surface`/`Border`, and `ForeColor = Accent`. For `OptionCheckBox`, set `BackColor = p["Surface"]`. For `StatusMark`, set `BackColor = p["Background"]`. In the post-recursion role switch support:

```csharp
case "surface": root.BackColor = p["Surface"]; break;
case "hairline": root.BackColor = p["Border"]; break;
case "muted": root.ForeColor = p["Muted"]; break;
case "log": root.BackColor = p["Log"]; root.ForeColor = p["LogText"]; break;
```

Keep temporary compatibility for `"cardbody"`/`"logframe"`/`"loglayout"` until Tasks 4–5 remove the old log layout, then delete those cases in Task 5. Keep `BrandMark`, `ThemeButton`, `LogScrollBar`, `ThemeProgressBar`, title-bar DWM calls, and `Status` unchanged in contract.

- [x] **Step 4: Build and run the existing tests**

Run: `dotnet build XivBackup.slnx -c Release`
Run: `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build succeeds and all 56 tests pass.

- [x] **Step 5: Commit**

```powershell
git add src/XivBackup.App/ThemeButton.cs src/XivBackup.App/ThemeProgressBar.cs src/XivBackup.App/ModernControls.cs src/XivBackup.App/ThemeApplier.cs
git commit -m "Restyle shared controls and palette roles"
```

---

### Task 4: Recompose the header, flat settings surface, output strip and action row

**Files:**
- Modify: `src/XivBackup.App/MainForm.cs`, `src/XivBackup.App/MainForm.Updates.cs` (`checkUpdates` field and initialization only)

**Interfaces:**
- Consumes: `UiFonts` (Task 2), palette/button/control roles (Tasks 1 and 3).
- Produces: root grid fields `rootLayout` (5 rows) and `feedback` (2 rows); `ShowBackupProgress(bool visible)`; `FieldFrame(TextBox box, string accessibleName, UiFonts fonts)`, `PathRow(...)`, `AddCheck(...)`, `SyncOrphanOption()` helpers; relocated `openOutput` in the destination strip; icon-only `theme`; tab order for the Task 4 regions.

- [x] **Step 1: Update fields, font ownership and theme tooltip**

In `MainForm`, add `readonly UiFonts fonts;`, `readonly ToolTip tips = new();`, `readonly TableLayoutPanel rootLayout;`, `readonly TableLayoutPanel feedback;`. Change `theme` to an icon-only 32×32 button: `Tag = "theme"`, `Dock = DockStyle.Fill`, `Margin = new(0, 8, 0, 8)`, `AccessibleName = "Switch theme"`, no `Text`. Keep `openLog` declared; it will be parented in Task 5. Remove the inline fonts on `status` and `log`, and set `status.Font = fonts.BodyStrong`, `log.Font = fonts.Log` in the constructor. Create `fonts = new UiFonts()` at the start of the constructor. Dispose `tips` and `fonts` in a `Dispose(bool)` override. Replace the local archive tooltip with `tips.SetToolTip(archive, ...)` and add `tips.SetToolTip(openOutput, "Open the output folder or select the last backup")`.

In `ApplyTheme`, set:

```csharp
string mode = palette.Name == "Dark" ? "Switch to light mode" : "Switch to dark mode";
theme.AccessibleName = mode;
theme.Text = "";
theme.Icon = palette.Name == "Dark" ? ButtonIcon.Sun : ButtonIcon.Moon;
tips.SetToolTip(theme, mode);
```

Keep `ToggleTheme` unchanged.

- [x] **Step 2: Replace the root grid and header/workspace/action layout**

Build the root with `rootLayout = Grid(1, 5); rootLayout.Dock = DockStyle.Fill; rootLayout.Padding = new(24, 16, 24, 16);` and row styles `48 Absolute`, `0 Absolute` (update notice), `100 Percent` (workspace), `60 Absolute` (48px action row plus 12px bottom margin), `44 Absolute` (reserved for Task 5 activity). Set `TabIndex` on root children in order: header 0, notice 1, workspace 2, actions 3, activity 4.

- Header: columns `48 Absolute`, `100 Percent`, `124 Absolute`, `32 Absolute`; row 48. Add a 40×40 `BrandMark` (`Dock = Fill`, margin `0,4,8,4`), a two-row title block with `XivBackup` in `fonts.Title` and `Final Fantasy XIV backup workspace` in `fonts.Caption` tagged `muted`, then `theme` in column 3. `InitializeUpdateControls` places `checkUpdates` in column 2 and sets its font to `fonts.BodyStrong`; change the field to a ghost button with `Dock = DockStyle.Fill`, `Margin = new(0, 8, 8, 8)`.
- Settings surface: one `RoundedSurface` tagged `"panel"`, radius 6, `Dock = Fill`, `Margin = new(0, 0, 0, 12)`, `Padding = new(16, 12, 16, 12)`. Inside use a 3-row `"surface"` grid: top area `100%`, 1px `"hairline"` panel, 48px destination strip with 8px top padding. The top area is a 3-column grid (`58%`, 1px `"hairline"` panel, `42%`) with left/right padding around the divider.
- Left section: 24px heading `Backup locations` in `fonts.Section`, then four equal rows containing **Mods folder**, **XIVLauncher folder**, **JustBackup folder**, **Archive override (once)**. Use a revised `PathRow` with a 12px caption label, a `FieldFrame` input (radius 4, `Input`/`BorderStrong`, focused outline `Accent`, 13px mono path from `fonts.Path`), and a ghost `Browse` button (folder icon, `fonts.BodyStrong`, accessible name `Browse <label>`). Keep the existing folder/file dialog behavior. Tag all containers inside the panel `"surface"`.
- Right section: 24px heading `Backup contents` in `fonts.Section`, then five equal rows with the existing `OptionCheckBox` instances in order, `Font = fonts.BodyStrong`, and `Tag = "surface"` on containers. Make `Detail` settable in Task 3 and implement `SyncOrphanOption()`:

```csharp
void SyncOrphanOption()
{
    includeOrphans.Enabled = includeMods.Checked;
    includeOrphans.Detail = includeMods.Checked ? "Include uninstalled mods" : "Requires Mod manifest";
    includeOrphans.Invalidate();
}
```

Wire `includeMods.CheckedChanged` to `SyncOrphanOption()` and call it once after adding the options.

- Destination strip: `"surface"` grid with an `Output folder` caption label (`Muted`), the `output` field using `FieldFrame`, a ghost `Browse` (`AccessibleName = "Browse Output folder"`), and the existing `openOutput` ghost button (`Text = "Open Output"`, `Font = fonts.BodyStrong`, accessible name `Open Output`, tooltip from Step 1). Keep the existing output click behavior and folder dialog logic; extract the browse dialog code into a reusable helper so the output browse uses it too.
- Action row: `actions = Grid(2, 1)`, `Dock = Fill`, `Margin = new(0, 0, 0, 12)`, columns `100%` and `156 Absolute`. Add `feedback` in column 0 and `run` in column 1 with `Margin = new(16, 6, 0, 6)` (36px high). `feedback` has columns `16 Absolute` and `100 Percent`; rows `100 Percent` and `0 Absolute`; add `statusMark`/`status` in row 0 and `progress` spanning row 1. Set `status.Font = fonts.BodyStrong` and `run.Font = fonts.BodyStrong`; keep `run.Tag = "primary"` and `Icon = Backup`. Hide `progress` initially and implement `ShowBackupProgress(bool visible)` setting `progress.Visible = visible` and `feedback.RowStyles[1].Height = visible ? 4 : 0`.
- Do not add activity controls in this task; row 4 remains an empty 44px placeholder. Keep the `log` field and `openLog` unparented until Task 5.

- [x] **Step 3: Wire tab order and backup progress visibility**

Set explicit `TabIndex` values matching the spec's visual order: header `checkUpdates` then `theme`; workspace left path rows (field then Browse for each row), then right option checkboxes top-to-bottom, then destination output field, Browse, Open Output; action row `run`; leave activity for Task 5. In `RunBackup`, call `ShowBackupProgress(true)` when starting the run and `ShowBackupProgress(false)` in `finally` after stopping the progress state; keep `progress.SetState(true)` and completion logic unchanged.

- [x] **Step 4: Build, run tests, and smoke-check the shell**

Run: `dotnet build XivBackup.slnx -c Release`
Run: `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build succeeds and all 56 tests pass. Run `dotnet run --project tests/XivBackup.UiSmoke -- current` and confirm the header, settings surface, destination strip and action row render and resize without exceptions (activity is intentionally absent until Task 5).

- [x] **Step 5: Commit**

```powershell
git add src/XivBackup.App/MainForm.cs src/XivBackup.App/MainForm.Updates.cs
git commit -m "Recompose main form workspace and actions"
```

---

### Task 5: Collapsible activity panel, responsive height budget and notice restyle

**Files:**
- Create: `src/XivBackup.App/UiLayout.cs`
- Modify: `src/XivBackup.App/MainForm.cs`, `src/XivBackup.App/MainForm.Updates.cs`, `src/XivBackup.App/ThemeApplier.cs`
- Test: `tests/XivBackup.Tests/AppPresentationTests.cs`, `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes: `rootLayout`, `feedback`, `ShowBackupProgress`, `fonts`, `updateRoot`, `openLog`, `log` (Task 4/3).
- Produces: `UiLayout.ExpandedLogBodyHeight(int clientHeight, bool noticeVisible, double dpiScale)`; fields `readonly ThemeButton activityToggle`, `readonly Label activityHint`, `TableLayoutPanel? activityBody`; `SetActivityExpanded(bool expanded)`, `UpdateActivityHeight()`, `UpdateActivityHint()`, `bool activityExpanded`; restyled `updateSurface`/banner using root row 1 height 60 when visible.

- [x] **Step 1: Write the failing height-budget test**

Add to `AppPresentationTests.cs`:

```csharp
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
```

Register `("Expanded log body follows height budget", AppPresentationTests.ExpandedLogBodyFollowsHeightBudget)` in `Program.cs`.

- [x] **Step 2: Run the tests to verify failure**

Run: `dotnet run --project tests/XivBackup.Tests`
Expected: build fails because `UiLayout` does not exist.

- [x] **Step 3: Implement `UiLayout.cs`**

```csharp
internal static class UiLayout
{
    public const int WorkspaceMinimumHeight = 312;
    public const int LogBodyMinHeight = 72;
    public const int LogBodyMaxHeight = 144;

    public static int ExpandedLogBodyHeight(int clientHeight, bool noticeVisible, double dpiScale)
    {
        static int Scaled(int value, double scale) => (int)Math.Round(value * scale);
        int overhead = Scaled(noticeVisible ? 256 : 196, dpiScale);
        int available = clientHeight - overhead - Scaled(WorkspaceMinimumHeight, dpiScale);
        return Math.Clamp(available, Scaled(LogBodyMinHeight, dpiScale), Scaled(LogBodyMaxHeight, dpiScale));
    }
}
```

The overhead values include root padding, header, action row, activity header and gutters (196px without notice, 256px with notice).

- [x] **Step 4: Build the collapsible activity panel in `MainForm`**

Add the activity panel to `rootLayout` row 4 with `TabIndex = 4` (panel background `Surface`, border `Border`). Use a two-row content grid: 44px header and fill body. Header: title `Activity log` (`fonts.Section`), `activityHint` (`fonts.Caption`, tag `muted`, middle ellipsis), existing `openLog` ghost button (`Text = "Open Log"`, `Font = fonts.BodyStrong`, `Enabled = false`, accessible name `Open Log`), and new `activityToggle` ghost button (`Text = "Show"`, `Font = fonts.BodyStrong`, `AccessibleName = "Show activity log"`). Header columns: `120 Absolute`, `100 Percent`, `100 Absolute`, `72 Absolute`; set button margins to `new(4, 6, 4, 6)`. Give `openLog` TabIndex 0 and `activityToggle` TabIndex 1.

The body (`activityBody`) is a `"surface"` grid with rows `1 Absolute` (tagged `"hairline"` panel) and `100 Percent`: a `"log"`-tagged layout containing the existing `log` (`Font = fonts.Log`, `Tag = "log"`, no border) and a new `LogScrollBar(log)`, with padding `new(12, 8, 6, 8)`; columns `100 Percent` and `12 Absolute`. Keep log `TabIndex = 0`. Add these fields/methods:

```csharp
bool activityExpanded;

void SetActivityExpanded(bool expanded)
{
    activityExpanded = expanded;
    activityBody!.Visible = expanded;
    activityHint.Visible = !expanded;
    activityToggle.Text = expanded ? "Hide" : "Show";
    activityToggle.AccessibleName = expanded ? "Hide activity log" : "Show activity log";
    UpdateActivityHint();
    UpdateActivityHeight();
}

void UpdateActivityHint() =>
    activityHint.Text = log.TextLength == 0
        ? "Run a backup to see progress and log output."
        : "Show to view the activity log.";

void UpdateActivityHeight()
{
    if (!activityExpanded) { rootLayout.RowStyles[4].Height = 44; return; }
    int body = UiLayout.ExpandedLogBodyHeight(ClientSize.Height,
        updateRoot is not null && updateRoot.RowStyles[1].Height > 0, DeviceDpi / 96.0);
    rootLayout.RowStyles[4].Height = 44 + body;
}
```

Wire `activityToggle.Click` to toggle `activityExpanded`, `log.TextChanged` to `UpdateActivityHint`, and the form `Resize` event to `UpdateActivityHeight` (guard against a null `rootLayout`). At the end of the constructor call `SetActivityExpanded(false)`. In `RunBackup`, call `SetActivityExpanded(true)` when a run starts (before clearing/starting the log); do not call it from progress callbacks so a user who hides the log during a run keeps it hidden. Keep `ShowBackupProgress(true/false)` behavior from Task 4. Keep `openLog` enablement and click behavior unchanged.

- [x] **Step 5: Restyle the update notice and wire its height changes**

In `MainForm.Updates.cs`, add `RoundedSurface? updateSurface;`. In `InitializeUpdateControls`, create a `RoundedSurface` tagged `"notice"`, radius 6, `Dock = Fill`, `Margin = new(0, 0, 0, 12)`, `Padding = new(12, 5, 8, 5)`, `Visible = false`, and add it to `root.Controls` row 1; put `updateBanner` inside with `Tag = "surface"`, `Dock = Fill`, `Margin = Padding.Empty`, `Padding = Padding.Empty`. Set `updateMessage.Font = fonts.Body`, `updateAction.Tag = "secondary"`, `updateAction.Font = fonts.BodyStrong`, and `updateAction.Margin = new(8, 0, 0, 0)`. `checkUpdates.Font = fonts.BodyStrong`.

In `ShowUpdateNotice`, toggle `updateSurface.Visible = show; updateRoot.RowStyles[1].Height = show ? 60 : 0;` and call `UpdateActivityHeight()`. Keep `updateBanner.RowStyles[1].Height = 0` and `updateProgress.Visible = false` when not downloading; during download set progress row height to `4` (not 5) and `Visible = true`. Preserve all existing update messages, confirmations, cancellation, launch and enablement logic.

In `ThemeApplier.cs`, remove the obsolete `"cardbody"`, `"logframe"` and `"loglayout"` compatibility cases now that `MainForm` no longer uses those roles.

- [x] **Step 6: Run tests and smoke-check the finished layout**

Run: `dotnet build XivBackup.slnx -c Release`
Run: `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build succeeds and all 57 tests pass.
Run `dotnet run --project tests/XivBackup.UiSmoke -- minimum`, `newer`, `backup`, and `system-dark`; confirm the collapsed hint, auto-expand on backup, responsive minimum-size layout with notice, Show/Hide behavior, progress visibility, and theme tooltip/accessibility.

- [x] **Step 7: Commit**

```powershell
git add src/XivBackup.App/UiLayout.cs src/XivBackup.App/MainForm.cs src/XivBackup.App/MainForm.Updates.cs src/XivBackup.App/ThemeApplier.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "Add collapsible activity and responsive layout"
```

---

### Task 6: Documentation, screenshots and final verification

**Files:**
- Modify: `README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`
- Update: `docs/images/workspace-light.png`, `docs/images/workspace-dark.png`

**Interfaces:**
- Consumes: all finished UI behavior and the `UiFonts`/`UiLayout` names from Tasks 2 and 5.
- Produces: accurate user-facing docs, refreshed README screenshots, and recorded verification results.

- [x] **Step 1: Update documentation**

- `README.md`: change the theme bullet to: `- The theme button switches between dark and light mode and remembers your choice. Its tooltip shows the mode it will switch to. Until you choose one, XivBackup follows the Windows app theme on each launch.` Add a bullet under **Using the app**: `- The activity log starts collapsed. It opens when a backup starts; use Show/Hide in its header, and Open Log to open the saved log file.`
- `docs/user-guide.md`: under **Reading the result**, state that the activity log starts collapsed, opens during a backup, and can be toggled with **Show**/**Hide**; keep **Open Log** details. In **How are settings and themes saved?**, state that the icon-only theme button's tooltip shows which mode it switches to and that it saves an explicit light or dark choice.
- `docs/development.md`: in **Theme behavior**, add that the theme button is icon-only and its tooltip/accessible name read `Switch to light mode`/`Switch to dark mode`. Add a short note that `UiFonts.cs` resolves Segoe UI Variable Display/Text (fallback Segoe UI) and Cascadia Mono (fallback Consolas), and that `UiLayout.cs` owns the responsive activity-body budget.
- `docs/ui-smoke-checklist.md`: update the `system-dark` item to refer to the tooltip/accessible name **Switch to light mode**. Add a `## UI modernization` section with checklist items for: collapsed idle hint/neutral log in both themes; Show/Hide and auto-expand during `backup` (hide mid-run stays hidden); disabled **Orphaned entries** showing **Requires Mod manifest**; keyboard focus/accessible names including the icon-only theme button; and minimum-size layout with an update notice visible and activity expanded. Mark items `[x]` only after actually verifying them.

- [x] **Step 2: Refresh the README screenshots**

Launch the Release app with a temporary `--data-dir` containing example paths matching the current README screenshots (`C:\Games\FFXIV Mods`, `C:\Users\Player\AppData\Roaming\XIVLauncher`, `C:\Backups\JustBackup`, `C:\Backups\XivBackup`) and `Theme` set to `Light`, then repeat with `Dark`. Do not run a backup against real paths. Capture the window at 100% DPI with the native title bar, activity collapsed and no update notice; replace `docs/images/workspace-light.png` and `docs/images/workspace-dark.png`. If an update notice appears, use a synthetic/fake-network launch path so the screenshot stays deterministic.

- [x] **Step 3: Final verification**

Run: `dotnet build XivBackup.slnx -c Release`
Run: `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
Expected: build succeeds and `57/57 passed`.

Run the UI smoke scenarios with synthetic data: `minimum`, `newer`, `backup`, `system-dark`, and a normal light/dark window. Verify the checklist items from Step 1, inspect the refreshed screenshots, and confirm `git status` shows only intended UI/docs changes plus the user's pre-existing `AGENTS.md`/`docs/backlog.md` changes. Do not modify Core outputs or expected fixtures.

- [x] **Step 4: Commit**

```powershell
git add README.md docs/user-guide.md docs/development.md docs/ui-smoke-checklist.md docs/images/workspace-light.png docs/images/workspace-dark.png
git commit -m "Document and illustrate the UI redesign"
```
