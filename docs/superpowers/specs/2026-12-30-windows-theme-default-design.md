# Default Windows theme design

## Intent

New XivBackup installs should match the user's Windows app theme instead of always opening in light mode. Once the user picks a theme in XivBackup, that explicit choice sticks.

## Goals

- When no valid theme preference is saved, resolve the active palette from the Windows app theme on every launch.
- Read the app theme from `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, value `AppsUseLightTheme` (`0` = dark, `1` = light).
- Keep existing valid saved `Light` and `Dark` preferences. Missing, null or unknown values count as no preference.
- Clicking the theme button saves an explicit `Light` or `Dark` preference, ending automatic matching.
- Starting a backup while still on automatic must not turn the resolved palette into an explicit preference.
- Fall back to Light when the registry value is missing, unreadable or unexpected.

## Non-goals

- Do not follow Windows theme changes while the app is open.
- Do not add high-contrast handling or a third visible theme control. The button keeps toggling between Light and Dark.
- Do not reinterpret existing valid saved `Light` or `Dark` values, including values written by earlier backup runs.
- Do not change backup contents, paths, update checks or title-bar styling rules.

## Approaches

- **Chosen: add `System` as a third `Theme` value.** New configs default to `System`; valid `Light`/`Dark` stay explicit. The form resolves `System` to a palette at startup and keeps the configured preference separate from the active palette.
- Rejected: nullable or absent `Theme` until chosen. Same behavior, but spreads nullable handling through loading, saving and backup snapshots.
- Rejected: a separate follow-Windows flag beside `Theme`. It duplicates state and needs migration rules.

## Design

- `BackupConfig.Theme` defaults to `"System"`. `NormalizeTheme` canonicalizes case-insensitive `Light` and `Dark`, and maps everything else, including missing values, to `"System"`.
- `ConfigStore.Load` and `Save` keep normalizing through `NormalizeTheme`. Existing valid preferences remain unchanged.
- Core owns the pure resolution rule: explicit `Light`/`Dark` wins; `System` asks a supplied Windows-theme probe, with only an explicit dark result selecting Dark and every other result falling back to Light.
- The app owns the registry probe. It reads `AppsUseLightTheme` and returns dark only for `0`, light for `1`, and unavailable (`null`) for anything else or any registry read failure.
- `MainForm` keeps `config.Theme` as the preference and holds the resolved palette separately. It resolves the palette once at construction with the registry probe, or with an injected probe for the UI smoke launcher.
- `ReadConfig` continues copying the preference (`System`, `Light` or `Dark`) into backup saves. Saving during a backup therefore preserves `System`.
- The theme button flips the active palette and saves that choice explicitly as `Light` or `Dark`, using the existing load-modify-save flow so unsaved path edits are untouched. Its text remains the opposite of the active palette.
- README, the user guide and development notes describe the new first-launch behavior. A `system-dark` UI smoke scenario opens the form with a `System` preference and a fake dark probe; the other UI smoke scenarios inject a light result so they stay deterministic.

## Verification

- Core tests cover defaulting a fresh config to `System`, normalizing `System`/`Light`/`Dark`/unknown/missing values, preserving explicit preferences, round-tripping `System`, and resolving explicit and `System` preferences against dark, light and unavailable probes.
- Build the solution and run the test runner.
- Run the `system-dark` UI smoke scenario and confirm the workspace and title bar open dark; switch themes and confirm an explicit preference is saved.
