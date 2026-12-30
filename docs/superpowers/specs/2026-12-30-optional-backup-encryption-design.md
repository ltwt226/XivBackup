# Optional backup encryption design

## Intent

Let users optionally protect a backup with a password so its payload — Penumbra state, Dalamud settings, mod manifests, JustBackup archive and the backup report — is encrypted at rest. The backup remains a `.zip` file in the output folder, restore instructions remain readable before decryption, and existing unencrypted backups keep working unchanged.

The user chose **approach 1: a readable ZIP wrapper containing an authenticated encrypted payload**, with **no stored password**: the password is entered for each encrypted operation and exists only in memory for that run. There is no DPAPI storage in this version.

## Goals

- Add an opt-in **Encrypt backup** option. When enabled, Create Backup asks for a password (with confirmation) before starting and writes an encrypted archive.
- Encrypt the backup payload with authenticated encryption using a real KDF: AES-256-GCM with per-archive random salt/nonce material and PBKDF2-HMAC-SHA256 (600,000 iterations). Never use ZipCrypto, plain AES-CTR, or unauthenticated encryption.
- Keep `RESTORE.md` readable before decryption by storing it in the outer ZIP wrapper, with a clear notice and decryption steps.
- Keep password handling safe: prompt every time, never store the password in `config.json`, logs, report, temp file names or command arguments, and never log it. Only the `EncryptBackups` boolean preference is saved.
- Make wrong-password, corrupt-header, corrupt/tampered-payload and unsupported-format outcomes clear and distinct where cryptographically possible, with no partial or unauthenticated plaintext exposed.
- Preserve verified-write, atomic-save and no-partial-final-ZIP behavior on failure or cancellation for encrypted archives.
- Introduce a reusable archive reader in Core so verification, report extraction, decryption, and future checksum/compare/restore work can open both unencrypted and encrypted backups.
- Integrate encrypted archives into Recent backups: show them as encrypted, prompt for passwords for Verify/Open report, and add a Decrypt action that saves a verified unencrypted copy.
- Update user, restore, development and UI-smoke documentation and add console tests using temporary directories and synthetic data only.

## Non-goals

- No DPAPI or other saved-password storage; no "remember password" checkbox.
- No per-entry encryption, no encrypted ZIP compatible with third-party unzip tools, no CLI decryption tool.
- No changes to unencrypted archive compatibility, legacy CRC verification, retention rules, zoom, themes, UI modernization, HTML manifest, compare/restore or backup history features beyond encrypted-archive detection and decryption support.
- No new NuGet packages, native libraries, installer changes or palette/font families.
- No claim that outer metadata is secret: the outer ZIP reveals `RESTORE.md`, `manifest/encryption.json` parameters (salt, nonce prefix, iteration count), the presence of `payload.enc`, and the approximate payload size. The inner ZIP names and contents are encrypted.
- No password recovery or strength guarantee beyond the minimum length check. Losing the password makes the encrypted payload unrecoverable.
- No protection against someone who knows the password or has already decrypted a copy.

## Anti-goals

- Writing plaintext payload entries, report, checksums, filenames or sensitive temp files into the output folder.
- Reporting a wrong password as corruption, or corruption as a wrong password when that cannot be determined reliably, without saying so honestly.
- Leaving a partial final `.zip`, an inner plaintext temp file, a decrypted temp file, or a partially written decrypted copy after failure/cancel.
- Silently falling back to unencrypted output when the user enabled encryption but no password was supplied.
- Blocking the UI while KDF/encryption/decryption runs; or letting stale/canceled background work update status, rows or the verification cache.
- Applying a password to an unencrypted backup or changing unencrypted output beyond the report's explicit `Encryption: None` line.

## Constraints

- Follow `AGENTS.md`: Core stays UI-free; Windows WinForms app remains Per-Monitor V2 DPI aware; culture-invariant generated text and names; custom drawing scales with `UiDrawing.Scale`/`DeviceDpi`/zoom; fonts bind through `UiFonts` roles.
- Tests use the custom console runner (`tests/XivBackup.Tests`, register every test in `Program.cs`); never read or write live FFXIV/mod folders. Verify with `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
- Use only existing palette tokens and the existing `ThemeButton`/`OptionCheckBox`/`RoundedSurface`/`FieldFrame` patterns. Keep WCAG 2.2 AA contrast and accessible names.
- No new packages. .NET 10 built-ins provide `AesGcm`, `Rfc2898DeriveBytes.Pbkdf2`, `HMACSHA256`, `RandomNumberGenerator` and `CryptographicOperations.FixedTimeEquals`.
- Only intentional fixture updates: `tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt` adds `Encryption: None`. `RESTORE.md`, `mods.md` and `mods.json` fixtures stay unchanged.

## Approaches

- **Chosen: readable ZIP wrapper + authenticated encrypted inner ZIP.** The outer `.zip` stays a standard ZIP with plaintext `RESTORE.md`, a small `manifest/encryption.json` header and `payload.enc`. `payload.enc` is the existing inner backup ZIP encrypted as a chunked AES-256-GCM stream. It uses only .NET built-ins, leaves restore guidance readable, keeps the existing inner ZIP/checksum format intact and gives a clean hook for a reusable archive reader and a Decrypt action.
- **Rejected: standard WinZip AES ZIP via SharpZipLib.** Interoperable with third-party tools, but SharpZipLib's ZIP AES uses PBKDF2-HMAC-SHA1 with 1,000 fixed rounds and truncated HMAC-SHA1 authentication, leaves filenames visible, encrypts `RESTORE.md`, and forces every ZIP write/read/verify path onto the library.
- **Rejected: 7-Zip AES-256 format/library.** Strong KDF and interoperability, but adds native/library, licensing and publish/installer complexity, encrypts `RESTORE.md`, and requires replacing all existing ZIP reader, checksum and history paths.
- **Rejected: single custom binary container.** Avoids a nested ZIP and hides even the wrapper structure, but standard ZIP tools cannot read `RESTORE.md`; history and verification need custom inspection from day one.
- **Rejected: DPAPI-saved password.** Convenient, but stores a reusable secret on the machine and adds platform-specific storage code. Per-run prompting matches the user's choice.

## Design

### Outer encrypted archive layout

An encrypted backup is still written at the normal `FFXIV-Backup-<timestamp>[-n].zip` path and remains a standard ZIP. Its entries are exactly:

1. `RESTORE.md` — UTF-8 plaintext. Starts with an encryption notice and decryption steps, then the standard embedded restore guide. It contains no payload metadata.
2. `manifest/encryption.json` — UTF-8 JSON header (below), no BOM.
3. `payload.enc` — binary encrypted chunk stream containing the complete inner backup ZIP, stored in the outer ZIP with no compression (`CompressionLevel.NoCompression`), since the inner ZIP is already compressed.

The inner ZIP is the existing backup format, unchanged: payload entries, `RESTORE.md` (the standard guide), `manifest/backup-report.txt` and `manifest/checksums.json`. The inner report's output archive name is the final outer ZIP name. The outer wrapper does not contain `manifest/backup-report.txt` or `manifest/checksums.json`.

**Encrypted-wrapper detection and validation (settled after builder check):**

- An outer ZIP is in the encrypted family if it contains **either** `manifest/encryption.json` **or** `payload.enc` (even if the other is missing). It must never fall through to unencrypted/legacy verification, so stripping one marker produces an invalid encrypted wrapper rather than a verifiable legacy ZIP. Only an outer ZIP containing neither marker is treated as an ordinary unencrypted backup.
- A valid encrypted wrapper has **exactly** the three regular file entries `RESTORE.md`, `manifest/encryption.json` and `payload.enc`, with no duplicate names, no directory entries and no extra entries, and `payload.enc` is non-empty. Missing `RESTORE.md`, missing header/payload, duplicates or extra entries are an invalid encrypted wrapper.
- Validation order is fixed and shared by the reader, verifier and scanner: (1) detect markers and validate the exact wrapper structure; (2) parse and validate the header schema/constants/sizes/iteration bounds without needing the password; (3) require a non-empty password; (4) derive keys and verify `passwordCheck`; (5) decrypt/authenticate the payload. Thus a malformed or unsupported wrapper/header is reported as non-retryable even when no password was supplied or a password was supplied; only a structurally valid, supported header reaches password-required or wrong-password handling.
- Wrapper/header failures use `BackupEncryptedDataException` (a public `IOException` subtype, because `System.IO.InvalidDataException` is sealed): `Unsupported or invalid encrypted backup header: <reason>.` for malformed/unsupported headers and `Invalid encrypted backup wrapper: <reason>.` for missing/duplicate/extra outer entries or an empty payload entry. These are distinct from the password-check message (`Incorrect password, or the encrypted header is damaged.`), which applies only when a structurally valid header's authenticated parameters do not match the derived key.

The outer `RESTORE.md` encryption preamble must say, in effect: this backup is encrypted; data is in `payload.enc`; XivBackup does not save or recover the password; to decrypt, open XivBackup's **Recent backups**, select this backup, choose **Decrypt**, enter the password and save the decrypted ZIP, then extract it and follow the guide below. Below the preamble, append the standard `RestoreGuide()` text.

This means a user can open the outer ZIP with any ZIP tool and read `RESTORE.md` before decryption, and `manifest/encryption.json` / `payload.enc` make the encrypted state obvious.

### Encryption header and cryptographic construction

`manifest/encryption.json` has these exact fields (fixed names and types; strict parser rejects missing, mistyped, duplicate or unknown fields):

```json
{
  "format": "XivBackup-Encrypted",
  "schemaVersion": 1,
  "cipher": "AES-256-GCM",
  "kdf": "PBKDF2-HMAC-SHA256",
  "iterations": 600000,
  "salt": "<base64 of 16 random bytes>",
  "noncePrefix": "<base64 of 4 random bytes>",
  "chunkSize": 65536,
  "passwordCheck": "<base64 of 32 bytes>"
}
```

- Writer constants: format `XivBackup-Encrypted`, schema version `1`, cipher `AES-256-GCM`, KDF `PBKDF2-HMAC-SHA256`, iterations `600000`, salt 16 random bytes, nonce prefix 4 random bytes, chunk size `65536`, 16-byte GCM tag. Salt and nonce prefix are fresh per write attempt via `RandomNumberGenerator`.
- Reader validation for schema version 1 requires those exact format/cipher/KDF/chunk-size strings, 16-byte salt, 4-byte nonce prefix, 32-byte password check, and `iterations` in `1..10,000,000`. Unknown/unsupported version, format, cipher, KDF or parameters fail as an invalid/unsupported header. The reader accepts lower iteration counts than the writer uses (including test archives) because the header is authenticated; the writer always uses 600,000. Tests may use an internal/test-only parameter override for low iterations to stay fast.
- Key derivation: password bytes are the exact UTF-8 bytes of the entered password (no trimming, no Unicode normalization, case-sensitive). Derive 64 bytes with PBKDF2-HMAC-SHA256 using the header salt and iteration count. Bytes `0..31` are the AES-256 encryption key; bytes `32..63` are the password-check key.
- Canonical header descriptor (UTF-8, invariant culture, standard base64 with padding):
  `XivBackup-Encrypted|1|AES-256-GCM|PBKDF2-HMAC-SHA256|<iterations>|<saltBase64>|<noncePrefixBase64>|<chunkSize>`
- Password check: `passwordCheck = HMAC-SHA256(checkKey, UTF8("XivBackup password check v1\n" + descriptor))`. Compare with `CryptographicOperations.FixedTimeEquals`. A mismatch means **wrong password or damaged encryption header** and throws `BackupPasswordException` before any payload decryption. The password check is not a secret; it lets the UI distinguish a wrong password from payload tampering when the header is intact.
- Payload record stream (`payload.enc`): a sequence of records, each with a 4-byte big-endian unsigned plaintext length `L`, `L` bytes of ciphertext, and a 16-byte GCM tag. `L` is in `0..chunkSize`.
  - All non-final records have `L == chunkSize`. The final record has `L < chunkSize`; the stream must end immediately after the final record.
  - Empty plaintext is one final record with `L = 0`. If input length is an exact multiple of `chunkSize`, emit all full chunks followed by a final empty record (`L = 0`).
  - Chunk index starts at 0 and increments by 1 per record (64-bit unsigned).
  - Nonce for chunk `i`: the 4-byte nonce prefix followed by the 8-byte big-endian chunk index (12 bytes total).
  - Chunk AAD, UTF-8: `descriptor + "\nchunk=" + i + "\nfinal=" + ("1" if isFinal else "0")`, with invariant decimal `i`. AAD binds header parameters, order, finality and chunk boundaries.
  - Decryption authenticates each chunk before writing its plaintext to the destination stream. Reject `L > chunkSize`, unexpected EOF, a missing final record, extra bytes after the final record, chunk index overflow, or any tag failure as `BackupEncryptedDataException` with the corrupt/tampered message. Never expose plaintext from a failed chunk.
- Messages: missing password on open → `BackupPasswordRequiredException` (`"This backup is encrypted. Enter its password to continue."`); wrong password/header → `BackupPasswordException` (`"Incorrect password, or the encrypted header is damaged."`); verified password but bad framing/tag/payload → `BackupEncryptedDataException` (`"The encrypted backup payload is corrupted or has been tampered with."`); malformed/unsupported header → `BackupEncryptedDataException` starting `"Unsupported or invalid encrypted backup header: "`. Because `InvalidDataException` is sealed, all three custom exception types derive from `IOException` and are handled alongside `InvalidDataException` by existing catch filters, so `BackupService` returns a failed result and UI/verifier callers catch them.
- Password policy for **creating** a backup: 8–1024 characters as counted by .NET `string.Length`, no trimming, no composition rules, no Unicode normalization; empty/short/too-long passwords are rejected before writing. Readers accept any non-empty password (so tests/archives with other lengths behave predictably). Passwords are never written to disk, logs, reports, exception messages or temp names.
- No plaintext secret appears in `manifest/encryption.json`; the salt, nonce prefix, iterations and password check are public parameters.

### Writer and verified-write flow

`VerifiedZipWriter` keeps its existing unencrypted flow. Add an encryption option (or overload) taking a `BackupEncryption` secret for a single write; existing callers and tests remain valid when it is absent. `ArchiveWriteSummary` carries `Encrypted` (default `false`) so `reportFactory` can render the report before encryption.

Encrypted write attempt for candidate path `C` in output directory `D`:

1. Create a unique plaintext inner ZIP in the **system temp directory**, never in `D`, using the existing inner writer logic: payload items, report (with `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)` and candidate filename), checksum manifest, and payload digest collection. Skip optional unreadable sources and reject empty usable payload exactly as today.
2. Generate a fresh header (salt/nonce prefix) and write the outer temp file `.guid.zip.tmp` in `D`. Write `RESTORE.md`, `manifest/encryption.json`, then `payload.enc` as `NoCompression`, streaming-encrypting the inner temp ZIP. The outer temp contains only ciphertext plus the readable wrapper entries.
3. Verify the **complete outer temp** before moving: reopen it through the reusable archive reader with the password (validating header/password check/outer ZIP CRC and decrypting the payload with AEAD), obtaining a decrypted inner ZIP in the system temp directory. Run the configured `IZipVerifier` on that decrypted inner ZIP against all expected entry digests (payload + report + checksums). Then `ThrowIfCancellationRequested` and `File.Move(tmp, candidate, false)`.
4. On `File.Move` collision (`IOException` when candidate now exists), return to the outer loop and retry with the next collision name, regenerating report filename, inner ZIP, fresh random header and outer temp. Report content must name the actual final candidate.
5. In `finally`, delete the outer temp, inner plaintext temp and decrypted verification temp on every failure, cancellation or collision. Temp plaintext files are outside the output folder and should use cleanup-safe handling (for example delete-on-close where practical). No partial final ZIP may remain.

The existing writer verifier injection continues to be used for final verification (now against the decrypted inner ZIP in the encrypted path), so tests can inject failing/colliding verifiers. Encrypt only the single inner ZIP payload; do not include plaintext metadata in `payload.enc`.

### Backup service, config, report and log

- `BackupConfig.EncryptBackups` (bool, default `false`) persists the checkbox preference. No password field exists anywhere in config/models; `ConfigStore` output must never contain a password. `MainForm.ReadConfig` copies the checkbox value.
- `BackupEncryption` is a Core request value carrying the in-memory password (not serializable/config-bound) for one write. `BackupService.RunAsync` gains an optional trailing encryption parameter. If `EncryptBackups` is true and encryption/password is absent, fail with a clear validation result and log entry before writing a ZIP. If encryption is supplied while `EncryptBackups` is false, fail rather than silently ignore it or write plaintext. Validate the creation password policy before writing.
- Encrypted run progress: `"Creating and verifying encrypted backup..."`. Log at INFO clearly states encryption, e.g. `Encryption enabled: AES-256-GCM with PBKDF2-HMAC-SHA256 (600000 iterations).`, then `Verified encrypted backup: <path>` after success; never log the password. Unencrypted logging stays as today. `BackupResult` exposes `Encrypted` (default `false`); the success summary reads `Encrypted backup saved to <path>` when encrypted.
- Report inside the inner ZIP gains an `Encryption:` line after the checksum manifest line: `Encryption: None` for unencrypted backups, `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)` for encrypted ones. `BackupReport` carries the flag/info (defaulting to unencrypted for existing callers). Update `Fixtures/Expected/backup-report.txt` and `RenderingTests` for the `Encryption: None` line; `RESTORE.md`, `mods.md`, `mods.json` fixtures stay unchanged.
- Retention continues to use the normal filename rule and protects the encrypted run's ZIP like any other; failed/canceled encrypted runs never prune.

### Reusable archive reader and verification/decryption

Add a Core archive abstraction as the single entry point for reading backups, used by verification, report extraction, decryption and future compare/restore:

- `BackupArchiveReader.OpenAsync(path, password, token)` returns an open archive handle with `IsEncrypted`, `EntryNames`, and a way to open named entry streams. For an outer ZIP with no encryption markers it opens the existing outer/inner ZIP directly and ignores the password. For any outer ZIP containing either marker it runs the fixed validation order above; malformed wrappers/headers throw non-retryable `BackupEncryptedDataException` before considering the password. For a valid encrypted wrapper it requires the password, derives keys, checks the password, streams-decrypts `payload.enc` (AEAD verified) to a plaintext inner ZIP in the system temp directory, opens that inner ZIP, and deletes the temp file on dispose. It throws the password-required/password/wrong-header/corrupt exceptions above. Disposal/cancellation always cleans up temp files.
- `BackupVerifier` gains password-aware verification while preserving existing behavior for unencrypted archives. It opens through the archive reader and performs the existing SHA-256 manifest or legacy CRC checks on the inner ZIP. Results gain `Encrypted` and `PasswordRejected` booleans (default `false` so existing constructors compile). For encrypted archives:
  - malformed wrapper or unsupported/invalid header → `Failed` with the invalid-wrapper/invalid-header problem, `PasswordRejected = false` (non-retryable; this applies even when no password or a password was supplied, because structure/header validation runs first);
  - valid header but no/empty password → `Failed` with the password-required problem and `PasswordRejected = true` (the UI prompts and retries);
  - valid header and supplied password that fails `passwordCheck` → `Failed` with `"Incorrect password, or the encrypted header is damaged."` and `PasswordRejected = true` (the UI re-prompts);
  - password check passes but payload framing/tag/decryption fails → `Failed` with the corrupt/tampered problem and `PasswordRejected = false` (non-retryable);
  - success → existing `Verified` outcome with a summary noting the encrypted backup, e.g. `Encrypted backup verified: N entries match SHA-256.` `UsedChecksumManifest` keeps its meaning.
- `BackupArchiveReader` also provides decryption-to-file for the UI/future restore: with a password, decrypt and verify the inner archive, write to a temp file beside the destination, then atomically move to the destination. Reject source == destination. Wrong password/corruption/cancel leave any existing destination untouched and remove temp files. The decrypted copy is a normal inner ZIP (standard `RESTORE.md`, report and checksums, no outer encryption wrapper). Saving an unencrypted copy is an explicit user action; the original remains encrypted.
- Do not create a second ZIP parser: reuse the reader for `MainForm.ExtractReportToTemp` (encrypted archives require password; unencrypted path stays compatible) and in `BackupVerifier`. Keep `BackupHistoryScanner` non-decrypting: it inspects the outer ZIP only.

### Recent backups integration and UI

**Workspace:** Add a sixth `OptionCheckBox` in **Backup contents**, after Dalamud settings: `Encrypt backup` with detail text such as `Password-protected (AES-256-GCM)`. Initial state comes from `config.EncryptBackups`; the options grid uses six equal percent rows so it still fits at minimum height and 150% zoom/DPI. The checkbox follows existing palette/font/accessibility patterns. Only this boolean is saved with other settings; password fields are not in the workspace.

**Password dialog:** Add one reusable themed modal dialog with two modes, using existing `RoundedSurface` field frames, `ThemeButton`, `UiFonts` roles, `ThemePalette`/`ThemeApplier`, `AutoScaleMode.Dpi` and `UiDrawing.Scale` for any custom-drawn geometry. It must work in both themes and at the app's current zoom/DPI.

- Create mode: title `Encrypt backup`; note that the password is not saved and cannot be recovered; masked **Password** and **Confirm password** fields (`UseSystemPasswordChar = true`, accessible names), inline validation error for < 8 / > 1024 characters or mismatch, **Cancel** and primary **Create Backup** buttons. Enter accepts when valid; Escape cancels. Validation errors stay inline (no message box). Returns the password only on accept.
- Prompt mode: title/action-specific message, e.g. `Enter the password to verify <filename>.`; one masked **Password** field, inline error line for a rejected password, **Cancel** and **OK**/**Verify**/**Open report**/**Decrypt** action button. Enter submits; Escape cancels. Used in a retry loop: after a `PasswordRejected` result the dialog reopens with the message `Incorrect password, or the encrypted header is damaged.` and an empty password field; Cancel aborts the operation without changing the row/status. Never retain the password after the operation.

**Create Backup flow:** If **Encrypt backup** is checked, show Create mode before saving settings, clearing the log or starting the run. Cancel leaves everything untouched. Accept uses the password only for that run, saves the snapshot (including `EncryptBackups = true`) as today and calls `BackupService` with the in-memory secret. Unchecked behavior is unchanged.

**Recent backups:**

- History scan uses the same marker/header inspection as the reader. Any outer ZIP containing either `manifest/encryption.json` or `payload.enc` is never treated as `Legacy`. Add enum values `BackupReportStatus.Encrypted` and `BackupChecksumState.Encrypted`; entries with a valid exact wrapper structure and a structurally valid supported header use status `Encrypted`, checks `Encrypted`, `BackupHistoryEntry.Encrypted = true`, timestamp from the filename, size from the file, warning/error counts `0` and detail `Password required`. Report/Checks columns display `Encrypted` (using existing accessible colors — `Ink`/`Muted`, no new palette tokens) and the accessible summary includes it. A wrapper containing either marker but with malformed/missing required entries, extra/duplicate entries, an empty payload entry, or a malformed/unsupported header is `Unknown`/`Unknown` with a clear invalid-wrapper/invalid-header detail, `Encrypted = false` (so Decrypt is disabled and Verify/Open report run without a password prompt and produce the non-retryable failure), never `Legacy` and never a crash. Unencrypted scan behavior is unchanged.
- Toolbar gains **Decrypt** between **Open report** and **Reveal** (accessible name `Decrypt selected backup`, tooltip explaining it saves an unencrypted copy). It is enabled only when the selected entry `Encrypted`, no operation/backup is active, and the same rules as Verify/Delete apply; it stays disabled for unencrypted backups. Keep all toolbar labels fitting at minimum width, 150% zoom and DPI scaling (adjust column widths/proportions as needed without redesigning the toolbar).
- **Verify** on an encrypted row prompts for the password (retry loop above) and runs verification on the existing background-history path. Wrong-password/canceled prompt is not cached; success/failure caching, status messages and problem dialogs follow the existing rules, with summary/messages noting encryption. Unencrypted Verify is unchanged and does not prompt.
- **Open report** prompts the password for an encrypted row (retry loop), extracts the inner report through the archive reader to the temp reports folder, and opens it like today. Wrong password retries; corruption or cancel reports/restores status appropriately.
- **Decrypt** prompts for the password (retry loop), opens/validates the archive via the reader (wrong password re-prompts; corrupt/tampered shows a failure warning), then shows a `SaveFileDialog` defaulting to `<original folder>\<original stem>-decrypted.zip` with ZIP filter. If the chosen destination equals the source, reject with a warning and let the user choose again. Write the verified decrypted copy atomically off the UI thread; success sets status `Decrypted copy saved to <path>.` and leaves the original encrypted backup selected/listed. Failure/cancel leaves the destination untouched and cleans temps. The decrypted filename does not match the backup naming pattern, so it is neither listed as a backup nor subject to retention. All password/KDF/decrypt work runs off the UI thread; cancellation/close and stale-generation rules match the existing history operation slot.
- While any password prompt is open, modal behavior prevents conflicting UI actions. All new actions respect backup-active/op-update state and accessible focus affordances.

### Documentation and smoke coverage

- `docs/user-guide.md`: add an **Encrypted backups** section covering enabling encryption, per-run password entry, password policy/no recovery, AES-256-GCM/PBKDF2, what is readable without the password, verifying/opening reports/decrypting, wrong-password vs tampering messages, restore steps for encrypted backups, history `Encrypted` display, and that decrypted copies are plaintext.
- `README.md`: mention optional encrypted backups and the Decrypt flow in the existing backup/history bullets.
- `docs/development.md`: document the outer/inner format, crypto parameters, reader abstraction, verified-write flow, temp/cleanup behavior, report line, history/test hooks and that there are no new dependencies.
- `docs/ui-smoke-checklist.md`: add an Encrypted backups section (create encrypted backup in both themes, cancel/mismatch/short validation, verify/report/decrypt prompts, wrong password retry, corrupt archive, minimum size/zoom, no password in config/log, temp cleanup).
- `tests/XivBackup.UiSmoke`: extend the `history` scenario with a synthetic encrypted backup and add an `encrypted` scenario (synthetic inputs, `EncryptBackups` enabled, an encrypted backup in the output folder for inspection; synthetic passwords only). List it in usage/chooser. Never use live data.
- Optional implementation detail: mark backlog item 3 as implemented/linked to this spec if consistent with existing backlog maintenance; do not implement other backlog items.

## Verification

- Build Release and run the full console test runner with the commands in Constraints.
- Core crypto/container tests: header constants/field validation; outer wrapper has exactly the three expected entries, `payload.enc` uncompressed, and unique payload sentinels/filenames do not appear in outer bytes; outer `RESTORE.md` has the encryption notice plus standard guide; inner decrypted ZIP has standard guide, report with encryption line and valid checksum manifest; round trip with Unicode and case-sensitive passwords; empty, multi-chunk, and exact-chunk-multiple payload chunking; missing password, wrong password, tampered header fields, tampered ciphertext/tags, truncated/extra/reordered chunks, missing final chunk and malformed outer/header all produce the specified exceptions/messages without exposing plaintext. Validation-order tests cover both markers, only one marker (stripped marker is not legacy), missing `RESTORE.md`, duplicate/extra outer entries, empty `payload.enc`, unsupported schema/cipher/format, malformed JSON, and malformed header with no password (invalid header wins over password-required).
- Writer/verified-save tests: encrypted write calls the verifier on decrypted inner content; verifier failure cleans all temp/final files; cancellation before/mid-write cleans temps; collision retries regenerate filenames/report and preserve existing files; optional-source skips and no-usable-payload behavior; no `.tmp`/plaintext temp remains in the output folder; unencrypted writer behavior remains.
- Service/config tests: `EncryptBackups` defaults false, round-trips, and config JSON never contains a password; missing/extra encryption argument fails with exit 2 and no ZIP; encrypted service run writes a decryptable archive, report/log state encryption, password never appears in log/result; retention/pruning works with encrypted backups.
- Reader/verifier tests: reader opens unencrypted and encrypted archives, exposes entries and cleans temp files on dispose/error; password-aware verifier reports Verified + Encrypted for correct password, PasswordRejected true for wrong/missing password on a valid header, PasswordRejected false for malformed wrappers/unsupported headers/payload corruption (including malformed header with no password), and preserves every existing unencrypted/manifest/legacy/cancellation test.
- History/UI presentation tests: encrypted scan row states and text/accessibility; invalid/malformed encrypted wrapper and stripped-marker wrapper -> Unknown/Unknown with `Encrypted = false` and never Legacy; encrypted report extraction requires correct password; history list formatting/palette contrast remains; Decrypt button enablement rules; password dialog validation/masking/accessibility/theme/DPI; workspace encryption checkbox initial state, `ReadConfig`, six-row layout and saved preference. Update `ArchiveFixtureTests`/`backup-report.txt` for `Encryption: None` only; assert mods/RESTORE fixtures unchanged.
- Smoke check with synthetic temp data only: create encrypted backup, verify/report/decrypt with right and wrong passwords, corrupt/tampered copy behavior, cancel flows, both themes, minimum window and 150% zoom.

## Left to the builder

Choose exact class/method names and file layout for the crypto primitives, header parser, archive reader and decryption helper; exact temp-file directory/delete-on-close mechanics (subject to plaintext staying out of the output folder and cleanup guarantees); exact password-dialog layout/metrics and how its fonts/DPI track the owner form; how the retry prompt loop is wired into `HistoryOperationSlot` and background tasks; exact toolbar column widths so Decrypt and all labels fit at minimum size/zoom; exact human-readable wording beyond the required notice/messages/fields; whether the backlog entry is marked implemented; and the test names/structure registered in `Program.cs`.
