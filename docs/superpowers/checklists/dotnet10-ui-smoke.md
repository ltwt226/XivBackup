# .NET 10 Windows UI smoke checklist

Use a temporary data directory and synthetic fixture inputs. Do not run backups against live folders during testing.

- [ ] Launch the published executable with `--data-dir <temporary-directory>` and confirm no console appears.
- [ ] Resize the window in both directions. Check the header, path fields, panels and log fill the available space.
- [ ] Switch to dark mode. Check disabled Open Log text, status colors and input contrast. Restart and confirm dark mode persists.
- [ ] Switch to light mode and restart again. Verify unsaved path edits are not saved by switching themes.
- [ ] Start a second instance and confirm the notice appears without a second main window.
- [ ] Run a backup against synthetic inputs. Check progress, live log, Open Output and Open Log.
- [ ] During a large synthetic backup, request close. Cancel the close once, then confirm cancellation and verify no partial ZIP remains.
