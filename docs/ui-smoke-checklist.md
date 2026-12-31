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

- [x] Launch a normal synthetic scenario in both themes: the activity header starts collapsed with the hint, the expanded log uses neutral surfaces, **Create Backup** is the only accent-filled button, and every other button shows its outline and surface fill at rest.
- [x] Confirm the title bar and executable show the lavender stacked-layers brand mark instead of the default Windows icon.
- [ ] Confirm **Orphaned entries** is indented with its checkbox aligned under the **Mod manifest** label and joined to it by a subtle connector line, including the disabled state when **Mod manifest** is unchecked and at 150% zoom.
- [ ] Hover, press and Tab through the buttons in both themes: outlines stay visible at rest, hover and press fill with **Hover** without losing the outline, focus rings remain clear, and disabled buttons such as **Open Log** before a run stay dimmed with a faint outline.
- [x] Expand **Show** before a run, verify the empty log and **Hide**; run `backup` and confirm the log expands automatically, progress appears, and **Hide** during the run keeps the log collapsed while the run continues. Finish a normal backup and confirm **Open Log** is enabled, hiding shows **Show to view the activity log.**, and progress disappears when idle.
- [x] Uncheck **Mod manifest** and confirm **Orphaned entries** disables and reads **Requires Mod manifest**; re-check and confirm it re-enables with **Include uninstalled mods**.
- [x] Use UI Automation to confirm accessible names for the icon-only theme button (**Switch to light mode**/**Switch to dark mode**), path and output Browse buttons, output/log actions and the activity toggle; switching from `system-dark` saves explicit `Light` without saving an unsaved path edit.
- [x] At `minimum` size with an update notice visible and the activity log expanded, confirm the workspace and log neither clip nor overlap.
- [x] On a 125% display, confirm the fixed header, Browse, Open Output and Create Backup controls keep their full labels without clipping.
- [x] Maximize the window on a large display: the content stays in a centered column, the settings surface stops growing at its default height, and an expanded activity log grows up to its tall-window cap instead of stretching settings rows.
- [ ] Tab through the window in both themes and confirm visible focus outlines on buttons, fields, checkboxes and the activity log.

## Recent backups

Run `dotnet run --project tests/XivBackup.UiSmoke -- history` (or run the app with a temporary `--data-dir` and synthetic backups).

- [ ] In both themes at normal size, minimum size and 150% zoom, confirm the lower panel switches between Activity log and Recent backups, expands to show the toolbar and list, fits without clipping or overlapping, and the header buttons keep their full labels.
- [ ] In `history`, confirm the OK, Warnings (2), Legacy warnings and Unknown/Unknown rows appear newest first; `unrelated.zip` and `notes.txt` are absent; the list shows date, size, report, checksum type and verify result; check empty and unreadable output folder states.
- [ ] Select rows and confirm Verify, Open report, Reveal and Delete enable only with a selection and expose their accessible names/tooltips. Verify a new-format backup (Verified), the legacy backup (Legacy OK) and the corrupt backup (Failed with problem details); confirm session results remain until the file changes or a refresh drops them.
- [ ] Confirm Open report opens the extracted report text, Reveal selects the ZIP in Explorer, and Delete asks for confirmation (canceling keeps the file; confirming removes it; a locked/missing file reports a warning and keeps the row).
- [ ] Change Keep last between 0 and positive values and invalid text: confirm only `KeepLastBackups` is saved, unsaved path edits and `Theme: System` are preserved, invalid text reverts, and Clean up now enables only when old matching backups exist, confirms the count and reports any deletion failures.
- [ ] Enable Keep last and run a successful backup: older matching backups are removed and logged while unrelated files remain; cancel/fail a backup and confirm no pruning; a future-dated existing backup must not delete the just-written backup.
- [ ] Start a backup while verification is in flight: verification is cancelled without stale status or row results, the panel switches to Activity log, and returning to Recent backups during the run disables Verify/Delete/Clean up until it finishes. Refresh or switch modes during verification and confirm stale results are ignored.
- [ ] Navigate the header and history controls with Tab and arrow keys; confirm visible focus cues, accessible names, polite status announcements for verify/delete/cleanup, and contrast in both themes.

## View manifest

Run `dotnet run --project tests/XivBackup.UiSmoke -- manifest` (synthetic temp data only; the pre-created encrypted backup uses password `xivbackup-smoke-pass`).

- [ ] In both themes at normal size, minimum window size and every zoom preset (80–150%), confirm **View manifest** sits after **Open report** in the Recent backups toolbar, all toolbar labels fit without clipping or overlap, and the button is disabled only when no row is selected or a conflicting operation (scan, verify, decrypt, cleanup, backup run, install, close or another manifest view) is active.
- [ ] Select the plain synthetic backup containing `manifest/mods.html` and choose **View manifest**: confirm the default browser opens the self-contained manifest extracted to `%TEMP%\XivBackup\manifests\<backup-stem>\mods.html`. Select the backup without a manifest and confirm a clear message is shown and no browser opens.
- [ ] Select the encrypted synthetic backup, choose **View manifest**, enter a wrong password and confirm the inline error `Incorrect password, or the encrypted header is damaged.` allows retry; confirm the correct password opens the manifest and Cancel/Escape leaves no temp file. Confirm the password never appears in the log, status or `config.json`.
- [ ] With a corrupt or truncated backup selected, confirm **View manifest** reports a clear error without opening the browser or leaving `.tmp` files; with the selected file removed, confirm the missing-file message and history refresh.
- [ ] During prompting or extraction, confirm conflicting actions (Verify, Open report, Decrypt, Reveal, Delete, Clean up now, Refresh, Create Backup, Compare / Restore) are disabled; switching to Activity log or closing cancels the work without opening the browser and cleans up temp files.
- [ ] Tab through the toolbar and confirm the order Verify → Open report → View manifest → Decrypt → Reveal → Delete → Keep last → Clean up now with visible focus cues; check the accessible name `View manifest for selected backup`, tooltip text, hover/press/focus motion and reduced-motion snapping.

## Compare and restore

Run `dotnet run --project tests/XivBackup.UiSmoke -- restore` (synthetic temp data only) and also run a normal synthetic scenario to check the main action row.

- [ ] In both themes at normal size, minimum window size and 150% zoom, confirm the secondary **Compare / Restore** button sits next to **Create Backup**, keeps its full label, and is disabled while a backup or update install is active.
- [ ] In `restore`, confirm the modal dialog is themed and scaled with the app zoom, the synthetic backup ZIP path is prefilled, tab order and accessible names are clear, **Restore** starts disabled, and Compare/Browse/Close have visible focus cues.
- [ ] Select **Compare**: confirm the result area shows warnings (if any), summary counts, added/removed/renamed folders (with possible renames labelled), metadata and collection enabled/priority changes, and restore contents/availability. Confirm no-difference and missing-`manifest/mods.json` states read clearly.
- [ ] Try a missing ZIP path (clear error, no crash), an encrypted backup in both themes (password prompt; wrong password retries with inline error; cancel returns without changes), and an invalid/corrupt archive (non-retryable failure message, Restore disabled).
- [ ] With a valid backup and XIVLauncher closed, select **Restore** and confirm the confirmation dialog names the backup, target folder, components and snapshot root, warns about overwriting/adding only and not restoring mods/JustBackup, and defaults to No. Canceling leaves files untouched.
- [ ] Confirm restore while FFXIV/XIVLauncher is running is blocked with a clear message before confirmation; confirm restore refuses an unsafe archive entry or a symlink/junction target path with a clear message.
- [ ] Confirm a successful restore updates `pluginConfigs\Penumbra.json`, `pluginConfigs\Penumbra\...` and/or `dalamudConfig.json` inside the temp launcher folder, preserves extra current files, creates `snapshots\restore-<timestamp>` with copied files and `snapshot.json`, and shows the snapshot path in the result. Confirm no `.xivbackup-restore-*.tmp` files remain.
- [ ] Cancel a restore or force a write failure (for example a locked target on a synthetic temp file in a manual check) and confirm rollback restores overwritten files, removes newly added files, reports complete/incomplete rollback with the snapshot path, and still cleans temps.

## UI motion

Run `dotnet run --project tests/XivBackup.UiSmoke -- motion` and also run a normal scenario for dialog checks. Test once with Windows **Settings → Accessibility → Visual effects → Animation effects** on and once off.

- [ ] With animations on, confirm the update notice slides into place on launch in about 200 ms without clipping the workspace or activity panel; if an update notice has to hide, it collapses faster than it appeared.
- [ ] Expand **Show** and switch between **Recent backups** and **Activity log** while expanded: confirm a ~200 ms crossfade with a subtle directional slide and smooth panel height change, the header/hint/actions update immediately, and rapid repeated switching never leaves a stale overlay or stuck row height.
- [ ] Toggle **Show**/**Hide** mid-animation and confirm the motion reverses from its current height without jumping; the activity body hides only after collapse finishes. Repeat at minimum size and 150% zoom.
- [ ] Hover, press and Tab through buttons, option checkboxes, path fields and the View menu in both themes: hover/press/focus transitions are subtle (~100–140 ms), focus rings stay visible at full strength, disabled controls show no motion, and pressing a button shifts its label at most 1 logical pixel.
- [ ] Change zoom in the View menu and confirm the view snaps instantly with a brief accent outline flash on the View button; text must not appear to tween or blur.
- [ ] Run a synthetic backup (or verify a backup in Recent backups) and confirm the status dot plays one short pulse when the status becomes Success, Warnings or Failed and then stops; the progress bar remains the only continuous animation.
- [ ] Open **Compare / Restore** and an encrypted-backup password prompt: both dialogs fade in and settle upward over ~170 ms, retain focus in the expected field/button, and remain usable immediately.
- [ ] With Windows **Animation effects** turned off, confirm every surface above changes instantly with no visible fade, slide, pulse or slide/flash, dialogs open at full opacity/position, and all existing layouts/tests still behave the same.
- [ ] Check reduced motion with the View menu open, with the activity panel toggling, and with rapid view switches; confirm no unhandled exception, stuck overlay, or focus loss.

## Encrypted backups

Run `dotnet run --project tests/XivBackup.UiSmoke -- encrypted` (synthetic password `xivbackup-smoke-pass` for the pre-created backup) and also test a normal synthetic workspace with a temporary `--data-dir`. Never use live FFXIV/mod folders.

- [ ] Check **Encrypt backup** in **Backup contents** in both themes at normal size, minimum size and 150% zoom: the sixth option fits without clipping/overlap; the checkbox state is saved with other settings on Create Backup and no password field or secret appears in `config.json`.
- [ ] Click **Create Backup** with encryption enabled: the themed masked password dialog appears with Password/Confirm Password; empty, <8 characters and mismatched input show inline errors without closing; Enter accepts valid input, Escape/Cancel returns without saving settings, clearing the log or starting a run. Confirm the dialog masks input, follows the active theme and scales with zoom/DPI.
- [ ] Run an encrypted backup with synthetic inputs: progress/log state encryption and verified encrypted backup, the log never contains the password, and the ZIP opens in a ZIP tool showing `RESTORE.md`, `manifest/encryption.json` and `payload.enc` (with `RESTORE.md` readable before decryption). The inner report states `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)`.
- [ ] In **Recent backups**, confirm the encrypted backup shows `Encrypted` in Report and Checks, is selectable, and enables Decrypt while unencrypted rows keep Decrypt disabled. Verify/Open report prompt for the password: test a wrong password (re-prompts with `Incorrect password, or the encrypted header is damaged.`, no cached failed result), Cancel (restores previous status/no change) and the correct password (Verified/encrypted summary, report opens and states encryption).
- [ ] Choose **Decrypt**: prompt for password, wrong password retries, Cancel leaves no file/temp; choose a destination (default `<stem>-decrypted.zip`), confirm same-as-source is rejected with a warning, and confirm success saves a verified plaintext ZIP whose contents match the original inner backup. Confirm the decrypted file is not listed as a backup and the original encrypted backup remains.
- [ ] Copy an encrypted backup and tamper with its payload bytes (or an invalid/partial encrypted wrapper in the output folder): show `Unknown`/`Unknown` in history for malformed wrappers and a clear non-retryable corruption failure for Verify/Decrypt; no crash, partial file, or plaintext leakage. Confirm temp files are cleaned after cancel/failure.
- [ ] Check `payload.enc` tamper/wrong password behavior, both themes, minimum window and 150% zoom for the password dialog and the updated history toolbar with Decrypt; check keyboard Tab/Enter/Escape focus and accessible names.
