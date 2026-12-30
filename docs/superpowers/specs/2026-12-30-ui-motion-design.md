# UI motion and reduced-motion design

## Intent

Make XivBackup feel smoother and more responsive by adding short, purposeful motion to state changes that already exist. Motion explains what changed (a panel opened, a view switched, a dialog appeared, a status finished) instead of decorating the workspace. Every animation must fall back instantly to its final state when Windows animation effects are disabled.

## Goals

- Provide one shared motion runtime with fixed duration and easing tokens, a single timer ticker, DPI/zoom-aware distances, cancellation on dispose and a reduced-motion check through `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION)`.
- Animate the Activity log / Recent backups view switch with a 200 ms crossfade plus a short directional slide, while also smoothing the lower panel height change.
- Animate Activity panel expand/collapse as a 200 ms eased height transition, keeping the body clipped and interruptible.
- Give `ThemeButton`, `OptionCheckBox` and `ViewZoomMenu` hover, press and focus transitions (about 100–140 ms) and keep disabled controls motionless.
- Fade/settle `CompareRestoreDialog` and `BackupPasswordDialog` in over about 170 ms.
- Slide the update notice in (about 200 ms) and out faster (about 150 ms).
- Play a single 300 ms pulse on the status dot when the status changes to Success, Warnings or Failed.
- Flash the View zoom button briefly when the zoom changes; never tween the actual zoom/relayout.
- Respect reduced motion, keyboard focus visibility, contrast and accessibility names; keep all existing tests and layouts passing.

## Non-goals

- No changes to backup, encryption, history, compare/restore or zoom behavior, config schema, reports or archive contents.
- No new packages or animation libraries.
- No startup/splash animation, looping ambient effects beyond the existing progress bar, theme crossfade, history row stagger or animated text content.
- No custom title bar or Mica work.

## Anti-goals

- Motion that delays input, hides focus, plays longer than ~300 ms for a state change, or runs while a control is hidden/disposed.
- Tweening `SetZoomPercent` (it triggers font relayout and `PerformAutoScale` each frame).
- Animating individual palette changes on theme toggle (intermediate mixed colors look muddy; keep theme switch instant).
- A separate timer per control or hard-coded pixel distances.

## Constraints

- WinForms on Windows, .NET 10, existing Per-Monitor V2 DPI awareness and zoom scaling.
- Custom-drawn distances and stroke widths must go through `UiDrawing.Scale` or `UiLayout` scaled values.
- Do not animate when `UiMotion.ShouldAnimate(owner)` is false: Windows animation effects off, control not visible/handle not created (this also keeps hidden-form unit tests deterministic), disposed/disposing.
- Tests use temporary data and synthetic inputs only; never live FFXIV/mod folders.
- Existing UI smoke scenarios, README screenshots, fixture outputs and the console test runner contract stay intact.

## Approaches

- **Chosen: shared WinForms motion runtime + native control transitions.** A small `UiMotion` helper owns tokens, cubic-bezier easing, color interpolation, reduced-motion detection and one `System.Windows.Forms.Timer` ticker. Controls animate only their own scalar state and invalidate; layout changes animate `TableLayoutPanel` row heights; the view switch uses a click-through snapshot overlay that crossfades old and new panel captures plus animates the row heights.
- **Rejected: third-party animation library or Win2D/WPF interop.** Adds dependencies and remaps WinForms controls for little benefit in a small utility.
- **Rejected: snapshot-only whole-window fades.** Blurs the connection to what changed, can look stale with live log text, and cannot be used for hover/focus micro-interactions.
- **Rejected: globally animating every color/panel via a custom compositor.** Large rewrite of the custom-drawn control tree and risky for accessibility and DPI/zoom.

## Design

### Motion tokens and runtime (`src/XivBackup.App/UiMotion.cs`)

- Durations (ms): `FastMs = 120`, `PressMs = 90`, `FocusMs = 100`, `BaseMs = 200`, `DialogMs = 170`, `ExitMs = 150`, `PulseMs = 300`, `ZoomPulseMs = 140`, `SlideDistance = 8` (logical pixels, scaled by caller).
- Easing tokens as cubic-bezier curves: `Standard(.4, 0, .2, 1)`, `Emphasized(.22, 1, .36, 1)`, `Exit(.4, 0, 1, 1)`. Helpers clamp inputs to 0..1 and return exact 0/1 at endpoints; solved by binary search for x.
- `UiMotion.Lerp(Color from, Color to, double t)` interpolates ARGB channels and clamps.
- `UiMotion.AnimationsEnabled`: `EnabledOverride ?? ReadClientAreaAnimation()`. `ReadClientAreaAnimation` P/Invokes `SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out int enabled, 0)`; any failure returns true (animate) because that matches Windows default and avoids surprising crashes. `EnabledOverride` is internal for deterministic tests.
- `UiMotion.ShouldAnimate(Control? owner)`: enabled && owner is non-null, handle created, visible, not disposed/disposing. `Animate` also accepts `owner == null` (meaning enabled only) for pure animation tests.
- `UiMotion.Animate(Control? owner, double from, double to, int durationMs, Func<double,double> easing, Action<double> apply, Action? completed = null)` returns a `UiMotionHandle`. If animation is not applicable (reduced motion, hidden owner, zero duration, from == to), it immediately calls `apply(to)` and `completed`, returning a completed no-op handle.
- One shared `System.Windows.Forms.Timer` (15 ms interval, started only while tracks exist) drives all active tracks using `Stopwatch` timestamps. Each track applies values between its from/to with the easing. Completed tracks are removed, their owner `Disposed` handler detached, and `completed` invoked. `UiMotionHandle.Cancel()` removes the track without invoking completion; `UiMotionHandle.Done` reports completion; `Dispose` cancels. Owner disposal cancels its tracks automatically. Starting a new animation on a control cancels only the previous handle the caller stores.
- `UiMotion.Capture(Control)` snapshots a visible, handled control into a `Bitmap` using `DrawToBitmap`; returns null on failure/zero size. Used by the view-switch overlay; callers dispose bitmaps.

### View switch (Activity log ↔ Recent backups)

- `ShowRecentBackups` / `ShowActivityLog` update headers, accessible names, visibility and history actions immediately. When the form is visible and `activityBody` is visible before the switch, capture the old `activityBody` bitmap before changing visibility, apply the new state, temporarily lay out the target heights to capture the new frame, restore start heights, then run one 200 ms `Emphasized` animation that interpolates `rootLayout` rows 2 and 4 between start and target while a `UiMotionOverlay` blends old→new with a directional 8 px logical slide (old slides left when entering Recent backups, right when returning). The overlay is parented to the activity panel, sized to the current `activityBody` bounds each tick, transparent to mouse hit-testing (`WM_NCHITTEST` returns `HTTRANSPARENT`), not selectable/tab-stop, and disposed with its bitmaps on completion, cancellation or form dispose.
- Under reduced motion or when either panel snapshot/layout is unavailable, fall back to the immediate state plus final heights. Hidden-form tests keep taking the immediate path.
- When collapsed and expanding into Recent backups, normal Activity panel expand animation handles the height change; no crossfade is attempted because `activityBody` was not visible.

### Activity panel expand/collapse and update banner

- Extract `TargetHeights(noticeVisible)`, `UpdateContentColumnWidth()`, `ApplyLayoutHeights(UiLayout.LayoutHeights)` and `AnimateLayoutTo(noticeVisible, noticeHeight, onCompleted?)` in `MainForm`.
- `UpdateResponsiveLayout()` remains the immediate path used by resize, zoom, initialization and tests: cancel active layout/view animations, apply final notice row, row heights and body visibility, update region.
- `SetActivityExpanded` updates toggle text/hints immediately; expanding shows `activityBody` right away, collapsing keeps it visible until the animation completes. A 200 ms `Emphasized` height animation moves rows 2 and 4 to the computed targets; toggling mid-animation starts from the current row heights (interruptible). Completion applies final rows and sets `activityBody.Visible = activityExpanded`.
- `ShowUpdateNotice` tracks logical `noticeTargetVisible`, shows the notice surface before animating, animates row 1 plus workspace/activity rows to the final layout (200 ms `Emphasized` show, 150 ms `Exit` hide), and hides the notice surface only on hide completion. Repeat calls when already at the target snap/no-op. `UpdateResponsiveLayout` applies the logical notice state immediately on cancel/resize.

### Micro-interactions

- `ThemeButton` stores `hoverAmount`, `pressAmount`, `focusAmount`, `emphasisAmount` plus four `UiMotionHandle?` fields. Hover (120 ms Standard) lerps fill from rest (`Surface` or `Accent` for primary) to active (`Hover` or `PrimaryHover`); press (90 ms) shifts icon/text content down by 1 logical scaled pixel; focus (100 ms) fades the focus outline via alpha; disabled controls snap amounts to zero and draw no motion. `Flash()` runs a 140 ms accent-outline fade (`emphasisAmount` 1→0) used by the View zoom button after zoom changes; if motion is unavailable it does nothing visible. Controls cancel/replace handles on new transitions and are auto-cancelled on owner dispose.
- `OptionCheckBox` animates hover background fill (`Surface`→`Hover`, 120 ms) and focus ring alpha (100 ms) with the same pattern; check box state itself stays instant.
- `ViewZoomMenu` animates item hover background (`Surface`→`Hover`, 120 ms) by tracking per-item amounts in a dictionary while mouse enter/leave events fire; untracked items fall back to `Selected || Pressed` for immediate keyboard selection; closing/disposing clears tracks and values. `ThemeMenuRenderer` fills the rounded hover shape with the blended color (and clears the surface first).
- `StatusMark.Pulse()` runs one 300 ms Standard expansion and fade of a ring sized between the dot diameter and the control’s smaller dimension; `MainForm.SetStatus` triggers it only when the kind changes to `Success`, `Warnings` or `Failed`. The dot color itself stays instant and the progress bar remains the only continuous loop.

### Dialog entrance

- `UiMotion.PrepareDialog(Form)` sets `Opacity = 0` when animations are enabled; called from dialog `Load` (before first paint). `UiMotion.PlayDialogEntrance(Form)` runs a 170 ms `Emphasized` fade from 0→1 while settling the dialog up from an 8 logical-pixel scaled Y offset to the target location; on completion sets `Opacity = 1` and the exact target location. Reduced motion or unavailable animate support leaves/sets `Opacity = 1` immediately.
- `CompareRestoreDialog` and `BackupPasswordDialog` hook `Load`/`Shown` (keeping their existing focus behavior) without changing modal behavior; `PasswordDialog` tests and compare dialog tests remain deterministic because dialogs are not shown in them.

### Zoom change

- `SetZoomPercent` remains an instant snap/relayout; after `UpdateZoomPresentation()` it calls `viewZoom.Flash()`. Theme toggling remains instant.

## Accessibility and reduced motion

- Windows animation setting off (`SPI_GETCLIENTAREAANIMATION` false) makes every transition snap to final state; dialogs open at full opacity and final position.
- Focus rings still reach full contrast when animated; disabled controls do not animate; accessible names, tab order, live status and polite announcements remain unchanged.
- View switch updates real control visibility/accessibility state immediately; the overlay is mouse-transparent and non-focusable. No motion blocks input or runs longer than 300 ms.
- Slide distances, press shifts, dialog offsets, ring sizes and pen widths scale through existing DPI/zoom helpers.

## Verification

- Unit tests in `tests/XivBackup.Tests/MotionTests.cs` registered in `tests/XivBackup.Tests/Program.cs`: tokens and easing endpoints/monotonicity, color lerp/clamping, reduced-motion snap + completed callback, timer completion/cancellation with pump, `ShouldAnimate` visibility/handle rules, `ThemeButton`/`OptionCheckBox` snap transitions and `Flash` safety, `StatusMark.Pulse` fallback, dialog prepare/play fallback, and overlay paint blending/hit-test details where practical.
- UI smoke scenario `motion`: synthetic history backups and update notice available so the view switch, activity toggle, update banner, hover/focus, status pulse and dialog entrance can be inspected manually; add scenario to `tests/XivBackup.UiSmoke`, `AGENTS.md` scenario list and `docs/ui-smoke-checklist.md` motion section.
- Run `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (all pass). Verify existing 175 tests still pass unchanged.
- Manual checklist entries for both themes, normal/minimum/150% zoom, reduced-motion on/off, keyboard focus and rapid interruption of view/panel toggles. Update `docs/development.md` with a short motion behavior note.
