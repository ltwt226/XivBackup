# .NET 10 Windows UI smoke checklist

Use a temporary data directory and synthetic fixture inputs. Do not run backups against live folders during testing.

- [x] Launch the published executable with `--data-dir <temporary-directory>` and confirm no console appears.
- [x] Resize the window in both directions. Check the header, path fields, panels and log fill the available space.
- [x] Switch to dark mode. Check disabled Open Log text, status colors and input contrast. Restart and confirm dark mode persists.
- [x] Switch to light mode and restart again. Verify unsaved path edits are not saved by switching themes.
- [x] Start a second instance and confirm the notice appears without a second main window.
- [x] Run a backup against synthetic inputs. Check the activity log and availability of Open Output and Open Log.
- [x] During a large synthetic backup, request close. Confirm cancellation and verify no partial ZIP remains.

The published build was exercised with Windows UI automation and synthetic inputs. Light and dark window captures were inspected at normal and enlarged sizes. The close confirmation and cleanup were exercised with a 256 MiB synthetic archive.

## Default theme

Run the app with a fresh temporary `--data-dir`, and run `dotnet run --project tests/XivBackup.UiSmoke -- system-dark`.

- [ ] With Windows in dark mode and a fresh data directory, confirm the workspace opens dark. Switch to light mode, restart with the same directory and confirm light persists.
- [ ] In `system-dark`, confirm the workspace and title bar open dark and the theme button's tooltip and accessible name offer **Switch to light mode**.
- [ ] With a fresh data directory still on the automatic theme, run a backup with synthetic inputs and confirm `config.json` keeps `"Theme": "System"`. Change the Windows app theme, relaunch, and confirm XivBackup follows it.

## Update checker

Run `dotnet run --project tests/XivBackup.UiSmoke` and select a scenario. The launcher uses synthetic inputs and a fake installer launch.

- [x] In `newer`, verify the notice in both themes. Confirm download and decline the launch prompt.
- [x] In `minimum`, inspect both themes at minimum window size and confirm a simulated successful launch closes the app.
- [x] In `current`, select **Check updates** and verify the up-to-date message.
- [x] In `missing`, verify **View release** is offered in place of installation.
- [x] In `offline`, confirm startup stays quiet and a manual check reports the failure.
- [x] In `slow`, start and cancel a download. Confirm the notice returns. The download tests check partial-file cleanup.
- [x] In `failed-launch`, confirm both prompts and verify the app remains open with an error.
- [x] In `backup`, start a backup. During delayed verification, confirm the installation action is disabled. Close and cancel the backup.

## Display scaling

Use a 100% display and a scaled display (for example 125% or 150%) where available.

- [ ] On a scaled display, confirm text, icons and custom-drawn outlines are sharp rather than bitmap-stretched.
- [ ] Move the window between the 100% and scaled displays. Confirm the workspace keeps its logical size and no controls clip or overlap.
- [ ] In both themes, check input outlines, check boxes, status mark and activity log scroll bar at each scaling.

## View zoom

Run `dotnet run --project tests/XivBackup.UiSmoke -- zoom` and use a temporary `--data-dir` for persistence checks.

- [ ] In both themes at 150% and minimum window size, with the update notice visible and the activity log expanded, confirm the workspace and log neither clip nor overlap.
- [ ] Open the **View** menu with the mouse and with Space/Enter in both themes. Confirm the items read 80%, 90%, 100%, 125% and 150% in ascending order, the current value is checked, and the menu uses the active palette.
- [ ] Use the arrow keys and Enter to choose an item and confirm focus returns to the View button. Press Escape and click outside the menu and confirm the zoom does not change.
- [ ] Select each preset live and return to 100%. Confirm fonts, controls, borders, custom drawing and the menu itself scale together and the View button shows the new percentage.
- [ ] With an edited path field and a fresh `Theme: System` data directory, change zoom. Confirm `config.json` updates only `ZoomPercent`, keeps `"Theme": "System"`, and the edited path is not saved. Restart and confirm the zoom persists.
- [ ] Move the window between a 100% display and a scaled display and confirm zoom is preserved and drawing stays sharp.
- [ ] Switch zoom while the window is maximized and confirm it remains maximized without clipping.

## UI modernization

- [x] Launch a normal synthetic scenario in both themes: the activity header starts collapsed with the hint, the expanded log uses neutral surfaces, **Create Backup** is the only accent-filled button, and secondary actions read as ghost buttons.
- [x] Expand **Show** before a run, verify the empty log and **Hide**; run `backup` and confirm the log expands automatically, progress appears, and **Hide** during the run keeps the log collapsed while the run continues. Finish a normal backup and confirm **Open Log** is enabled, hiding shows **Show to view the activity log.**, and progress disappears when idle.
- [x] Uncheck **Mod manifest** and confirm **Orphaned entries** disables and reads **Requires Mod manifest**; re-check and confirm it re-enables with **Include uninstalled mods**.
- [x] Use UI Automation to confirm accessible names for the icon-only theme button (**Switch to light mode**/**Switch to dark mode**), path and output Browse buttons, output/log actions and the activity toggle; switching from `system-dark` saves explicit `Light` without saving an unsaved path edit.
- [x] At `minimum` size with an update notice visible and the activity log expanded, confirm the workspace and log neither clip nor overlap.
- [x] On a 125% display, confirm the fixed header, Browse, Open Output and Create Backup controls keep their full labels without clipping.
- [x] Maximize the window on a large display: the content stays in a centered column, the settings surface stops growing at its default height, and an expanded activity log grows up to its tall-window cap instead of stretching settings rows.
- [ ] Tab through the window in both themes and confirm visible focus outlines on buttons, fields, checkboxes and the activity log.
