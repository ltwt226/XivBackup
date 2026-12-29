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
