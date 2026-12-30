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
- [ ] In `system-dark`, confirm the workspace and title bar open dark and the theme button offers **Light mode**.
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
