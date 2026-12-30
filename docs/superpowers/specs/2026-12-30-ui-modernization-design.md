# UI modernization: Fluent structure and hairline density design

## Intent

Make the XivBackup workspace read as a calm, native Windows 11 utility built for Final Fantasy XIV players rather than a generic dashboard. The structure becomes simpler and denser, the purple identity returns as a single deliberate plum signal on neutral surfaces, and the empty activity log stops dominating the first paint.

## Goals

- Replace the lavender-tinted, indigo-gradient look with neutral paper/graphite surfaces and one plum accent in both Light and Dark themes.
- Reduce nested rounded surfaces to one flat settings surface, one output strip, an action row, and one activity panel with hairline rules.
- Establish a small Fluent-style type ramp, using Segoe UI Variable when installed and Segoe UI otherwise, with monospace for paths and the activity log.
- Make the primary action unmistakable: **Create Backup** is the only accent-filled button. Path pickers, output actions, update checks, theme switching and log actions become quiet ghost buttons or secondary controls.
- Collapse the activity log to a compact hint strip when idle, expand it automatically when a backup starts, and keep it neutral in both themes.
- Preserve existing backup, update, theme-persistence, DPI-scaling and accessibility behavior.

## Non-goals

- No changes to backup contents, reports, ZIP verification, update checking, config schema, logging, or Core behavior.
- No backup history/summary panel (backlog item 1) and no zoom/scaling preference (backlog item 5). The layout should not add new assumptions that would make item 5 harder.
- No Mica backdrop or custom title bar in this pass. Keep the native title bar and solid neutral window background.
- No three-state Light/Dark/System selector. Keep the existing two-state toggle and the existing `System` launch default.
- No new packages, icon fonts, animations, or persisted UI state.

## Anti-goals

- Lavender-tinted surfaces, indigo/violet gradient fills, or a gradient brand mark.
- Purple used as decoration rather than for the primary action, selection, focus, running state and brand mark.
- Cards inside cards, rounded frames inside rounded panels, or a dark log slab in the light theme.
- Equal-weight outlined buttons for every action.
- A first paint where an empty log consumes a third of the window.

## Approaches

- **Chosen: plum accent on neutral surfaces, one flat settings surface, collapsible activity.** The user preferred purple accents over the audit's amber suggestion. Plum (`#6F3A78` light, `#DCA8E8` dark) keeps a purple identity but shifts away from the old blue-violet/default-SaaS hue; neutral surfaces remove the lavender cast. One hairline-split surface and a collapsible activity panel address the density findings without changing backup behavior.
- **Rejected: amethyst accent (`#5B3BB5` / `#C7B0FF`).** Coherent, but closer to the existing brand violet and more likely to read as the previous indigo skin.
- **Rejected: recolor the existing cards only.** Faster, but leaves boxes inside boxes, equal-weight controls and the empty log slab unresolved.
- **Rejected: borderless sections with no group surface.** Very restrained, but loses the Fluent grouping between locations, contents and outputs.
- **Rejected: fixed compact activity panel.** Avoids expand/collapse behavior, but still reserves space for an empty log on first launch.
- **Deferred: Mica.** Nice-to-have on Windows 11; adds frame/backdrop complexity and weakens the predictable solid-surface contrast this pass depends on.

## Design

### Layout and hierarchy

Logical window metrics stay `ClientSize = 1080×760` and `MinimumSize = 920×720`. Root padding is 24px horizontal and 16px vertical. The root grid has five rows: 48px header, collapsible update banner (0 when hidden, 48px plus a 12px gap when visible), fill-height settings workspace, 48px action row, and activity panel. Twelve-pixel gutters separate the workspace from the action row and the action row from the activity panel.

**Height budget (our call).** The minimum-size window has a client height of about 681px at 96 DPI. The fixed vertical overhead is 196px without the notice (32px root padding + 48px header + 48px action row + 44px activity header + 24px gutters) and 256px with the notice. The settings surface needs 312px minimum. The expanded log body therefore flexes between 72px and its preferred 144px: `bodyHeight = clamp(72, 144, clientHeight − overhead − 312)`. At the 920×720 minimum with the notice visible the body renders at about 113px and the workspace holds its 312px minimum; with no notice it reaches 144px and the workspace gets 341px. At the default 1080×760 client the body is 144px and the workspace gets 360px with the notice or 420px without it. On taller windows the log body stays capped at 144px and the workspace absorbs all extra height. This keeps the metrics and avoids clipping at minimum size without a scroll container; any further space pressure shrinks the log body first, never overlapping the workspace.

```text
XivBackup   Final Fantasy XIV backup workspace        Check updates   (moon)
┌──────────────────────────────────────────────┬─────────────────────────┐
│ Backup locations                             │ Backup contents         │
│ Mods folder       [ C:\...            Browse] │ ☑ Mod manifest          │
│ XIVLauncher       [ C:\...            Browse] │ ☐ Orphaned entries      │
│ JustBackup        [ C:\...            Browse] │ ☑ Penumbra state        │
│ Archive override  [ optional          Browse] │ ☑ JustBackup archive    │
│──────────────────────────────────────────────│ ☑ Dalamud settings      │
│ Output folder     [ C:\Backups\XivBackup Browse] [Open Output]           │
└──────────────────────────────────────────────────────────────────────────┘
● Ready to back up.                                      [ Create Backup ]
┌──────────────────────────────────────────────────────────────────────────┐
│ Activity log   Run a backup to see progress and log output.  Open Log Show│
└──────────────────────────────────────────────────────────────────────────┘
```

### Header

- Left: a flat 40px `BrandMark` (corner radius 8px) using the accent fill and the existing stacked-layers icon in `PrimaryText`. Beside it, the 20px Display-semibold title `XivBackup`, with the 12px `Muted` descriptor `Final Fantasy XIV backup workspace` beneath. Remove the slash tagline.
- Right: a ghost text button `Check updates`, followed by an icon-only 32×32 ghost theme button showing the sun or moon icon. The theme button has no visible text; its tooltip and accessible name are `Switch to dark mode` or `Switch to light mode` according to the active palette. Preserve `config.Theme`, the `System` launch resolution, immediate explicit save on click, and no save of path edits on theme switch.

### Settings workspace

- One `RoundedSurface` with corner radius 6px, `Surface` fill and a 1px `Border` hairline. No cards inside it.
- Top area is split by a 1px vertical `Border` hairline into **Backup locations** (58%) and **Backup contents** (42%), with section headings at 14px Text-semibold and 16px inner padding.
- **Backup locations** contains four path rows, in order: Mods folder, XIVLauncher folder, JustBackup folder, Archive override (once). Each row has a 12px `Muted` label above a 13px monospace path field and a ghost `Browse` button (folder icon, 16px icon, text `Browse`, height 32px, accessible name `Browse <label>`). Path fields sit in 4px-radius `Input` surfaces with a 1px `BorderStrong` outline; keyboard focus changes the outline to 2px `Accent`. Keep the existing archive-override tooltip.
- **Backup contents** contains the five existing option rows in their current order. Use `OptionCheckBox`: 18px checkbox at 4px radius, 14px Text-semibold title, 12px `Muted` detail. Checked boxes use `Accent` fill with a `PrimaryText` check; unchecked boxes use `Input` fill with a `BorderStrong` outline.
- Orphaned entries stays indented. When **Mod manifest** is unchecked it is disabled, dimmed using `DisabledBack`/`DisabledText`, and its detail changes to `Requires Mod manifest`; when enabled the detail returns to `Include uninstalled mods`.
- **Destination strip:** below the split columns, separated by a 1px horizontal `Border` hairline. A horizontal row contains the 12px `Muted` label `Output folder`, a fill-width monospace path field, ghost `Browse` (accessible name `Browse Output folder`), and ghost `Open Output`. Moving the output field out of the left stack balances the columns without changing where settings are saved. `Open Output` keeps its current behavior: select the last ZIP when one exists, otherwise open/create the output folder. Give it the tooltip `Open the output folder or select the last backup`.

### Action row

- Height 48px. Left: the 8px status dot and the polite live status label at 14px Text-semibold, colored by `ReadyText`, `RunningText`, `SuccessText`, `WarningText` or `FailedText`.
- Directly below the status, a 4px-tall rounded progress bar appears only while a backup is active. Collapse its row to zero height when idle; do not show an empty track.
- Right: the only accent-filled button, **Create Backup** (primary variant, 36px tall, radius 4px, Back-up icon, 14px semibold). Keep its enabled-state rules with update/install/close flows.
- **Open Output** moves to the destination strip and **Open Log** moves to the activity header. The action row contains no other buttons.

### Activity panel

- One `RoundedSurface` with radius 6px, `Surface` fill and 1px `Border` hairline. No nested rounded log frame.
- Header is 44px: 14px Text-semibold title `Activity log`; a 12px `Muted` hint on the right of the title area; then ghost buttons `Open Log` and `Show`/`Hide`.
- Collapsed state is the launch default. The panel occupies only the header height and shows one hint: `Run a backup to see progress and log output.` when the log is empty, or `Show to view the activity log.` when log content exists but the body is hidden.
- Expanded state adds a flat log body of 44px header plus 72–144px body (preferred 144px, shrinking only when required by the height budget above), using `Log`/`LogText` colors and the existing `ThemedLogTextBox` and `LogScrollBar`. `Log` is a near-white neutral in Light and near-black in Dark; there is no dark slab in the light theme.
- Starting a backup clears the log, sets the panel expanded, and shows the log body. The user may collapse or expand at any time, including during a run; the panel is not forced open again by progress updates in the same run. On finish it stays in its current state. Expansion is session-only and never persisted.
- `Open Log` keeps its current enablement rule (enabled after a run when the log file exists) and stays available while the panel is collapsed. The toggle's accessible name is `Show activity log` or `Hide activity log` and reflects the action it performs.

### Update banner

- Keep the existing row above the workspace, shown only when an update is available. Restyle it as a flat single-line notice surface (`Surface` fill, 1px `Border` hairline, radius 6px) with the existing message, secondary-variant action button, and progress bar. Preserve all update behavior, wording, confirmations, cancellation, installer launch and row show/hide behavior.
- The banner row is 0 when hidden and 48px plus a 12px gap when visible. It must fit at minimum window size with the activity panel expanded; the activity body shrinks per the 72–144px budget instead of clipping or overlapping the workspace.

### Palette

Every color comes from `ThemePalette`; controls must not hard-code hex values. Remove `BrandStart` and `BrandEnd`. Keep the existing semantic key names so `ThemeApplier`, custom controls and tests share one contract.

| Key | Light | Dark | Role |
| --- | --- | --- | --- |
| `Background` | `#F5F4F1` | `#161615` | Window canvas |
| `Surface` | `#FFFFFF` | `#1E1E1C` | Settings, activity and notice surfaces |
| `Input` | `#FAF9F7` | `#252422` | Text fields, unchecked boxes, control wells |
| `Ink` | `#1C1B19` | `#F3F1EC` | Primary text and ghost icons |
| `Muted` | `#636059` | `#B4AFA6` | Captions, labels, hints, descriptors |
| `Border` | `#E2DFD9` | `#302E2B` | Hairline dividers, panel outlines, tracks |
| `BorderStrong` | `#8A857B` | `#888379` | Input and secondary-control outlines |
| `Accent` | `#6F3A78` | `#DCA8E8` | Plum signal: primary action, selection, focus, brand, running |
| `PrimaryText` | `#FFFFFF` | `#1C1020` | Text/icon on accent fills |
| `Hover` | `#EFECE7` | `#2B2A27` | Ghost button, option row and secondary hover |
| `PrimaryHover` | `#5E3065` | `#E8C2F2` | Primary button hover/pressed |
| `DisabledBack` | `#F0EEE9` | `#252421` | Disabled fills |
| `DisabledText` | `#6B6760` | `#959087` | Disabled labels, icons, outlines |
| `Log` | `#FAF9F7` | `#121211` | Activity log background |
| `LogText` | `#2A2825` | `#E7E5DF` | Activity log text |
| `ReadyText` | `#6F3A78` | `#DCA8E8` | Ready status |
| `RunningText` | `#6F3A78` | `#DCA8E8` | Running status |
| `SuccessText` | `#1E6B47` | `#84D6A7` | Success status |
| `WarningText` | `#7A5200` | `#EDCF7B` | Warning status |
| `FailedText` | `#B3261E` | `#FF9E97` | Failure status |

Surfaces stay neutral in both themes; no lavender or purple-tinted background/input/divider values. Status colors are reserved for status text and dots. The accent is limited to the primary button, checked boxes, focus rings, the brand mark and the running/ready status.

### Typography

Create a small `UiFonts` helper that resolves available families once and exposes the role fonts:

- Display/semibold: `Segoe UI Variable Display` when installed, else `Segoe UI`; use bold/semibold weight.
- Body regular and semibold: `Segoe UI Variable Text` when installed, else `Segoe UI`.
- Mono: `Cascadia Mono` when installed, else `Consolas`.

Ramp, expressed in logical pixels at 96 DPI:

| Role | Size | Face | Examples |
| --- | --- | --- | --- |
| App title | 20px | Display semibold | `XivBackup` |
| Section heading | 14px | Text semibold | Backup locations, Backup contents, Activity log |
| Body strong | 14px | Text semibold | Option titles, button labels, status label |
| Body regular | 14px | Text regular | Update notice message |
| Caption | 12px | Text regular | Field labels, option details, hints, descriptor |
| Path | 13px | Mono regular | All path fields |
| Log | 12px | Mono regular | Activity log text |

Point sizes should be chosen to render at these pixel sizes at 96 DPI (for example 15pt for 20px and 10.5pt for 14px). Do not leave inline `new Font("Segoe UI", ...)` calls scattered through `MainForm`; use the helper's role fonts. Dispose form-owned fonts on close.

### Controls and drawing

- **`RoundedSurface`**: keep the radius configurable. Major surfaces use radius 6px; inputs and controls use radius 4px. Preserve `Highlighted` focus outlines with `Accent`. Custom-painted geometry continues to scale through `UiDrawing.Scale`/`DeviceDpi`.
- **`ThemeButton`**: three variants selected by `Tag`: default **ghost** (transparent fill, `Ink` text/icon, `Hover` on hover/press, no outline, `DisabledText` when disabled), **primary** (`Accent` fill, `PrimaryText`, `PrimaryHover` on hover/press, `DisabledBack`/`DisabledText` when disabled), and **secondary** (`Surface` fill with 1px `BorderStrong` outline, `Ink`, `Hover` on hover/press, `DisabledBack`/`DisabledText` when disabled). All use 4px corners and a visible inset focus ring (2px `Accent`, or `PrimaryText` on primary). `Check updates`, path pickers, destination actions, log actions, activity toggle and theme toggle are ghost; the update notice action is secondary; only **Create Backup** is primary.
- **`BrandMark`**: flat `Accent` rounded square with `PrimaryText` icon; no `LinearGradientBrush`.
- **`OptionCheckBox`**: draw against its `Surface` parent using the palette roles above, 4px row/box corners, hover fill only when enabled, disabled rows visibly dimmed, and a 2px `Accent` focus outline. Make `Detail` updateable so the orphan dependency hint can change.
- **`ThemeProgressBar`**: 4px high rounded track using `Border` with an `Accent` fill. Keep the `ProgressBar` accessible role and the accessible value strings (`0%`, `42%`, `In progress`, `100%`). Hide it when idle; the existing update download bar also remains hidden outside an active download.
- **`ThemedLogTextBox` / `LogScrollBar`**: reuse as-is with the neutral `Log`/`LogText` palette; ensure the thumb and track remain visible on the light log background and that the scrollbar only takes focus when content overflows.
- **`ThemeApplier`**: map panel/input/notice/surface/log/muted roles explicitly. Containers inside a surface must receive `Surface` as their background rather than falling through to `Background`. Apply `OptionCheckBox` backgrounds from the palette. Keep the DWM title-bar theme call unchanged.

### Theme, state and accessibility behavior

- Theme resolution, `System` fallback, explicit Light/Dark save on toggle, and preserving `System` when saving settings during a backup remain unchanged.
- Keep `AutomationLiveSetting.Polite` on the status label, set accessible names on the icon-only theme button, ghost path/output/log buttons, activity toggle, progress bars and log scrollbar. Do not rely on color alone: status has a dot plus text; the orphan option has a text hint when locked.
- Keyboard tab order follows visual order: header utilities, location fields and their Browse buttons, content options, output folder field and its Browse/Open Output buttons, Create Backup, Open Log, activity toggle, then the log when expanded. Focus cues must remain visible on both neutral and accent backgrounds in both themes.
- Keep the polite status messages, backup cancellation, last ZIP/log behavior and update flow untouched.

## Implementation map

- `src/XivBackup.App/ThemePalette.cs`: new neutral/plum palettes; drop brand gradient keys.
- `src/XivBackup.App/ThemeApplier.cs`: new surface roles, control palette application and muted text handling.
- `src/XivBackup.App/MainForm.cs`: header, single settings surface, destination strip, action row, activity collapse/expand, relocated output/log actions, font use, tooltips, accessible names and tab order.
- `src/XivBackup.App/MainForm.Updates.cs`: restyled notice surface/action/progress while preserving update behavior and row heights.
- `src/XivBackup.App/ModernControls.cs`: flat `BrandMark`, `RoundedSurface` radius use, restyled `OptionCheckBox` and `StatusMark`.
- `src/XivBackup.App/ThemeButton.cs`: ghost/primary/secondary variants, 4px corners and focus rings.
- `src/XivBackup.App/ThemeProgressBar.cs`: thin rounded track/fill.
- `src/XivBackup.App/UiFonts.cs` (new): family resolution, role fonts, fallback selection.
- `tests/XivBackup.Tests/AppPresentationTests.cs` and `Program.cs`: palette contrast checks and font fallback checks.
- `README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`: wording updates for the icon theme button and collapsible activity where needed.
- `docs/images/workspace-light.png`, `docs/images/workspace-dark.png`: refresh after the redesign.
- Do not modify `src/XivBackup.Core`, report/archive formats or expected backup fixtures.

## Verification

- Extend palette tests to require, for both Light and Dark: `Ink` on `Background`, `Surface`, `Input` and `Hover` ≥ 4.5:1; `Muted` on `Background`, `Surface` and `Input` ≥ 4.5:1; `PrimaryText` on `Accent` and `PrimaryHover` ≥ 4.5:1; `LogText` on `Log` ≥ 4.5:1; every status color on `Background` and `Surface` ≥ 4.5:1; `Accent` on `Background` and `Surface` ≥ 3:1; `BorderStrong` on `Surface` and `Input` ≥ 3:1; and `DisabledText` on `DisabledBack` and `Surface` ≥ 4.5:1. The current palette values above meet these targets.
- Test `UiFonts` family selection with available-family sets: Segoe UI Variable chosen when all are present, Segoe UI fallback when Variable is absent, and Cascadia Mono → Consolas fallback. Do not require a specific Windows font set for the tests to pass.
- Build Release and run the full test runner.
- Run UI smoke scenarios with synthetic temporary inputs only: `minimum` (no clipping with update notice and expanded activity in both themes), `newer` (restyled notice, download/cancel, action states), `system-dark` (icon tooltip/accessible name, explicit switch saves), `backup` (activity expands during the run, progress track appears, log remains readable), and a normal light/dark run (collapsed idle hint, Show/Hide, Open Output and Open Log placement, disabled Orphaned entries hint when Mod manifest is unchecked).
- Walk keyboard focus through all controls in both themes and confirm focus rings, accessible names and the polite status announcement.
- Refresh `docs/images/workspace-light.png` and `docs/images/workspace-dark.png` from the synthetic scenario and inspect them side by side for neutrality, density and contrast.
