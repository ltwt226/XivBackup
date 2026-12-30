# View zoom / UI scaling design

## Intent

Let users enlarge or shrink the whole XivBackup workspace from a **View** menu, without changing Windows display scaling. The choice applies immediately and persists across launches. Presets are **80%**, **90%**, **100%** (default), **125%** and **150%**.

## Goals

- Scale the whole UI consistently: all role fonts, control bounds, paddings and margins, `TableLayoutPanel` absolute row/column sizes, window default/minimum size, custom-painted geometry, and the View menu itself.
- Stack zoom multiplicatively with Windows per-monitor DPI: effective scale = `DeviceDpi / 96 × ZoomPercent / 100`.
- Offer exactly five presets, ascending in the menu: `80%`, `90%`, `100%`, `125%`, `150%`. Current choice is visibly checked.
- Persist `ZoomPercent` in `config.json` immediately on selection, like the theme toggle: do not save unsaved path/option edits, preserve `Theme: System`, and keep the current zoom when settings are saved during a backup.
- Keep Per-Monitor V2 DPI behavior: moving the window between monitors with different scaling preserves the saved zoom and stays sharp.
- Keep the layout budget valid at 150% at the scaled minimum window size with the update notice visible and the activity log expanded.
- Keep keyboard access, visible focus cues, accessible names/states and Light/Dark contrast for the View button and menu.

## Non-goals

- No continuous/free-form zoom, keyboard zoom shortcuts, per-panel zoom or text-only/log-only zoom.
- No scrollbars or reflowing into a smaller window; the logical window and its minimum size scale with zoom.
- No changes to backup contents, reports, ZIP verification, update checking, theme resolution/defaults, or OS-owned dialogs/tooltips.
- No new packages, palette tokens or font families.

## Anti-goals

- Enlarging fonts while leaving fixed rows, buttons or custom-drawn geometry at their old size.
- Keeping a fixed minimum window size at large zoom so controls clip or overlap.
- Saving zoom by calling the normal settings save from the UI fields, which would persist unsaved edits.
- Changing theme behavior, including turning resolved `System` into an explicit theme.

## Constraints

- The app stays Per-Monitor V2 DPI aware and uses `AutoScaleMode.Dpi`.
- Custom drawing must continue to obtain geometry from `UiDrawing.Scale`/`DeviceDpi`; no new hard-coded pixel geometry that bypasses zoom.
- Palette contrast tests remain the contrast contract; the menu uses existing palette roles in both themes.
- Existing backup fixtures and expected outputs must not change.

## Approaches

- **Chosen: whole-app live zoom.** A compact ghost **View** button in the header displays the current percentage and opens a themed menu of the five presets. Choosing a value rescales the form and all controls immediately, regenerates the role fonts, updates custom drawing and recalculates the responsive layout, then saves only `ZoomPercent`. This matches how the app already scales with Windows DPI and makes one coherent scale factor for fonts, layout, window size and drawing.
- **Rejected: zoom applied on next launch.** Building only at the saved scale on startup avoids runtime rescaling, but choosing a zoom would require a restart and a prompt, which is a poor match for a simple view preference.
- **Rejected: text/log-only zoom.** Changing only font sizes leaves fixed rows, buttons and custom-painted details mismatched, clips text at larger sizes, and does not deliver whole-UI scaling.

The user chose live whole-app zoom and asked for **90%** and **80%** below the existing 100/125/150 idea.

## Design

### Presets and configuration

- Add `BackupConfig.ZoomPercent` (integer, default `100`).
- Define the supported presets once in Core, ascending: `[80, 90, 100, 125, 150]`, and expose a pure normalization rule: a supported value is kept; anything else normalizes to `100`.
- `ConfigStore.Load` and `ConfigStore.Save` normalize `ZoomPercent` through that rule. Existing configs without the field load as `100`. Malformed JSON keeps the existing fallback-to-defaults behavior.
- `MainForm` reads the normalized value at construction and keeps it in `config.ZoomPercent`. `ReadConfig` copies `ZoomPercent` into backup-triggered saves so a backup does not discard the zoom preference.
- Selecting a zoom updates `config.ZoomPercent`, applies the new zoom, then uses the existing load-modify-save pattern to write only `ZoomPercent` to the saved config (`ConfigStore.Load(dataDir)` → set `ZoomPercent` → `ConfigStore.Save`). This preserves `Theme: System` and leaves unsaved path/option edits unsaved. Save failures log `[WARN] Cannot save zoom: ...` just like a theme save failure.

### View control and menu

- Header actions from left to right: **Check updates** (ghost), **View 100%** (ghost, showing the current percentage), theme icon button. The header grid gains a fixed column for the View button, sized so `View 150%` fits in the fallback font.
- The button's tooltip reads `Change view zoom`, its visible text is `View <n>%`, and its accessible name is `View zoom, <n>%`. Tab order follows visual order: Check updates, View, theme, then the rest of the form.
- Clicking the button (including Space/Enter keyboard activation) opens a drop-down below it with the five items in ascending order: `80%`, `90%`, `100%`, `125%`, `150%`. The active item is checked. Menu items use accessible names `Zoom <n>%` and expose their checked state.
- Choosing an item closes the menu, updates the button text and checked item, applies the new zoom, and returns focus to the View button. Escape or clicking outside closes without changing anything.
- The drop-down is a standard keyboard-navigable menu (`ContextMenuStrip` or equivalent) styled with existing palette roles: `Surface` background, `Ink` text, `Hover` for highlighted/selected items, `Border`/hairline outline, and an `Accent` check mark. It refreshes when the theme changes. Its font and item padding scale with the current zoom so the menu is readable at every preset.
- The View control remains available during a backup/update; zoom changes only affect presentation. It is not persisted as session-only state.

### Scaling model

There is one effective scale for each form:

`EffectiveScale = (DeviceDpi / 96.0) × (ZoomPercent / 100.0)`

- **Typography:** `UiFonts` accepts the zoom factor and multiplies every role point size by it. Every explicit role-font assignment (form font, labels, buttons, fields, status, log, activity, update banner and View menu) is registered through one binding list so a zoom change can create a new `UiFonts`, reassign all bound controls, and dispose the old fonts without missing a control.
- **Layout and window:** Keep the existing logical 96-DPI metrics (`ClientSize`, `MinimumSize`, paddings, margins, absolute row/column sizes) as the design baseline. Apply zoom through WinForms' existing DPI scaling path by using a design scale of `96 / ZoomFactor` on the form (i.e. `AutoScaleDimensions = new SizeF(96 / zoom, 96 / zoom)` before the initial scaling pass), so WinForms scales controls, `TableLayoutPanel` absolute styles, paddings/margins, and the form's client/minimum size by `DeviceDpi / 96 × ZoomFactor`. After that pass WinForms records the actual device DPI, so subsequent monitor moves scale by the monitor DPI ratio while keeping zoom.
- **Live change:** On selection, rescale by `newZoom / oldZoom` through the same WinForms scaling path (temporarily set the design dimensions so `PerformAutoScale()` applies that ratio, then let WinForms record the current device DPI). Regenerate and bind fonts, update the View button/menu text and checks, call `UpdateResponsiveLayout()`, and invalidate custom controls. Preserve a maximized window as maximized; a normal window keeps its logical size (its physical size follows the zoom ratio). If the new scaled minimum exceeds the current size, the form grows to that minimum.
- **Responsive layout:** `MainForm.UpdateResponsiveLayout` passes `EffectiveScale` (DIP scale × zoom) to `UiLayout.CalculateHeights`; the existing height-budget rules then stay proportional at every zoom. Dynamic row heights (`ShowBackupProgress`, update notice/progress) continue to use `UiDrawing.Scale`, which now includes zoom. The workspace/log/open-output layout must remain unclipped at 150% at the scaled minimum size, with the same budget relationships as 100%.
- **Custom painting:** Extend `UiDrawing.Scale(control, value)` to multiply `value × DeviceDpi / 96 × active form zoom` (the zoom comes from the owning `MainForm`; controls not on a zoomed form use 1.0). This covers rounded corners, strokes, icons, checkbox geometry, status mark, progress bar, scrollbar, brand mark and focus rings. Existing custom-painted controls need no new hard-coded zoom assumptions.
- **Update, theme and activity behavior:** The update banner rows, progress track, activity panel/region, log font and status continue to use the shared scaling and font helpers. Theme switching reapplies palette to the View menu renderer and keeps zoom. Form closing/active backup/update cancellation behavior is unchanged. OS dialogs and tooltips are not zoomed.

## Implementation map

- `src/XivBackup.Core/BackupConfig.cs`: `ZoomPercent`, supported presets list, normalization rule.
- `src/XivBackup.Core/ConfigStore.cs`: normalize zoom on load and save.
- `src/XivBackup.App/UiFonts.cs`: zoom-aware role fonts (and keep font fallback behavior unchanged).
- `src/XivBackup.App/UiLayout.cs`: effective-scale helpers/accept zoom-derived scale; update tests.
- `src/XivBackup.App/ModernControls.cs`: zoom-aware `UiDrawing.Scale`; any shared drawing helpers for the View menu/theme renderer.
- `src/XivBackup.App/ThemeButton.cs` / new View menu file if needed: themed View button/menu renderer; add only the palette roles already in `ThemePalette`.
- `src/XivBackup.App/MainForm.cs` and `MainForm.Updates.cs`: View header control/menu, zoom state, normalize on construction, font bindings, initial/live scaling, persistence, `ReadConfig`, layout recalc, accessibility names/tooltips/tab order.
- `src/XivBackup.App/ThemeApplier.cs`: apply palette to the View menu renderer/control where needed.
- `tests/XivBackup.Tests/ConfigTests.cs`, `AppPresentationTests.cs`, `Program.cs`: zoom config/normalization/round-trip tests, preset list, zoom font sizes, zoomed height budget, form zoom factor/View menu state tests.
- `tests/XivBackup.UiSmoke/Program.cs`: add a `zoom` scenario (150% at minimum window size using synthetic temp data; list it in usage/chooser).
- `docs/development.md`, `docs/user-guide.md`, `docs/ui-smoke-checklist.md`, `README.md`: document the View menu, presets, persistence and effective-scale rules.
- Refresh `docs/images/workspace-light.png` and `docs/images/workspace-dark.png` if the new header button visibly changes the screenshots.

## Verification

- Core tests cover: fresh and legacy configs default to `100`; all five presets round-trip through `Load`/`Save`; unsupported values (`0`, negative, `110`, `200`, etc.) normalize to `100` on normalization, load and save; zoom survives a config round-trip alongside `Theme: System`.
- Presentation tests cover: preset list is `[80, 90, 100, 125, 150]`; `UiFonts` sizes scale with zoom while keeping family fallback; zoomed `UiLayout` height budgets are exact multiples of the 100% budget at the same DPI-adjusted size; `MainForm` reports the effective zoom factor and View button/menu text/checked state for a configured preset; existing palette, DPI and layout tests still pass.
- Build Release and run the full test runner (`dotnet build XivBackup.slnx -c Release`, `dotnet run --project tests/XivBackup.Tests -c Release --no-build`).
- Run UI smoke scenarios with synthetic temp data only: new `zoom` at 150% and minimum window size in both themes with update notice and expanded activity log (no clipping/overlap), plus `minimum`, `newer`, `system-dark`, `backup`. Exercise the View menu in both themes: open with mouse and keyboard, verify current check mark, select 80/90/125/150 and back to 100 live, confirm unsaved path edits are not saved, `config.json` keeps `Theme: System` when applicable and updates only `ZoomPercent`, restart keeps the choice, and moving between 100% and scaled displays preserves zoom and sharpness.
- Confirm the View menu focuses/handles Escape and keyboard navigation, has visible focus cues and accessible names/checked state, and meets contrast using existing palette tokens.

## Left to the builder

Choose the exact WinForms rescaling call sequence and verify it handles the form bounds, `MinimumSize`, `TableLayoutPanel` styles and maximized state at runtime; choose the menu renderer structure and font-binding implementation; add tests/helpers in whatever shape keeps the existing console test runner simple.
