# Optional Backup Encryption Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add optional password-protected backups using a readable ZIP wrapper with an authenticated AES-256-GCM encrypted inner backup, reusable archive reading/verification/decryption, and password-aware history UI.

**Architecture:** `XivBackup.Core` gets an encryption format/header codec and chunked AES-GCM payload primitive (`BackupEncryption.cs`), then a reusable `BackupArchiveReader`/`BackupArchive` wrapper that transparently opens plain or encrypted backups and decrypts to a temporary inner ZIP. `VerifiedZipWriter` keeps its unencrypted path and encrypts a verified inner ZIP into the outer wrapper for encrypted writes; `BackupService`, history scanning and the WinForms history panel consume the reader/format types. The app adds one `Encrypt backup` checkbox, a themed password dialog, and Decrypt/password prompt flows in Recent backups.

**Tech Stack:** C# .NET 10 (`XivBackup.Core` net10.0, `XivBackup.App` net10.0-windows WinForms), built-in `AesGcm`, `Rfc2898DeriveBytes.Pbkdf2`, `HMACSHA256`, `System.IO.Compression.ZipArchive`, `System.Text.Json`, owner-drawn WinForms controls.

**Spec:** `docs/superpowers/specs/2026-12-30-optional-backup-encryption-design.md`

## Global Constraints

- No new NuGet packages, native libraries, installer changes, palette keys or font families.
- Never use ZipCrypto or unauthenticated encryption; production writes use AES-256-GCM + PBKDF2-HMAC-SHA256 with 600,000 iterations and per-archive random 16-byte salt / 4-byte nonce prefix.
- Passwords are entered per operation, exist only in memory, and never appear in `config.json`, logs, reports, exception messages or temp file names. Only `EncryptBackups` is persisted.
- Encrypted wrapper must have exactly `RESTORE.md`, `manifest/encryption.json`, `payload.enc` (no duplicates/extras); either marker means encrypted family, never legacy. Validation order: wrapper/header structure → password present → password check → payload decrypt.
- Plaintext temp files stay out of the output folder; failure/cancel leaves no partial final ZIP, no temp files, no replaced destination, and temp readers clean up on dispose.
- Report adds `Encryption: None` or `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)`; only `Fixtures/Expected/backup-report.txt` and affected tests change intentionally; `RESTORE.md`, `mods.md`, `mods.json` fixtures stay unchanged.
- Tests use temporary directories and synthetic inputs only; register every new test in `tests/XivBackup.Tests/Program.cs`. Build/test commands: `dotnet build XivBackup.slnx -c Release`, `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
- UI uses existing `ThemePalette`, `ThemeApplier`, `RoundedSurface`, `ThemeButton`, `OptionCheckBox`, `UiFonts` roles, `AutoScaleMode.Dpi` and `UiDrawing.Scale`/zoom; keep WCAG contrast, accessible names and polite status.

## Review Focus

- Stripping one encryption marker or adding an extra outer entry must fail as an invalid encrypted wrapper, never verify as a legacy ZIP.
- A wrong password (valid header, failed `passwordCheck`) must re-prompt and must not be cached as a failed verification or reported as payload corruption; a malformed/unsupported header must fail non-retryably without prompting.
- Tampered ciphertext/tags, truncated/extra chunks and missing final records must be rejected before any unauthenticated plaintext is returned, and all temp files must be cleaned.
- Failed/canceled encrypted writes (including verifier failure and midstream cancellation) must leave no final ZIP, no outer temp and no plaintext inner temp in the output folder; collision retries must regenerate the report filename.
- At 150% zoom/minimum window size, the six-row Backup contents grid and the history toolbar with Decrypt must not clip or overlap; password dialogs must stay themed, masked, keyboard-operable and DPI-scaled.

---

### Task 1: Encryption format, header codec and chunked crypto primitive

**Files:**
- Create: `src/XivBackup.Core/BackupEncryption.cs`
- Modify: `src/XivBackup.Core/XivBackup.Core.csproj` (add `InternalsVisibleTo` for `XivBackup.Tests`)
- Modify: `src/XivBackup.Core/BackupFormat.cs` (add `RestoreEntry`, `EncryptionHeaderEntry`, `EncryptedPayloadEntry` constants)
- Create: `tests/XivBackup.Tests/EncryptionTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `BackupFormat.RestoreEntry = "RESTORE.md"`, `EncryptionHeaderEntry = "manifest/encryption.json"`, `EncryptedPayloadEntry = "payload.enc"`.
  - `BackupEncryptionFormat` constants: `FormatName = "XivBackup-Encrypted"`, `SchemaVersion = 1`, `CipherName = "AES-256-GCM"`, `KdfName = "PBKDF2-HMAC-SHA256"`, `DefaultIterations = 600000`, `MinIterations = 1`, `MaxIterations = 10000000`, `SaltSize = 16`, `NoncePrefixSize = 4`, `ChunkSize = 65536`, `TagSize = 16`; `ReportDescription` = `"AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)"`; `Descriptor(BackupEncryptionHeader)`.
  - `public sealed record BackupEncryptionHeader(string Format, int SchemaVersion, string Cipher, string Kdf, int Iterations, byte[] Salt, byte[] NoncePrefix, int ChunkSize, byte[] PasswordCheck)`.
  - `BackupEncryptionHeaderCodec.Render(BackupEncryptionHeader)`, `Parse(string)` (throws `BackupEncryptedDataException("Unsupported or invalid encrypted backup header: ...")`), `TryParse(string, out BackupEncryptionHeader?, out string error)` (strict exact fields, duplicate/unknown rejected, canonical base64, sizes/ranges validated).
  - `BackupPasswordRequiredException : IOException` (default message `"This backup is encrypted. Enter its password to continue."`), `BackupPasswordException : IOException` (default `"Incorrect password, or the encrypted header is damaged."`), `BackupEncryptedDataException : IOException` (message constructor; invalid wrapper/header/corrupt payload). These derive from `IOException` rather than `InvalidDataException` because `InvalidDataException` is sealed; all catch filters handle them alongside `InvalidDataException`.
  - `BackupEncryption(string password)` enforcing 8–1024 `string.Length` (throws `ArgumentException` with `"Enter a password."`, `"Use at least 8 characters."`, `"Use at most 1024 characters."`), internal `Password`, `ToString() => "BackupEncryption"` (never password).
  - `BackupPasswordPolicy.TryValidateNewPassword(string? password, string? confirmation, out string error)` (empty / <8 / >1024 / `"Passwords do not match."`) and `TryValidatePromptPassword(string? password, out string error)` (empty -> `"Enter the password."`).
  - Internal `BackupEncryptionWriterContext(string password, int iterations = BackupEncryptionFormat.DefaultIterations)`: `Header`, `HeaderJson`, `Task EncryptAsync(Stream plaintext, Stream ciphertext, CancellationToken)`, `IDisposable`; internal `BackupEncryptionReaderContext(BackupEncryptionHeader header, string password)` checks password in ctor (throws `BackupPasswordException`) and has `Task DecryptAsync(Stream ciphertext, Stream plaintext, CancellationToken)`, `IDisposable`.

- [ ] **Step 1: Write failing format/crypto tests** in `EncryptionTests.cs` and register them in `Program.cs`.
  - `HeaderRendersParsesAndRejectsInvalid`: render a generated header; assert exact field values and round trip; assert invalid cases return false/throw: malformed JSON, wrong `format`/`schemaVersion`/`cipher`/`kdf`, iterations `0` and `10_000_001`, salt 15/17 bytes, nonce prefix 3/5 bytes, password check 31/33 bytes, unknown field, duplicate field, non-canonical/whitespace base64, wrong chunk size. Assert error/exception message starts `"Unsupported or invalid encrypted backup header: "`.
  - `PasswordPolicyAndSecret`: valid 8-char and 1024-char passwords accepted; 7/1025 rejected with exact messages; empty/whitespace cases per policy; confirmation mismatch; `BackupEncryption.ToString()`, exception messages never contain the password.
  - `PayloadRoundTripsAtChunkBoundaries`: using `BackupEncryptionWriterContext(password, 1000)` / parsed header / reader context, round-trip byte payloads of lengths `0, 1, 65535, 65536, 65537, 131072`, asserting exact bytes and that ciphertext length is `20 + plaintextLength + 20 * ceil(...)` per record rules (empty is one 20-byte record; exact multiple adds a final 20-byte record).
  - `PasswordCheckDistinguishesWrongPasswordFromTampering`: wrong password throws `BackupPasswordException`; flipping any header field and reconstructing header causes `BackupPasswordException`; with correct password, flipping ciphertext/tag byte, truncating payload, appending bytes, changing a record length to `> chunkSize`, removing the final record (cut after full chunk) all throw `BackupEncryptedDataException` with `"The encrypted backup payload is corrupted or has been tampered with."` and write no plaintext from the failing chunk (pre-fill destination buffer or check output length before failure is not relied on; verify thrown message).
  - `UnicodeAndCaseSensitivePasswords`: e.g. `"pässwörd-猫-123"` round-trips; uppercase/lowercase variants are rejected as wrong password.

- [ ] **Step 2: Run tests to confirm failure**: `dotnet build XivBackup.slnx -c Release` fails for missing types; after adding stubs or directly implement.

- [ ] **Step 3: Implement `BackupEncryption.cs` and constants.**
  - Header JSON fixed property order and indented UTF-8 no BOM; strict parser requires exactly the nine fields, exact constants, canonical base64 (`Convert.ToBase64String(decoded) == original`), iteration range, sizes.
  - Descriptor exactly `XivBackup-Encrypted|1|AES-256-GCM|PBKDF2-HMAC-SHA256|<iterations>|<saltBase64>|<noncePrefixBase64>|<chunkSize>` (invariant culture). Keys: PBKDF2-HMAC-SHA256 over exact UTF-8 password bytes, 64 bytes; first 32 AES key, last 32 check key. Password check HMAC-SHA256 over UTF-8 `"XivBackup password check v1\n" + descriptor`; compare with `CryptographicOperations.FixedTimeEquals`.
  - Writer context generates random salt (16) and nonce prefix (4), computes password check, renders `HeaderJson`; `EncryptAsync` streams 65,536-byte chunks: record = 4-byte big-endian length `L` + ciphertext + 16-byte tag; non-final `L == 65536`, final `L < 65536` (empty payload emits one `L=0` record; exact multiple emits trailing `L=0` record). Nonce = 4-byte prefix + 8-byte big-endian chunk index. AAD = UTF-8 `descriptor + "\nchunk=" + index + "\nfinal=" + (isFinal ? "1" : "0")` invariant.
  - Reader context verifies password check, then `DecryptAsync` validates each record (`L <= chunkSize`, exact reads, final record, no trailing bytes), authenticates each chunk with `AesGcm(key, 16)` before writing plaintext, throws `BackupEncryptedDataException` with the corrupt message on framing/tag errors; disposal zeros key arrays.
  - Add `<InternalsVisibleTo Include="XivBackup.Tests" />` to `XivBackup.Core.csproj`.

- [ ] **Step 4: Run tests to confirm pass**: build Release, run test runner; all new tests and existing tests pass.

- [ ] **Step 5: Commit**: `git add src/XivBackup.Core/BackupEncryption.cs src/XivBackup.Core/BackupFormat.cs src/XivBackup.Core/XivBackup.Core.csproj tests/XivBackup.Tests/EncryptionTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add authenticated backup encryption format"`

---

### Task 2: Reusable archive reader, inspection and password-aware verification/decryption

**Files:**
- Create: `src/XivBackup.Core/BackupArchive.cs`
- Modify: `src/XivBackup.Core/BackupVerifier.cs`
- Modify: `tests/XivBackup.Tests/EncryptionTests.cs` (or add `BackupArchiveTests.cs`)
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public enum BackupArchiveKind { Unencrypted, Encrypted, InvalidEncrypted }`
  - `public sealed record BackupArchiveInspection(BackupArchiveKind Kind, string? Error)`
  - `public static class BackupArchiveReader`:
    - `static BackupArchiveInspection Inspect(ZipArchive zip)` — no markers => `Unencrypted`; either marker => validate exact wrapper (exactly `RESTORE.md`, `manifest/encryption.json`, `payload.enc`, no duplicates/directories/extras, non-empty `payload.enc`) and parse header; malformed => `InvalidEncrypted` with exact `"Invalid encrypted backup wrapper: ..."` / header error message; valid => `Encrypted`.
    - `static Task<BackupArchive> OpenAsync(string path, string? password, CancellationToken token)` — open outer ZIP; `Unencrypted` returns direct archive; `InvalidEncrypted` throws `BackupEncryptedDataException(error)`; `Encrypted` validation order: wrapper/header already parsed, then empty/null password -> `BackupPasswordRequiredException`, then `BackupEncryptionReaderContext` password check (`BackupPasswordException` on mismatch), then decrypt `payload.enc` to a temp inner ZIP in the system temp folder (`Path.Combine(Path.GetTempPath(), "XivBackup")` or similar, unique `.zip`), authenticate entirely, open inner `ZipArchive`; failures/cleanup delete temp. Outer open/ZIP-corrupt errors become `InvalidDataException("Cannot open archive: ...")`.
    - `static Task DecryptToFileAsync(string sourcePath, string password, string destinationPath, CancellationToken token)` — opens encrypted archive, ensures encrypted, verifies inner archive, saves decrypted copy atomically.
  - `public sealed class BackupArchive : IDisposable`: `bool IsEncrypted`, `IReadOnlyList<string> EntryNames`, `ZipArchiveEntry? FindEntry(string name)`, `Stream OpenEntry(string name)`, `Task SaveDecryptedCopyAsync(string destinationPath, CancellationToken token)` (verifies inner archive; rejects destination equal to source full path case-insensitively; writes temp in destination dir, moves with overwrite true, cleans temp; throws `InvalidDataException` with problems on verification failure; `InvalidOperationException` if not encrypted), internal `ZipArchive Zip`, internal `string? InnerZipPath`, internal `string? TemporaryPath` for tests. Dispose closes and deletes temp.
  - `BackupVerificationResult` gains optional trailing `bool Encrypted = false, bool PasswordRejected = false`.
  - `BackupVerifier.VerifyOpenAsync(BackupArchive archive, CancellationToken token)` and `VerifyAsync(string path, string? password, CancellationToken token)`; existing `VerifyAsync(string path, CancellationToken token)` delegates with `null` password. Password-required/wrong-password -> `Failed` with exception message, `Encrypted = true`, `PasswordRejected = true`; `BackupEncryptedDataException` (invalid wrapper/header/corrupt payload) -> `Failed` with message, `Encrypted = true`, `PasswordRejected = false`; unencrypted open/IO errors keep `"Cannot open archive: ..."` and false flags. Success: encrypted summary `"Encrypted backup verified: N entries match SHA-256."` (or `"Encrypted legacy check passed: ..."` for legacy); all existing unencrypted outcome/check/problem behavior unchanged. Cancellation throws.

- [ ] **Step 1: Write failing tests**:
  - `ReaderInspectsEncryptedAndUnencrypted`: create plain archive via existing helper and encrypted wrapper via a test helper using `BackupEncryptionWriterContext` (low iterations) or writer when available; assert `OpenAsync` unencrypted `IsEncrypted=false`, encrypted `IsEncrypted=true`, entries include inner entries, wrong/missing password exception types and messages, temp path exists while open and is deleted after dispose/failure. (Helper may write inner ZIP with `ZipArchive` + `BackupEncryptionWriterContext` directly in this task.)
  - `WrapperValidationAndMarkerStripping`: build wrappers missing header, missing payload, missing `RESTORE.md`, extra entry, duplicate entry, empty payload, malformed JSON; assert `Inspect` returns `InvalidEncrypted` with exact message prefixes, `OpenAsync` throws `BackupEncryptedDataException` even with null/wrong password (header/wrapper validation before password required); stripped-marker archive is not opened as unencrypted/legacy.
  - `VerifierClassifiesEncryptedFailures`: correct password -> `Verified`, `Encrypted=true`, `PasswordRejected=false`, summary starts `"Encrypted backup verified:"`; null password -> failed password required with rejected true; wrong password -> `"Incorrect password, or the encrypted header is damaged."` rejected true; malformed header/wrapper with null password -> invalid header/wrapper, rejected false, no password prompt; payload byte flip with correct password -> corrupt/tamper message, rejected false; inner checksum mismatch (valid outer with tampered inner) -> `Failed`, `Encrypted=true`, rejected false; existing unencrypted verifier tests pass unchanged.
  - `DecryptToFileVerifiesAndCleansUp`: decrypt to temp destination equals original inner ZIP entries; destination temp created and final file exists; wrong password/corrupt payload/cancel leaves existing destination unchanged and no `.tmp`; source==destination rejected; unencrypted source rejected; decrypted copy itself verifies as `Verified` with no password via `BackupVerifier`; `BackupArchive.SaveDecryptedCopyAsync` temp cleanup.

- [ ] **Step 2: Run tests to confirm failure** (build fails until types implemented).

- [ ] **Step 3: Implement `BackupArchive.cs` and refactor `BackupVerifier.cs`.**
  - Use UTF-8 `ZipArchive` with `leaveOpen:false` on outer streams; wrapper inspection reads `manifest/encryption.json` with `StreamReader(UTF8)` and parses via codec. Ensure outer CRC check occurs while streaming `payload.enc` to decryption (read to end of entry).
  - Map inner/reader errors: `BackupPasswordRequiredException`, `BackupPasswordException` preserved; invalid wrapper/header -> `BackupEncryptedDataException`; payload decrypt/framing/outer entry read errors after password check -> `BackupEncryptedDataException("The encrypted backup payload is corrupted or has been tampered with.")`; outer ZIP open errors -> `InvalidDataException("Cannot open archive: ...")`.
  - `BackupArchive` holds temp path, inner `ZipArchive`, source path; Dispose closes zip then deletes temp ignoring missing; `SaveDecryptedCopyAsync` calls `BackupVerifier.VerifyOpenAsync(this, token)` and refuses Failed; writes `.guid.decrypt.tmp` in destination dir, copies inner temp bytes, `File.Move(tmp, destination, overwrite: true)` after token check; cleanup.
  - Refactor existing verifier methods to work on `ZipArchive` from `archive.Zip`; preserve duplicate/manifest/legacy/cancellation behavior and message strings.

- [ ] **Step 4: Run tests to confirm pass**; existing verifier tests pass.

- [ ] **Step 5: Commit**: `git add src/XivBackup.Core/BackupArchive.cs src/XivBackup.Core/BackupVerifier.cs tests/XivBackup.Tests/EncryptionTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add reusable encrypted archive reader and verification"`

---

### Task 3: Writer, report, restore guide, service and configuration integration

**Files:**
- Modify: `src/XivBackup.Core/ArchiveModels.cs` (`ArchiveWriteSummary` trailing `bool Encrypted = false`)
- Modify: `src/XivBackup.Core/VerifiedZipWriter.cs` (encrypted write path, `BackupEncryption? encryption = null` trailing parameter, internal `int? EncryptionIterationsOverride { get; init; }` test hook)
- Modify: `src/XivBackup.Core/BackupConfig.cs` (`EncryptBackups` bool default false)
- Modify: `src/XivBackup.Core/BackupService.cs` (signature/validation/log/report, `BackupResult` trailing `bool Encrypted = false`)
- Modify: `src/XivBackup.Core/ReportRenderer.cs` (`BackupReport` trailing `bool Encrypted = false`, report line, `EncryptedRestoreGuide()`), `RestoreGuide.md` unchanged
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt` (add `Encryption: None`)
- Modify: `tests/XivBackup.Tests/BackupTests.cs`, `RenderingTests.cs`, `ArchiveFixtureTests.cs`, `ConfigTests.cs`, `Program.cs`

**Interfaces:**
- Produces:
  - `VerifiedZipWriter.WriteAsync(string finalPath, IReadOnlyList<ArchiveItem> items, Func<ArchiveWriteSummary,string> reportFactory, CancellationToken cancellationToken, BackupEncryption? encryption = null)`; unencrypted path/output unchanged except `ArchiveWriteSummary.Encrypted=false`.
  - Encrypted writer flow as spec: inner ZIP temp in system temp with standard report/checksums using candidate filename, verify outer via `BackupArchiveReader.OpenAsync(tmp, password, token)` + `verifier.VerifyAsync(opened.InnerZipPath!, allDigests, token)`, atomic move; outer entries exactly `RESTORE.md`, `manifest/encryption.json`, `payload.enc` (NoCompression); outer RESTORE includes encryption preamble + standard guide; inner report line `Encryption: ...`; cleanup all temps in finally; collision retries regenerate everything.
  - `BackupService.RunAsync(BackupConfig config, string? overrideFile, IProgress<BackupProgress>? progress, CancellationToken cancellationToken, Action<string>? logCallback = null, BackupEncryption? encryption = null)`; validates `EncryptBackups` vs `encryption` before preflight/writing; logs encryption info and `Verified encrypted backup: <path>`; progress `"Creating and verifying encrypted backup..."`; encrypted success summary `"Encrypted backup saved to <path>"`; `BackupResult.Encrypted`.
  - `ReportRenderer.Render` prints `Encryption: None` or `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)` after checksum manifest; `ReportRenderer.EncryptedRestoreGuide()` returns preamble + standard guide.
  - Fixture `backup-report.txt` updated with `Encryption: None`; `RESTORE.md` fixture unchanged.

- [ ] **Step 1: Write failing tests**:
  - In `EncryptionTests.cs`/`BackupTests.cs`: `WriterEncryptedArchiveLayoutAndRoundTrip`: create items including sentinel entry `secret/sentinel.txt` content `"TOP-SECRET-SENTINEL-...";` write encrypted; outer entries exactly 3 in order; `payload.enc` `CompressedLength == Length` (stored); outer bytes do not contain sentinel name/content; outer `RESTORE.md` contains `This backup is encrypted` and `## 5. Verify a backup`; decrypt via reader; inner entries include payload/report/checksums; inner report contains `Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)` and `Encryption: None` absent; checksum manifest valid; report output filename equals final outer filename.
  - `WriterEncryptedFailureCleanupAndCollision`: broken source, broken verifier, missing required source, cancellation before/midstream leave output dir with no `.zip`, no `.tmp` and temp cleanup; existing encrypted destination preserved + retry collision; colliding verifier sees 2 calls, report filename matches final, no leftover tmp; verifier failure produces failed service result and no ZIP/temp.
  - `ServiceEncryptsAndLogsWithoutPassword`: synthetic temp inputs; config `EncryptBackups=true` + `BackupEncryption("s3cret-pass")` -> success, ZIP decrypts with password, result.Encrypted true, summary contains `"Encrypted backup saved"`, log contains cipher/KDF/iterations and `Verified encrypted backup`, log/config/result never contain `"s3cret-pass"`; missing password / extra password with flag false fails exit 2 with clear log and no ZIP; unencrypted service run report has `Encryption: None`.
  - `ConfigEncryptBackupsDefaultsAndRoundTrips`: fresh/legacy false; save true/load true; JSON contains `"EncryptBackups": true` and no `"Password"`/password text.
  - Update `RenderingTests.ReportFormattingIsCultureIndependent` assert `Encryption: None` and add encrypted report line test; update `ArchiveFixtureTests` expectations from fixture; verify mods/RESTORE fixtures unchanged.

- [ ] **Step 2: Run tests to confirm failure**.

- [ ] **Step 3: Implement writer/report/service/config changes** per design. Details:
  - Refactor inner ZIP writing into shared helper used by both paths; pass `outputFileName` and `encrypted` to `ArchiveWriteSummary`/`reportFactory`; unencrypted write still creates temp in output dir and verifies with verifier; encrypted writes inner temp in system temp, outer temp `.guid.zip.tmp` in output dir, calls `BackupArchiveReader.OpenAsync` using password and `verifier` on `opened.InnerZipPath`, moves atomically; use `EncryptionIterationsOverride ?? DefaultIterations` for writer context; cleanup in finally.
  - Outer entries write `BackupFormat.RestoreEntry`, `BackupFormat.EncryptionHeaderEntry`, `BackupFormat.EncryptedPayloadEntry`; payload stored `CompressionLevel.NoCompression`.
  - `BackupService`: after log start, validate:
    - `config.EncryptBackups && encryption is null` -> throw `ArgumentException("Encryption is enabled but no password was provided.")`
    - `!config.EncryptBackups && encryption is not null` -> throw `ArgumentException("Encryption was provided but EncryptBackups is disabled.")`
    - log encryption info when enabled; progress/verified line/summary/result per design; reportFactory passes `summary.Encrypted`.
  - `ReportRenderer`: add line and `EncryptedRestoreGuide()` preamble; fixture update.

- [ ] **Step 4: Run tests to confirm pass** (existing tests updated only for intentional report line).

- [ ] **Step 5: Commit**: `git add src/XivBackup.Core tests/XivBackup.Tests && git commit -m "write and report encrypted backups"`

---

### Task 4: Encrypted history scanning and display helpers

**Files:**
- Modify: `src/XivBackup.Core/BackupHistory.cs` (enum values, `BackupHistoryEntry.Encrypted = false`, scanner uses `BackupArchiveReader.Inspect`)
- Modify: `tests/XivBackup.Tests/HistoryTests.cs`, `Program.cs`
- Modify later in UI task: `src/XivBackup.App/BackupHistoryList.cs` and `tests/XivBackup.Tests/AppPresentationTests.cs`

**Interfaces:**
- Produces:
  - `BackupReportStatus.Encrypted`, `BackupChecksumState.Encrypted`, `BackupHistoryEntry(..., string Detail, bool Encrypted = false)`.
  - `BackupHistoryScanner`: valid encrypted wrapper -> `Status = Encrypted`, `Checksums = Encrypted`, `Encrypted = true`, timestamp from filename, size from file, warnings/errors 0, `Detail = "Password required"`; invalid marker wrapper/header -> `Unknown`/`Unknown`, `Encrypted = false`, detail = inspection error; unencrypted unchanged; corrupt outer zip still unreadable Unknown/Unknown.
  - `BackupHistoryList.ReportText(Encrypted) => "Encrypted"`, `ChecksText(Encrypted) => "Encrypted"` and accessible summary includes it; display color uses existing palette roles (e.g., `Ink` for encrypted report/checks, no new color pairs).

- [ ] **Step 1: Write failing tests**:
  - `HistoryScanMarksEncryptedArchives`: create synthetic encrypted backup with known name timestamp (using helper/writer with low iterations), plus unencrypted, plus malformed encrypted wrapper (e.g., strip marker / bad header), plus corrupt bytes; scan; assert encrypted entry status/checks/detail/Encrypted true, filename timestamp; malformed and corrupt entries Unknown/Unknown Encrypted false with nonempty detail; valid legacy untouched; never treated Legacy.
  - `EncryptedHistoryListDisplay`: `ReportText`/`ChecksText`/`AccessibleSummary` include `Encrypted`; existing history tests still pass.

- [ ] **Step 2: Run tests to confirm failure**.

- [ ] **Step 3: Implement** history scanner changes using `BackupArchiveReader.Inspect(zip)` and list helpers; ensure `Unknown` helper defaults Encrypted false.

- [ ] **Step 4: Run tests to confirm pass**.

- [ ] **Step 5: Commit**: `git add src/XivBackup.Core/BackupHistory.cs src/XivBackup.App/BackupHistoryList.cs tests/XivBackup.Tests/HistoryTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "show encrypted backups in history"`

---

### Task 5: WinForms UI — encryption option, password dialog and history actions

**Files:**
- Modify: `src/XivBackup.App/ModernControls.cs` (optional `IZoomFactorProvider` support in `UiDrawing.Scale`)
- Create: `src/XivBackup.App/PasswordDialog.cs`
- Modify: `src/XivBackup.App/MainForm.cs` (encryption checkbox, `ReadConfig`, RunBackup prompt flow)
- Modify: `src/XivBackup.App/MainForm.History.cs` (Decrypt button/toolbar, password loops for Verify/Open report/Decrypt, encrypted report extraction)
- Create: `src/XivBackup.App/MainForm.Encryption.cs` (prompt helpers if split)
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs`, `Program.cs`

**Interfaces:**
- Produces:
  - `OptionCheckBox encryptBackup` in Backup contents with text `"Encrypt backup"`, detail `"Password-protected (AES-256-GCM)"`; six-row options grid; `ReadConfig` copies `EncryptBackups = encryptBackup.Checked`.
  - `enum PasswordDialogMode { Create, Prompt }` and `sealed class BackupPasswordDialog : Form, IZoomFactorProvider` with constructor `(ThemePalette palette, UiFonts fonts, double zoomFactor, PasswordDialogMode mode, string title, string message, string acceptText, string? initialError = null)`; internal properties `PasswordBox`, `ConfirmBox`, `ErrorLabel`, `PrimaryButton`, `CancelButton`, `ResultPassword`, `ZoomFactor`; internal `bool ValidateAndCapture()`; masked fields, accessible names `"Backup password"`/`"Confirm backup password"`, inline errors, Enter/Escape, themed, `AutoScaleMode.Dpi`, `AutoScaleDimensions` scaling with zoom, no button clipping.
  - `MainForm.PromptCreateBackupPassword()` returns password/null (dialog Create mode, title `Encrypt backup`, message about no save/recovery, accept `"Create Backup"`); `MainForm.PromptArchivePassword(string title, string message, string acceptText, string? error)` for prompt mode.
  - `RunBackup`: if `encryptBackup.Checked`, prompt before `ReadConfig`/save/clearing log; Cancel returns without side effects; accepted run passes `new BackupEncryption(password)` to `service.RunAsync`.
  - History: `decryptBackup` ThemeButton `"Decrypt"` in toolbar between Open report and Reveal, accessible name `"Decrypt selected backup"`, enabled only when selected `Entry.Encrypted` and `canModify`; Verify/Open report prompt with retry on `PasswordRejected`/`BackupPasswordException`; Decrypt prompts/validates, uses SaveFileDialog default `<dir>\<stem>-decrypted.zip`, rejects source==destination with warning and re-prompts, saves via `BackupArchive.SaveDecryptedCopyAsync` off UI thread, status `"Decrypted copy saved to <path>."`, no temp/final side effects on failure/cancel; encrypted report extraction async through reader; all password/KDF/decrypt work off UI thread via existing history slot/background patterns. `ExtractReportToTempAsync(string zipPath, string? password, CancellationToken token)` internal static; sync `ExtractReportToTemp` preserved for unencrypted tests.

- [ ] **Step 1: Write failing presentation tests** in `AppPresentationTests.cs`:
  - `MainFormEncryptionOptionReadsAndSavesPreference`: create form with `EncryptBackups` true/false; field `encryptBackup` exists with expected text/detail/Checked; toggle and invoke `ReadConfig` -> matches; save/load config preserves; no password field in config.
  - `PasswordDialogValidatesAndMasks`: for create mode in both palettes: `UseSystemPasswordChar` true on both fields, accessible names, `AutoScaleMode.Dpi`, `ZoomFactor` matches passed, empty/<8/mismatch produce exact inline errors and `ValidateAndCapture` false, valid matching sets `ResultPassword`/true; prompt mode empty error and nonempty capture; initial error text shown; error label uses `FailedText`? (can assert `ErrorLabel.Text` and palette applied `PrimaryButton`/form BackColor).
  - `HistoryFormatsEncryptedAndGatesDecrypt`: `ReportText(Encrypted)=="Encrypted"`, `ChecksText(Encrypted)=="Encrypted"`, accessible summary contains `"Encrypted"`; form with `backupList.SetRows` encrypted row selected -> `decryptBackup.Enabled` true; unencrypted row -> false; button appears in toolbar; existing history tests pass.
  - `EncryptedReportExtractionUsesPassword`: create encrypted backup in temp via writer; `ExtractReportToTempAsync(path, password, default)` writes report containing `Encryption: AES-256-GCM`; wrong password throws `BackupPasswordException`; missing password throws `BackupPasswordRequiredException`; existing unencrypted `ExtractReportToTempWritesReportText` passes.
  - Add layout sanity test that options grid has six rows and encryption checkbox exists at minimum scaled config (or inspect row count); existing layout tests pass (update any fixed expectations only if genuinely intentional).
  - Register new tests in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**.

- [ ] **Step 3: Implement UI changes**:
  - `UiDrawing.Scale`: `control.FindForm() is MainForm form ? form.ZoomFactor : control.FindForm() is IZoomFactorProvider zoom ? zoom.ZoomFactor : 1.0`.
  - `BackupPasswordDialog`: build with `TableLayoutPanel`/`Grid` patterns, `RoundedSurface` field frames (Tag `"input"`, CornerRadius 4, input TextBoxes BorderStyle.None), themed labels with `Tag="muted"`, ErrorLabel `ForeColor = palette["FailedText"]`, `ThemeButton` Cancel (outline) and primary accept, `ThemeApplier.Apply(this, palette)` + title bar on handle; bind fonts passed; `AutoScaleMode = Dpi`, `AutoScaleDimensions = new SizeF((float)(96.0 / zoomFactor), ...)`, `AcceptButton`/`CancelButton` set, validate inline via `BackupPasswordPolicy`, focus password on show, `ResultPassword` only on success; masks and MaxLength 1024.
  - MainForm: add checkbox field/row; `ReadConfig`; `RunBackup` prompt flow; prompt helpers; toolbar column 11 with Decrypt width 78, add button/event/action enablement; password retry loops using result/exception flags; Decrypt flow with SaveFileDialog/source check/background save; encrypted report extraction async; preserve existing status/cancel/stale-generation behavior. Ensure encrypted verification prompt errors use `"Incorrect password, or the encrypted header is damaged."`, malformed/corrupt errors are non-retryable messages.
  - `BackupHistoryList` helpers/colors from Task 4.

- [ ] **Step 4: Run tests to confirm pass**; run UI smoke manually where feasible with synthetic temp data; check no compile warnings.

- [ ] **Step 5: Commit**: `git add src/XivBackup.App tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs && git commit -m "add encrypted backup UI and history actions"`

---

### Task 6: UiSmoke scenarios, documentation and final verification

**Files:**
- Modify: `tests/XivBackup.UiSmoke/Program.cs` (add `encrypted` scenario; add synthetic encrypted backup to `history` scenario via writer with synthetic password)
- Modify: `docs/user-guide.md`, `README.md`, `docs/development.md`, `docs/ui-smoke-checklist.md` (and backlog status if desired)
- Possibly update `docs/backlog.md` item 3 status only

**Steps:**
- [ ] **Step 1:** Add synthetic `encrypted` scenario to UiSmoke: temp synthetic mods/launcher, `config.EncryptBackups = true`, create an encrypted backup in output folder with synthetic password and `File.WriteAllText`/writer helper (low iteration override not accessible from UiSmoke unless writer normal 600k; acceptable one-time), include in chooser/usage; update `history` scenario to add an encrypted entry (encrypted backup with synthetic password) so history displays `Encrypted`; no live folders.
- [ ] **Step 2:** Update docs:
  - `docs/user-guide.md`: Encrypted backups section (enable, per-run password dialog, policy/no recovery, AES-256-GCM/PBKDF2, no password saved, outer readable RESTORE/metadata, Verify/Open report prompt, wrong password vs corrupt messages, Decrypt and restore steps, history Encrypted display, decrypted copies are plaintext).
  - `README.md`: mention optional encryption/Decrypt.
  - `docs/development.md`: format/header/chunking/temp flow, reader/verifier/history/UI hooks, no new dependencies, test/UI smoke scenario.
  - `docs/ui-smoke-checklist.md`: add encrypted checks (create/cancel validation, verify/report/decrypt prompts, wrong password retry, corrupt archive, history Encrypted row, minimum size/150% zoom, both themes, config/log no password, temp cleanup).
- [ ] **Step 3:** Run full verification:
  - `dotnet build XivBackup.slnx -c Release`
  - `dotnet run --project tests/XivBackup.Tests -c Release --no-build`
  - report results in final response.
- [ ] **Step 4:** Commit docs/UiSmoke changes.
- [ ] **Step 5:** Finish the branch per `finishing-a-development-branch` (commit spec/plan/implementation, push branch, open PR, merge automatically when required checks are green per AGENTS.md; ensure no unrelated files included).
