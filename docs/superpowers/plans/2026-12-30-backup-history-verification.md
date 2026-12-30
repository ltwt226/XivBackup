# Backup History and Re-verification Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a Recent backups lower-panel mode, embedded SHA-256 checksum manifests with re-verification, legacy CRC checks and opt-in retention.

**Architecture:** Core gets format/verification/history/retention services (no UI dependencies); the WinForms lower panel gets a second mode sharing its header/theme/zoom/DPI plumbing; tests use the existing custom console runner with synthetic temp directories.

**Tech Stack:** C# .NET 10 (`XivBackup.Core` net10.0, `XivBackup.App` net10.0-windows WinForms), `System.IO.Compression.ZipArchive`, `System.Text.Json`, `System.Security.Cryptography.SHA256`, owner-drawn WinForms control.

**Spec:** `docs/superpowers/specs/2026-12-30-backup-history-verification-design.md`

## Global Constraints

- No new NuGet packages, palette tokens or font families.
- Generated names, manifests, reports and fixtures stay culture-invariant; lower-case hex and `InvariantCulture` for generated text.
- Only intentional fixture updates: `Fixtures/Expected/RESTORE.md`, `Fixtures/Expected/backup-report.txt`, and the archive entry list in `ArchiveFixtureTests`; `mods.md`/`mods.json` fixtures must not change.
- Custom drawing scales through `UiDrawing.Scale`/`DeviceDpi`/zoom; all new fonts bind through `UiFonts` roles; keyboard focus cues, accessible names, polite live status and existing WCAG contrast stay intact.
- Never test against live FFXIV/mod folders; use `TempDirectory`/synthetic temp dirs only.
- Register every new test method in `tests/XivBackup.Tests/Program.cs`.
- Build/test commands from repo root: `dotnet build XivBackup.slnx -c Release`, `dotnet run --project tests/XivBackup.Tests -c Release --no-build`.
- Core verification/retention code must never throw for per-file IO/ZIP corruption (except cancellation); UI background callbacks must ignore stale/canceled/disposed completions.

## Review Focus

- A pre-existing future-dated ZIP (clock skew/copy) must never cause auto-prune to delete the run's just-written protected ZIP; `BackupRetention` tests pass the current run path and assert it survives while other expired files are pruned.
- A corrupt/truncated ZIP in the output folder must appear in history as `Unknown`/`Unknown`, verify as `Failed`, and never crash the scan; `HistoryTests`/`BackupVerifierTests` cover corrupt files.
- A malformed or tampered `manifest/checksums.json` (self-listing, duplicates, bad hash/algorithm/schema) must fail verification with readable problems; `BackupVerifierTests` cover each case.
- The history body must remain usable at the 681px minimum client height with the update notice, and scale at 150% zoom without overlapping the workspace; `UiLayout` exact-height tests plus the UI smoke scenario cover this.
- A locked/failed deletion during prune/cleanup must leave that file in place, report the failure and never turn a completed backup into a failure; retention and service tests cover it.

---

### Task 1: Checksum manifest format and writer integration

**Files:**
- Create: `src/XivBackup.Core/BackupFormat.cs`
- Modify: `src/XivBackup.Core/VerifiedZipWriter.cs`
- Modify: `tests/XivBackup.Tests/ArchiveFixtureTests.cs`
- Create: `tests/XivBackup.Tests/BackupFormatTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public static class BackupFormat` constants: `ReportEntry = "manifest/backup-report.txt"`, `ChecksumsEntry = "manifest/checksums.json"`, `ChecksumAlgorithm = "SHA-256"`, `ChecksumSchemaVersion = 1`.
  - `public static class ZipHashing { public static Task<string> Sha256Async(Stream stream, CancellationToken token); }` (lower-case hex).
  - `public static class ChecksumManifest { public static string Render(IReadOnlyList<EntryDigest> digests); public static bool TryParse(string json, out IReadOnlyList<EntryDigest> entries, out string error); }`
  - `VerifiedZipWriter` now always writes and verifies `manifest/checksums.json`; final `ZipWriteResult.Summary` excludes `ReportEntry` and `ChecksumsEntry` from `EntryNames`/`Digests`.

- [ ] **Step 1: Write failing manifest/writer tests**

In `BackupFormatTests.cs`:
```csharp
public static Task ManifestRendersSortedAndParses()
{
    var json = ChecksumManifest.Render([
        new("b.txt", 3, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),
        new("a.txt", 1, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]);
    using var doc = System.Text.Json.JsonDocument.Parse(json);
    var root = doc.RootElement;
    Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
    Assert.Equal("SHA-256", root.GetProperty("algorithm").GetString());
    Assert.Equal("a.txt", root.GetProperty("entries")[0].GetProperty("name").GetString());
    Assert.Equal("b.txt", root.GetProperty("entries")[1].GetProperty("name").GetString());
    Assert.True(ChecksumManifest.TryParse(json, out var parsed, out _));
    Assert.Equal(2, parsed.Count);
    Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":2,"algorithm":"SHA-256","entries":[]}""", out _, out _));
    Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"MD5","entries":[]}""", out _, out _));
    Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"SHA-256","entries":[{"name":"x","length":1,"sha256":"zz"}]}""", out _, out _));
    Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"SHA-256","entries":[{"name":"x","length":1,"sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},{"name":"x","length":2,"sha256":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}]}""", out _, out _));
    return Task.CompletedTask;
}

public static async Task WriterAddsVerifiedChecksumManifest()
{
    using var temp = new TempDirectory();
    var path = Path.Combine(temp.Path, "out.zip");
    var report = "report text";
    var result = await new VerifiedZipWriter().WriteAsync(path, [
        new("RESTORE.md", Content: System.Text.Encoding.UTF8.GetBytes("restore"), Required: true),
        new("data/a.txt", Content: [1, 2, 3], Required: true)
    ], _ => report, default);
    Assert.Equal("RESTORE.md|data/a.txt", string.Join("|", result.Summary.EntryNames.OrderBy(n => n, StringComparer.Ordinal)));
    using var zip = System.IO.Compression.ZipFile.OpenRead(path);
    string[] names = zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
    Assert.Equal("RESTORE.md|data/a.txt|manifest/backup-report.txt|manifest/checksums.json", string.Join("|", names));
    using var reader = new StreamReader(zip.GetEntry("manifest/checksums.json")!.Open());
    Assert.True(ChecksumManifest.TryParse(await reader.ReadToEndAsync(), out var entries, out _));
    Assert.Equal("RESTORE.md|data/a.txt|manifest/backup-report.txt",
        string.Join("|", entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal)));
    foreach (var entry in entries)
    {
        var zipEntry = zip.GetEntry(entry.Name)!;
        using var stream = zipEntry.Open();
        Assert.Equal(zipEntry.Length, entry.Length);
        Assert.Equal(await ZipHashing.Sha256Async(stream, default), entry.Sha256);
    }
    await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter().WriteAsync(
        Path.Combine(temp.Path, "dupe.zip"), [new("manifest/checksums.json", Content: [1])], _ => "r", default));
}
```
Update `ArchiveFixtureTests.MatchesReferenceArchive` expected entry list to include `manifest/checksums.json` and assert its parsed entries cover every other ZIP entry (names, lengths, hashes). Register both new test methods in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Run: `dotnet build XivBackup.slnx -c Release` → expected: compile errors for missing `BackupFormat`/`ChecksumManifest`/`ZipHashing` and the new test registrations.

- [ ] **Step 3: Implement format/manifest/writer**

`BackupFormat.cs`:
- `Render` sorts a copy ordinal by `Name`, serializes `{ schemaVersion=1, algorithm="SHA-256", entries=[{ name, length, sha256 }] }` indented (no timestamp).
- `TryParse` reads JSON with `JsonDocument`: require root object, integer `schemaVersion == 1`, string `algorithm == "SHA-256"`, entries array; each entry requires non-empty string `name`, integer `length >= 0`, 64-hex string `sha256` (normalize to lower-case); reject duplicate names ordinal; return false with a readable `error` for invalid JSON/schema/fields; ignore unknown extra fields.
- `ZipHashing.Sha256Async` streams with `SHA256.HashDataAsync` and `Convert.ToHexStringLower`.

`VerifiedZipWriter.cs`:
- Use `ZipHashing.Sha256Async` in `ZipVerifier.VerifyAsync` (same exact count/length/hash behavior).
- Reject `ReportEntry` and `ChecksumsEntry` in the duplicate-name guard.
- After writing `ReportEntry` and adding its digest, call `ChecksumManifest.Render(digests)` and write `ChecksumsEntry` as a normal entry, adding its digest.
- Verify the complete digest list (payload + report + checksums) with the existing `ZipVerifier`; return payload summary excluding both generated entries.

- [ ] **Step 4: Run tests to confirm pass**

Run: `dotnet build XivBackup.slnx -c Release` and `dotnet run --project tests/XivBackup.Tests -c Release --no-build`. Expected: all pass (report/RESTORE fixtures still old format at this point).

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupFormat.cs src/XivBackup.Core/VerifiedZipWriter.cs tests/XivBackup.Tests/BackupFormatTests.cs tests/XivBackup.Tests/ArchiveFixtureTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "embed checksum manifest in verified backups"
```

---

### Task 2: Report, restore guide and fixture updates

**Files:**
- Modify: `src/XivBackup.Core/ReportRenderer.cs`
- Modify: `src/XivBackup.Core/RestoreGuide.md`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt`
- Modify: `tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md`
- Modify: `tests/XivBackup.Tests/RenderingTests.cs`

**Interfaces:**
- Consumes `BackupFormat.ChecksumsEntry`, `BackupFormat.ChecksumAlgorithm` from Task 1.
- Produces report lines `Checksum manifest: manifest/checksums.json (SHA-256)` and the updated final re-verify note; embedded restore guide gains `## 5. Verify a backup`.

- [ ] **Step 1: Add failing assertions**

In `RenderingTests.ReportFormattingIsCultureIndependent`, assert the rendered report contains `Checksum manifest: manifest/checksums.json (SHA-256)` and `Re-verify this backup against manifest/checksums.json`.

- [ ] **Step 2: Run tests to confirm failure**

Run: `dotnet run --project tests/XivBackup.Tests -c Release --no-build` (after building). Expected: FAIL for missing report lines and stale `ArchiveFixtureTests` report/RESTORE output.

- [ ] **Step 3: Update renderer and restore guide**

In `ReportRenderer.Render`:
- Insert `.AppendLine($"Checksum manifest: {BackupFormat.ChecksumsEntry} ({BackupFormat.ChecksumAlgorithm})")` immediately after the `Output archive:` line.
- Replace the final note with: `Note: Re-verify this backup against manifest/checksums.json. Post-write .zip payload verification results are recorded in the run log.`

In `RestoreGuide.md`, append:
```markdown
## 5. Verify a backup
Every new XivBackup archive includes `manifest/checksums.json`, which lists the length and SHA-256 of every other file in the ZIP (it does not list itself). Use the **Verify** action in XivBackup's **Recent backups** view to re-check the archive after copying, syncing or moving it, or compare each file against the manifest manually. Older backups without a manifest can be checked with the legacy ZIP CRC check, which is weaker than SHA-256 verification.
```
Mirror the updated restore guide into `Fixtures/Expected/RESTORE.md` and update `Fixtures/Expected/backup-report.txt` to match the new report (`Checksum manifest:` line appears after the filtered `Output archive:` position, i.e. after `XIVLauncher folder:`; final note updated). Do not change `mods.md`/`mods.json` fixtures.

- [ ] **Step 4: Run tests to confirm pass**

Run: build Release and full test runner. Expected: all pass, archive fixture matches updated outputs.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/ReportRenderer.cs src/XivBackup.Core/RestoreGuide.md tests/XivBackup.Tests/Fixtures/Expected/backup-report.txt tests/XivBackup.Tests/Fixtures/Expected/RESTORE.md tests/XivBackup.Tests/RenderingTests.cs
git commit -m "document checksum manifest in report and restore guide"
```

---

### Task 3: Existing-archive verifier and legacy CRC check

**Files:**
- Create: `src/XivBackup.Core/BackupVerifier.cs`
- Create: `tests/XivBackup.Tests/BackupVerifierTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public enum BackupVerificationOutcome { Verified, LegacyVerified, Failed }`
  - `public sealed record BackupVerificationResult(BackupVerificationOutcome Outcome, bool UsedChecksumManifest, int CheckedEntries, IReadOnlyList<string> Problems, string Summary)`
  - `public sealed class BackupVerifier { public async Task<BackupVerificationResult> VerifyAsync(string path, CancellationToken cancellationToken); }`
- Consumes `BackupFormat`/`ChecksumManifest`/`ZipHashing` from Task 1.

- [ ] **Step 1: Write failing verifier tests**

In `BackupVerifierTests.cs` (helper builds a valid archive via `VerifiedZipWriter`; helper rewrites zips with `ZipArchive` for tamper cases):
- `ValidArchiveVerifies`: valid archive → `Outcome == Verified`, `UsedChecksumManifest`, `CheckedEntries` equals non-checksums entry count, `Problems.Count == 0`, `Summary` contains `12`/`SHA-256` as applicable.
- `ManifestContentMismatchesFail`: rewrite archive changing a same-length payload (`SHA-256 mismatch: RESTORE.md`); omitting payload entry (`Missing ZIP entry: ...`); adding extra entry (`Unexpected ZIP entry: extra.txt`); changing entry to different length (`Length mismatch: ...`) → all `Failed`, `Problems` contain the expected prefix.
- `InvalidManifestFails`: manifest listing `manifest/checksums.json` (`must not list itself`), malformed JSON (`Invalid checksum manifest`), unsupported algorithm/schema → `Failed`.
- `UnreadableAndDuplicateArchivesFail`: random bytes file, nonexistent path → `Failed` with `Cannot open archive`; zip with duplicate entry names → `Failed` with `Duplicate ZIP entry`.
- `LegacyArchiveUsesCrcCheck`: manually written ZIP with no `manifest/checksums.json` → `LegacyVerified`, `UsedChecksumManifest == false`, `CheckedEntries == 1`, no problems; flip a byte in stored legacy payload or truncate file → `Failed`; zip with no entries → `Failed`.
- `VerificationHonorsCancellation`: pre-canceled token → `Assert.ThrowsAsync<OperationCanceledException>`.
Register all in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failure for missing `BackupVerifier`/result types.

- [ ] **Step 3: Implement `BackupVerifier`**

- Open with `ZipFile.OpenRead(path)`; return `Failed` with `Cannot open archive: {ex.Message}` for `IOException`/`InvalidDataException`/`UnauthorizedAccessException`/`NotSupportedException`; let `OperationCanceledException` propagate.
- Check duplicate `FullName` values ordinal first; return `Failed` with `Duplicate ZIP entry: {name}` for each duplicate.
- If no `manifest/checksums.json`: legacy mode. Reject zero entries (`Archive contains no entries.`). Stream every entry to end, count uncompressed bytes and compute CRC-32 with a private table-driven `0xEDB88320` implementation; compare count with `entry.Length` and CRC with `entry.Crc32`; collect `Length mismatch: name (expected X, got Y)` / `CRC mismatch: name` / `Cannot read ZIP entry name: ...`. Return `LegacyVerified` with `CheckedEntries = zip.Entries.Count` and `Summary = $"Legacy check passed: {count} entries readable (no SHA-256 manifest)."` when no problems, else `Failed`.
- With manifest: read/parse manifest; on parse failure return `Failed` with `Invalid checksum manifest: {error}`; if entries include `manifest/checksums.json` return `Failed` with `Checksum manifest must not list itself.`; compare expected vs actual entry names excluding the manifest entry, collecting `Missing ZIP entry: name` / `Unexpected ZIP entry: name`; for each common entry stream and hash via `ZipHashing.Sha256Async` while counting bytes; compare counted bytes with digest length and `entry.Length`, compare hash with digest hash (lower-case) → `Length mismatch: name (expected X, got Y)` / `SHA-256 mismatch: name` / `Cannot read ZIP entry name: ...`. `CheckedEntries = manifestEntries.Count`. Success: `Outcome = Verified`, `Summary = $"Backup verified: {count} entries match SHA-256."`; failure: `Outcome = Failed`, `Summary = $"Backup verification failed: {problems.Count} problem(s)."`, problems ordered entry traversal.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner; expected all pass.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupVerifier.cs tests/XivBackup.Tests/BackupVerifierTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add backup verification with legacy CRC fallback"
```

---

### Task 4: History filename matching and scanner

**Files:**
- Create: `src/XivBackup.Core/BackupHistory.cs`
- Create: `tests/XivBackup.Tests/HistoryTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public enum BackupReportStatus { Ok, Warnings, Failed, Unknown }`
  - `public enum BackupChecksumState { Sha256, Legacy, Unknown }`
  - `public sealed record BackupHistoryEntry(string Path, string FileName, DateTime Timestamp, long SizeBytes, BackupReportStatus Status, int WarningCount, int ErrorCount, BackupChecksumState Checksums, string Detail)`
  - `public static class BackupFileNames { public static bool IsBackupName(string fileName); public static bool TryParse(string fileName, out DateTime timestamp, out int collision); public static int CompareNewestFirst(string leftFileName, string rightFileName); }`
  - `public static class BackupHistoryScanner { public static Task<IReadOnlyList<BackupHistoryEntry>> ScanAsync(string? outputDir, CancellationToken token); }`
- Consumes `BackupFormat`, `ChecksumManifest`? scanner only needs entry constants; verifier not used here.

- [ ] **Step 1: Write failing history tests**

In `HistoryTests.cs`:
- `BackupFileNamesMatchPatternAndSortCollisions`: accepts `FFXIV-Backup-2026-12-29_091000.zip` (collision 0) and `..._091000-2.zip` (collision 2); rejects `FFXIV-Backup-x.zip`, `other.zip`, `FFXIV-Backup-2026-12-29_091000.zip.tmp`, nested path substring; `List.Sort(BackupFileNames.CompareNewestFirst)` orders newer timestamp first, then higher collision suffix first, then ordinal filename.
- `HistoryScanReadsReportsAndChecksumState`: temp output with:
  - new-format backup (via `VerifiedZipWriter`, report text with `Generated: 2026-12-29 09:10:00`, `Warnings (0):`, `Errors (0):`) → `Ok`, `Sha256`, timestamp from report, correct size;
  - legacy backup (manual zip with report `Generated: 2026-12-28 20:31:00`, `Warnings (2):`, `Errors (0):`, no checksums) → `Warnings`, `WarningCount 2`, `Legacy`, `Timestamp` from report;
  - new-format backup with `Errors (1):` → `Failed`, `ErrorCount 1`;
  - corrupt `FFXIV-Backup-2026-12-27_080000.zip` with random bytes → `Unknown` status and `Unknown` checksums, non-empty `Detail`;
  - legacy zip with no report → `Unknown`, `Legacy`, detail mentions missing report;
  - unrelated `other.zip` ignored.
  Assert sorted newest first and unrelated zip excluded.
- `HistoryScanMissingFolderIsEmptyAndCancellationThrows`: nonexistent output dir returns empty and is not created; blank/null returns empty; pre-canceled token throws `OperationCanceledException`.
Register tests in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failure for missing history types.

- [ ] **Step 3: Implement `BackupHistory.cs` history pieces**

- `BackupFileNames`: anchored regex `^FFXIV-Backup-(\d{4}-\d{2}-\d{2}_\d{6})(?:-([1-9]\d*))?\.zip$`, culture-invariant; `TryParse` parses timestamp with `DateTime.TryParseExact("yyyy-MM-dd_HHmmss", InvariantCulture)` and collision (`0` when absent, `int.TryParse`); invalid/impossible date or overflow returns false. `CompareNewestFirst` compares timestamp descending, collision descending, ordinal filename ascending (newer returns negative).
- `ScanAsync`: return empty for blank/nonexistent dir (do not create); enumerate top-level files whose name passes `IsBackupName`; for each get size (fallback 0 on `FileInfo` errors); open zip with `ZipFile.OpenRead`; on open failure produce `Unknown`/`Unknown` with detail `Unreadable archive: ...`. When opened: checksums = `Sha256` if any entry `FullName == BackupFormat.ChecksumsEntry`, else `Legacy`; find report entry; missing → `Unknown`/`Report missing`; read with `StreamReader.ReadToEndAsync(token)`; parse `Generated:` exact (`yyyy-MM-dd HH:mm:ss` invariant), `Warnings (N):`, `Errors (N):` lines; if both counts found → `Ok`/`Warnings`/`Failed`, else `Unknown`/`Unrecognized report format`; display timestamp = report generated if parseable else filename timestamp; per-file IO/InvalidData/Unauthorized/NotSupported errors → `Unknown` with non-empty detail (never abort scan); cancellation rethrows. Sort results by filename timestamp/collision using the same ordering and return.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupHistory.cs tests/XivBackup.Tests/HistoryTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add backup history scanner and report statuses"
```

---

### Task 5: Retention, config and automatic pruning

**Files:**
- Modify: `src/XivBackup.Core/BackupHistory.cs`
- Modify: `src/XivBackup.Core/BackupConfig.cs`
- Modify: `src/XivBackup.Core/ConfigStore.cs`
- Modify: `src/XivBackup.Core/BackupService.cs`
- Modify: `tests/XivBackup.Tests/HistoryTests.cs`
- Modify: `tests/XivBackup.Tests/ConfigTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `public sealed record BackupRetentionResult(IReadOnlyList<string> Deleted, IReadOnlyList<string> Failures);`
  - `public static class BackupRetention { public static IReadOnlyList<string> Plan(string? outputDir, int keepLast, IReadOnlyCollection<string>? protectedPaths = null); public static BackupRetentionResult Prune(string? outputDir, int keepLast, IReadOnlyCollection<string>? protectedPaths = null); }`
  - `BackupConfig.KeepLastBackups` (int, default 0); `BackupConfig.NormalizeKeepLastBackups(int value) => Math.Max(0, value)`.
- Consumes `BackupFileNames` and `BackupRetention` in `BackupService`.

- [ ] **Step 1: Write failing retention/config tests**

In `HistoryTests.cs`:
- `RetentionPlanKeepsNewestAndOrdersBySuffix`: temp dir with matching names across timestamps/collision plus `other.zip` and log; `Plan(dir, 2)` returns expired paths oldest first excluding unrelated; `Plan(dir, 0)` empty; keep >= count empty.
- `RetentionProtectsCurrentRunWithFutureDatedFile`: files `FFXIV-Backup-2099-01-01_000000.zip`, `FFXIV-Backup-2026-12-30_120000.zip` (protected), `FFXIV-Backup-2026-12-29_120000.zip`; `Plan(dir, 1, [protected])` returns only old file; `Prune` deletes old only and leaves protected+future.
- `RetentionPruneReportsDeleteFailure`: lock a candidate with `FileShare.None`, prune with another candidate; `Deleted` contains unlocked, `Failures` contains locked file path/text, locked file still exists.
- `BackupServicePrunesAfterSuccessAndLogs`: config keep 2; precreate two old matching backups and `unrelated.zip`; run `BackupService` with synthetic mods/dalamud (like `BackupTests.ServiceEndToEnd`); assert exactly two matching backups remain (new + newer old), unrelated remains, log file contains `Retention: removed old backup`, result `Status == "Success"`.
- `BackupServiceDoesNotPruneOnFailure`: keep 1, existing old backup, config with no usable data → `ExitCode == 2` and old file remains.
In `ConfigTests.cs`:
- `KeepLastBackupsDefaultsNormalizesAndRoundTrips`: fresh/legacy 0; negative normalizes to 0 on normalization/load/save; positive round-trips.
Register new methods in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failures for missing members.

- [ ] **Step 3: Implement retention/config/service**

- `BackupConfig`: add `KeepLastBackups` and `NormalizeKeepLastBackups`.
- `ConfigStore.Load`/`Save`: normalize `KeepLastBackups`.
- `BackupRetention`: `Plan` returns `[]` when `keepLast <= 0` or folder blank/missing; enumerate top-level files matching `BackupFileNames.IsBackupName`, sort newest-first with `CompareNewestFirst`, skip newest `keepLast`, normalize protected full paths case-insensitively (`StringComparer.OrdinalIgnoreCase`), exclude protected, reverse to oldest-first full paths. `Prune` calls `Plan` and deletes each, catching `IOException`/`UnauthorizedAccessException` into `Failures` as `"{path}: {ex.Message}"`; never throws for enumeration/deletion errors (blank/invalid folder → empty or failure result).
- `BackupService`: after writing the verified log line and before creating `BackupResult`, if `config.KeepLastBackups > 0` call `Prune(config.OutputDir, config.KeepLastBackups, [result.Path])`; log each deleted path at INFO `Retention: removed old backup: {path}`; call `Warn($"Retention: could not remove {failure}")` for failures. Failures flow into the existing warnings count/status; successful pruning does not change status.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.Core/BackupHistory.cs src/XivBackup.Core/BackupConfig.cs src/XivBackup.Core/ConfigStore.cs src/XivBackup.Core/BackupService.cs tests/XivBackup.Tests/HistoryTests.cs tests/XivBackup.Tests/ConfigTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add opt-in backup retention with protected current run"
```

---

### Task 6: History-mode layout budget

**Files:**
- Modify: `src/XivBackup.App/UiLayout.cs`
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces `public static LayoutHeights CalculateHistoryHeights(int clientHeight, bool noticeVisible, bool historyExpanded, double dpiScale)` (existing `CalculateHeights` unchanged; `LayoutHeights.LogBodyHeight` carries history body height).

- [ ] **Step 1: Write failing layout test**

Add `HistoryLayoutUsesSlackAboveWorkspaceMinimum` in `AppPresentationTests`:
```csharp
var h1 = UiLayout.CalculateHistoryHeights(760, false, true, 1.0);
Assert.Equal(324, h1.WorkspaceRowHeight); Assert.Equal(252, h1.LogBodyHeight);
var h2 = UiLayout.CalculateHistoryHeights(760, true, true, 1.0);
Assert.Equal(324, h2.WorkspaceRowHeight); Assert.Equal(192, h2.LogBodyHeight);
var h3 = UiLayout.CalculateHistoryHeights(681, true, true, 1.0);
Assert.Equal(324, h3.WorkspaceRowHeight); Assert.Equal(113, h3.LogBodyHeight);
var h4 = UiLayout.CalculateHistoryHeights(1408, false, true, 1.0);
Assert.Equal(576, h4.WorkspaceRowHeight); Assert.Equal(320, h4.LogBodyHeight);
var collapsed = UiLayout.CalculateHistoryHeights(760, false, false, 1.0);
Assert.Equal(576, collapsed.WorkspaceRowHeight); Assert.Equal(0, collapsed.LogBodyHeight);
var scaled = UiLayout.CalculateHistoryHeights(1140, false, true, 1.5);
Assert.Equal(486, scaled.WorkspaceRowHeight); Assert.Equal(378, scaled.LogBodyHeight);
```
Register test in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failure for missing method.

- [ ] **Step 3: Implement `CalculateHistoryHeights`**

Use the existing scaled constants: `budget = Math.Max(0, clientHeight - Scaled(184 + (noticeVisible ? 60 : 0), dpiScale))`; `maxRow = Scaled(WorkspaceMaximumHeight + WorkspaceMarginHeight, dpiScale)`; if not expanded return `(Math.Min(budget, maxRow), 0)`; `available = clientHeight - Scaled(196 + (noticeVisible ? 60 : 0), dpiScale) - Scaled(WorkspaceMinimumHeight, dpiScale)`; `body = Math.Clamp(available, Scaled(LogBodyMinHeight, dpiScale), Scaled(LogBodyTallMaxHeight, dpiScale))`; `workspace = Math.Min(Math.Max(0, budget - body), maxRow)`; return `(workspace, body)`.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner; existing `CalculateHeights` tests still pass.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.App/UiLayout.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add history-mode lower panel height budget"
```

---

### Task 7: Themed history list control and row formatting

**Files:**
- Create: `src/XivBackup.App/BackupHistoryList.cs`
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `internal sealed record BackupHistoryListRow(BackupHistoryEntry Entry, BackupVerificationResult? Verification)`
  - `internal sealed class BackupHistoryList : Control` with: `event EventHandler? SelectionChanged; void ApplyPalette(ThemePalette palette); void SetRows(IReadOnlyList<BackupHistoryListRow> rows, string emptyText); BackupHistoryListRow? SelectedRow { get; } int SelectedIndex { get; set; } string? SelectedPath { get; } bool SelectPath(string? path);` and static `FormatDate`, `FormatSize`, `ReportText`, `ChecksText`, `VerifyText`, `AccessibleSummary`.
- Consumes `BackupHistoryEntry`, `BackupReportStatus`, `BackupChecksumState`, `BackupVerificationResult`, `UiDrawing`, `ThemePalette`.

- [ ] **Step 1: Write failing formatting/selection/contrast tests**

In `AppPresentationTests`:
- `HistoryListFormatsRowsAndAccessibleSummary`: `FormatDate(new DateTime(2026,12,30,14,2,0)) == "2026-12-30 14:02"`; `FormatSize(512) == "512 B"`, `FormatSize(1536) == "1.5 KB"`, `FormatSize(19_293_798) == "18.4 MB"`; `ReportText` maps Ok/Warnings(2)/Failed/Unknown to `OK`/`Warnings (2)`/`Failed`/`Unknown`; `ChecksText` maps Sha256/Legacy/Unknown to `SHA-256`/`Legacy`/`Unknown`; `VerifyText` maps null/Verified/LegacyVerified/Failed to `—`/`Verified`/`Legacy OK`/`Failed`; `AccessibleSummary` contains filename, date, size, report, checks and verify text.
- `HistoryListSelectionAndEmptyState`: construct `BackupHistoryList`, set palette Light, `SetRows` with 3 synthetic rows and empty text; `AccessibleRole == AccessibleRole.List`, first row selected, setting `SelectedIndex = 2` raises `SelectionChanged` and updates `SelectedPath`/`AccessibleDescription`; `SelectPath` existing path returns true, missing returns false; `SetRows([], "...")` leaves `SelectedRow == null`, `SelectedIndex == -1`; empty text painting path doesn't throw.
- `HistoryRowPaletteMeetsContrast`: for Light/Dark check `Ink`, `Muted`, `SuccessText`, `WarningText`, `FailedText` on `Hover` and `SuccessText`/`WarningText`/`FailedText` on `Surface` ≥ 4.5:1 (add to existing contrast helper style).
Register tests.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failure for missing control/types.

- [ ] **Step 3: Implement `BackupHistoryList`**

- `FormatSize` uses invariant `0.0` for KB/MB (`<1024` → `"{bytes} B"`, `<1_048_576` → KB, else MB).
- Control: `SetStyle(UserPaint | AllPaintingInWmPaint | OptimizedDoubleBuffer | Selectable, true)`, `TabStop = true`, `AccessibleRole = AccessibleRole.List`, default `SelectedIndex = -1`.
- Painter: fill palette `Surface`; header row with `Muted` text columns `Date`, `Size`, `Report`, `Checks`, `Verify`; rows with hairline `Border` separators; selected row `Hover` fill + `Accent` left marker; status colors (`SuccessText`/`WarningText`/`FailedText`/`Muted`); verify colors (success for Verified/LegacyVerified, `FailedText` for Failed, `Muted` for `—`); ellipsis columns; focus inset `Accent` outline; empty text centered `Muted`; thin right scrollbar thumb (similar to `LogScrollBar` metrics) when overflowing. All geometry via `UiDrawing.Scale(this, ...)`; row height from `Font.Height` + scaled padding; `ItemHeight` recomputed on `OnFontChanged`/paint.
- Input: mouse click selects row; mouse wheel and Up/Down/Home/End/PageUp/PageDown move selection/scroll; `SelectedIndex` setter clamps, scrolls into view, updates `AccessibleDescription = AccessibleSummary(row)` or emptyText, raises `SelectionChanged`; `SelectPath` matches `Entry.Path` with `StringComparer.OrdinalIgnoreCase`; `SetRows` resets `TopIndex` to 0, selects index 0 if non-empty else -1, updates accessible description, raises `SelectionChanged` when changed, invalidates.
- `ApplyPalette` stores palette and invalidates.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.App/BackupHistoryList.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add themed backup history list control"
```

---

### Task 8: MainForm Recent backups mode, scanning, layout and retention preference

**Files:**
- Create: `src/XivBackup.App/HistoryOperationSlot.cs`
- Create: `src/XivBackup.App/MainForm.History.cs`
- Modify: `src/XivBackup.App/MainForm.cs`
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Produces in App:
  - `internal sealed class HistoryOperationSlot : IDisposable` with `(int Epoch, CancellationTokenSource Source) Begin()`, `bool IsCurrent(int epoch)`, `void Complete(int epoch)`, `void Cancel()`, `bool IsActive`, `Dispose()` (cancel invalidates prior epoch; source disposal owned by caller).
  - `MainForm` internal: `int KeepLastBackups`, `void SetKeepLastBackups(int value)`, `void CommitRetentionInput()`, `void ShowRecentBackups()`, `void ShowActivityLog()`, `bool RecentBackupsMode`.
  - MainForm fields for UI tests: `activityHeading`, `recentBackupsToggle`, `refreshBackups`, `historyLayout`, `logLayout`, `backupList`, `verifyBackup`, `openReport`, `revealBackup`, `deleteBackup`, `cleanUpBackups`, `keepLastBackups`.
- Consumes `UiLayout.CalculateHistoryHeights`, `BackupHistoryList`, `BackupHistoryScanner`, `BackupRetention`, `BackupConfig.KeepLastBackups`.

- [ ] **Step 1: Write failing presentation tests**

In `AppPresentationTests`:
- `HistoryOperationSlotCancelsAndSupersedes`: begin op1 → `IsCurrent(1)`; begin op2 → source1 token canceled, `IsCurrent(1)` false, `IsCurrent(2)` true; `Cancel()` cancels source2 and makes `IsCurrent(2)` false; dispose sources in test.
- `HistoryModeSwitchesHeaderControlsAndLayout`: temp dir with empty output; create form, set `ClientSize = new Size(1080,760)`, invoke `UpdateResponsiveLayout`, assert defaults (Activity heading, openLog visible, historyLayout hidden, root row2 432, row4 188). Call `form.ShowRecentBackups()` (no handle created, so no scan starts): assert heading `"Recent backups"`, `recentBackupsToggle.Text == "Activity log"`, `refreshBackups.Visible`, `openLog.Visible == false`, `activityToggle.Text == "Hide"`, `historyLayout.Visible`, `logLayout.Visible == false`, `backupList.Visible`, root row2 324, row4 44+252; toggle accessible names contain `recent backups`/`Hide recent backups`. Call `form.ShowActivityLog()`: assert Activity heading/buttons/log visible, history hidden, layout returns to 432/188. Call `form.Dispose()`.
- `RetentionPreferenceSavesOnlyKeepLastBackups`: saved config with `ModsDir = @"D:\SavedMods"`, `Theme = "System"`; load; form; edit `mods.Text = @"D:\UnsavedTyping"`; `form.SetKeepLastBackups(5)`: config keep 5, `keepLastBackups.Text == "5"`, saved config keep 5/Theme System/ModsDir saved; `ReadConfig` keep 5. Use reflection to set `keepLastBackups.Text = "abc"` and call `CommitRetentionInput()` → reverts to `"5"`; set `"-2"` → reverts to `"5"`; set `"7"` + commit → config/saved 7; set `"-3"` via `SetKeepLastBackups(-3)` → normalized 0.
Register tests in `Program.cs`.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failures for missing methods/fields.

- [ ] **Step 3: Implement mode UI and scanning**

- `HistoryOperationSlot`: epoch-based cancel/complete as above; source is created in `Begin`, caller disposes source in `finally`, `Complete(epoch)` clears current when epoch matches; `Cancel()` increments epoch, cancels and clears current (does not dispose caller-owned source); `Dispose` calls `Cancel`.
- MainForm constructor/controls: promote `activityHeading` and `logLayout` to fields; header grid `Grid(6,1)` columns `140, Percent 100, 92, 92, 128, 68`, add `activityHeading` col0, `activityHint` col1, `openLog` col2, `refreshBackups` col3 (Visible=false), `recentBackupsToggle` col4, `activityToggle` col5; add ToolTips (`Open recent backups`/`Back to activity log` accessible names), bind `recentBackupsToggle`/`refreshBackups` to `UiFontRole.BodyStrong`. In `MainForm.History.cs` `InitializeHistoryPanel(TableLayoutPanel body)` build `historyLayout = Grid(1,2)` row styles 32 absolute/percent, `Tag="surface"`, toolbar row with left buttons `verifyBackup`/`openReport`/`revealBackup`/`deleteBackup`, right labels `Keep last` + `FieldFrame(keepLastBackups, "Keep last backups, 0 keeps all")` (width ~56) + `backups (0 = all)` + `cleanUpBackups`, and `backupList` row1; add `historyLayout` to `body` at (0,1) initially `Visible=false`; bind fonts (buttons BodyStrong, labels Caption, backupList Body, keepLast textbox via FieldFrame Path); wire click handlers to Task 9 methods (create stub methods in this task if needed for compile), `backupList.SelectionChanged += (_,_) => UpdateHistoryActions()`, `keepLastBackups.KeyDown` Enter → `CommitRetentionInput()`, `keepLastBackups.Leave` → `CommitRetentionInput()`, `output.Leave` refresh when history+handle, `recentBackupsToggle.Click` toggles mode, `refreshBackups.Click` refresh. Initialize `config.KeepLastBackups = BackupConfig.NormalizeKeepLastBackups(config.KeepLastBackups)`, `keepLastBackups.Text = config.KeepLastBackups.ToString(InvariantCulture)`.
- `MainForm.cs` changes: add `KeepLastBackups = config.KeepLastBackups` to `ReadConfig`; call `backupList.ApplyPalette(palette)` in `ApplyTheme`; `Dispose` cancels/disposes history slot; `output.Leave` hook as above; in constructor call `InitializeHistoryPanel(activityBody)`.
- Mode/scan behavior: `ShowRecentBackups()` sets `recentBackupsMode = true`, `SetActivityExpanded(true)`, `UpdateLowerPanelPresentation()`, and if `IsHandleCreated` starts `_ = RefreshHistoryAsync()`; `ShowActivityLog()` cancels history op, sets mode false, updates presentation/layout (expansion unchanged). `SetActivityExpanded` respects mode for hint visibility/toggle accessible name (`Show`/`Hide activity log` vs `Show`/`Hide recent backups`). `UpdateLowerPanelPresentation` updates heading text, hint/action visibility (`openLog` activity vs `refreshBackups` history), mode button text (`Recent backups` vs `Activity log`) and accessible names (`Open recent backups` vs `Back to activity log`), log/history body visibility, then `UpdateActivityHint`, `UpdateHistoryActions`, `UpdateResponsiveLayout`. `UpdateActivityHint`: activity existing text; history uses `historyHintText`. `UpdateResponsiveLayout` chooses `UiLayout.CalculateHistoryHeights` when `recentBackupsMode`, otherwise `CalculateHeights`.
- Scan: `RefreshHistoryAsync()` cancels/ends prior slot op, begins new slot op, sets hint `Scanning backups...`, updates list empty text `Scanning backups...`, clears actions; calls `await Task.Run(() => BackupHistoryScanner.ScanAsync(outputDir, token), token)`; on current/completed result computes hint (`No backups found.` for empty, `1 backup`/`N backups`, `Choose an output folder.` for blank output), prunes verification cache (keep entries whose normalized path/length/last-write ticks match still cached), builds `BackupHistoryListRow` rows with cached verification, sets rows preserving prior selected path else first, updates hint/actions; catches cancellation quietly, catches `IOException`/`UnauthorizedAccessException`/`ArgumentException` → empty list/hint `Cannot read output folder.`; always dispose source/complete slot only if current; ignore results when disposed or not current. `historyHintText` initial `""`, `RefreshHistoryAsync` not called without handle in tests.
- Retention input: `CommitRetentionInput()` parses trimmed text with `int.TryParse(NumberStyles.None, InvariantCulture)` requiring value >= 0; valid → `SetKeepLastBackups(value)`; invalid → revert text to current config value. `SetKeepLastBackups(int value)` normalizes via `BackupConfig.NormalizeKeepLastBackups`, sets `config.KeepLastBackups`, updates textbox (guard reentrancy), and saves only `KeepLastBackups` via `ConfigStore.Load(dataDir)` → set → `Save`, catching `IOException`/`UnauthorizedAccessException` logging `[WARN] Cannot save retention: ...`. `UpdateHistoryActions()` sets selection-action enabled states and cleanup eligibility using `BackupRetention.Plan(output.Text.Trim(), config.KeepLastBackups)` when not busy; in this task verification/busy state methods can be placeholders solid enough for Task 9.
- Create stub action methods `VerifySelectedBackupAsync`, `OpenSelectedReportAsync`, `RevealSelectedBackup`, `DeleteSelectedBackup`, `CleanUpNowAsync` in `MainForm.History.cs` (Task 9 fills them) so UI compiles and buttons exist disabled appropriately.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner; existing activity/layout/zoom/theme tests must still pass.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.App/HistoryOperationSlot.cs src/XivBackup.App/MainForm.History.cs src/XivBackup.App/MainForm.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "add Recent backups lower-panel mode and history scanning"
```

---

### Task 9: History actions, verification status and backup interaction

**Files:**
- Modify: `src/XivBackup.App/MainForm.History.cs`
- Modify: `src/XivBackup.App/MainForm.cs`
- Modify: `tests/XivBackup.Tests/AppPresentationTests.cs`
- Modify: `tests/XivBackup.Tests/Program.cs`

**Interfaces:**
- Consumes Task 7 list, Task 3 `BackupVerifier`, Task 5 `BackupRetention`, Task 8 slot/UI.
- Produces `internal static string ExtractReportToTemp(string zipPath)` in `MainForm.History.cs` (reads `manifest/backup-report.txt`, writes UTF-8 to `%TEMP%\XivBackup\reports\<zip stem>-backup-report.txt`, creates dir, throws `InvalidDataException` when report missing/unreadable/ZIP unreadable).

- [ ] **Step 1: Write failing report-extraction test**

In `AppPresentationTests`:
```csharp
public static async Task ExtractReportToTempWritesReportText()
{
    using var temp = new TempDirectory();
    var zipPath = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-29_091000.zip");
    await new VerifiedZipWriter().WriteAsync(zipPath, [new("RESTORE.md", Content: [1], Required: true)],
        _ => "Report body", default);
    var reportPath = MainForm.ExtractReportToTemp(zipPath);
    Assert.True(File.Exists(reportPath) && File.ReadAllText(reportPath) == "Report body");
    var bad = Path.Combine(temp.Path, "FFXIV-Backup-2026-12-28_091000.zip");
    File.WriteAllText(bad, "not a zip");
    bool threw = false;
    try { MainForm.ExtractReportToTemp(bad); } catch (InvalidDataException) { threw = true; }
    Assert.True(threw);
}
```
Register test.

- [ ] **Step 2: Run tests to confirm failure**

Build Release; expected compile failure for missing `ExtractReportToTemp` (or failing assertion if stub exists).

- [ ] **Step 3: Implement actions and concurrency rules**

- `ExtractReportToTemp`: open `ZipFile.OpenRead`, find `manifest/backup-report.txt`, read text, write to `Path.Combine(Path.GetTempPath(), "XivBackup", "reports", Path.GetFileNameWithoutExtension(zipPath) + "-backup-report.txt")` using `File.WriteAllText` (overwrite); wrap expected zip/report errors into `InvalidDataException` with message; leave unexpected IO errors for caller.
- `UpdateHistoryActions()`: enable state:
  - `selected = backupList.SelectedRow is not null`;
  - `blocked = active is not null || updateWork is not null && installFlow?` Use `active is not null` for destructive/verify; `busy = historySlot.IsActive` includes scan/verify/cleanup; `canModify = selected && active is null && !busy`;
  - `verifyBackup`/`deleteBackup` = `canModify`; `openReport`/`revealBackup` = `selected && !busy` (allowed during active backup); `cleanUpBackups` = `active is null && !busy && valid committed keep > 0 && BackupRetention.Plan(output.Text.Trim(), keep).Count > 0` (catch IO -> false).
- Verify selected: capture row/path and fingerprint (`FileInfo` length + `LastWriteTimeUtc.Ticks`, null if unavailable); begin exclusive history op (replaces/cancels prior scan) → `busy` true; `UpdateHistoryActions`; `SetStatus("Running", $"Verifying {fileName}...")`; run `new BackupVerifier().VerifyAsync(path, token)` on background task; ignore completion if slot/epoch stale, canceled or disposed; on result store cache `(length, ticks, result)` when fingerprint captured, rebuild rows preserving selection, update status: `Verified`/`LegacyVerified` → `SetStatus("Success", result.Summary)`; `Failed` → `SetStatus("Failed", result.Summary)` and `MessageBox.Show(this, string.Join(Environment.NewLine, result.Problems), "Backup verification failed", OK, Warning)`; catch `OperationCanceledException` quietly; catch other exceptions → `SetStatus("Failed", ex.Message)` + warning box; finally dispose source/complete/clear busy if current, update actions.
- Verification cache: `Dictionary<string, CachedVerification>(StringComparer.OrdinalIgnoreCase)` where record holds `long Length, long LastWriteTimeUtcTicks, BackupVerificationResult Result`; `PruneVerificationCache(entries)` drops entries not present or whose current FileInfo length/mtime ticks differ; when building rows attach cached result. On full rescan, reuse existing cache and prune; on verify result update cache.
- Open report: selected path; `await Task.Run(() => ExtractReportToTemp(path))`; call existing `OpenPath(tempPath)`; on `InvalidDataException`/IO/Unauthorized show warning MessageBox and status `Failed`? (use warning message; status `Failed` with message or leave status unchanged? Set `SetStatus("Failed", ex.Message)`). If file missing refresh.
- Reveal: if `File.Exists(path)` run `explorer.exe /select,<path>` (same pattern as Open Output), catch `Win32Exception`/`IOException`/`InvalidOperationException` → warning; else refresh and message.
- Delete: confirm `Delete {fileName}? This cannot be undone.` (`YesNo`, Warning, title `Delete backup`); delete file via `File.Delete`; on success `SetStatus("Success", $"Deleted {fileName}.")` and `_ = RefreshHistoryAsync()`; on `IOException`/`UnauthorizedAccessException` show warning, `SetStatus("Failed", ...)`, keep row/refresh? Do not remove row; refresh will keep file; set status; if file already missing, refresh.
- Clean up now: read committed keep + output folder; if invalid/0 return; begin history op busy; compute `Plan` on background; if 0 clear/refresh; show confirmation `Delete {plan.Count} old backup{(plan.Count == 1 ? "" : "s")}, keeping the newest {keep}?` (`YesNo`, Warning, `Clean up backups`); if No clear busy/actions; run `Prune` on background; if current: failures → `SetStatus("Warnings", $"Removed {deleted} old backup(s); {failures} could not be removed.")` + MessageBox list, else `SetStatus("Success", $"Removed {deleted} old backup(s).")`; close op then `_ = RefreshHistoryAsync()`. Disable all actions while op active.
- RunBackup integration: at start after guard/read config/before activity expansion call `historySlot.Cancel(); if (recentBackupsMode) ShowActivityLog(); SetActivityExpanded(true);` Ensure `ShowActivityLog` cancels too without issue; update history actions when active starts/finishes: after assigning `active` call `RefreshUpdateActions(); UpdateHistoryActions();`; in finally after `active = null` and `RefreshUpdateActions()` call `UpdateHistoryActions(); if (recentBackupsMode && IsHandleCreated) _ = RefreshHistoryAsync();`. Starting backup cancels verify/scan; canceled verification's continuation must not touch status/rows (epoch check). Switching modes/Refresh cancels via slot and updates actions.
- `ShowRecentBackups`/`ShowActivityLog` cancel active op first as specified; `Dispose` calls `historySlot.Dispose()`; all async callbacks check `IsDisposed || Disposing || !slot.IsCurrent(epoch)` before UI/status writes; dispose owned CTS in `finally`.

- [ ] **Step 4: Run tests to confirm pass**

Build Release and run full test runner.

- [ ] **Step 5: Commit**

```bash
git add src/XivBackup.App/MainForm.History.cs src/XivBackup.App/MainForm.cs tests/XivBackup.Tests/AppPresentationTests.cs tests/XivBackup.Tests/Program.cs
git commit -m "wire verify, report, reveal, delete and cleanup actions"
```

---

### Task 10: UI smoke scenario, docs, screenshots and final verification

**Files:**
- Modify: `tests/XivBackup.UiSmoke/Program.cs`
- Modify: `README.md`, `docs/user-guide.md`, `docs/development.md`, `docs/ui-smoke-checklist.md`
- Modify: `docs/images/workspace-light.png`, `docs/images/workspace-dark.png` (if visuals changed)

**Interfaces:**
- Consumes `MainForm.ShowRecentBackups()` and Core classes; `history` scenario opens the workspace with synthetic backups in Recent backups mode.
- Produces documented user/development behavior and manual smoke checklist; refreshed screenshots.

- [ ] **Step 1: Add the `history` UI smoke scenario**

In `tests/XivBackup.UiSmoke/Program.cs`:
- Add `history` to accepted scenarios and chooser items (`newer, current, missing, offline, slow, failed-launch, backup, minimum, system-dark, zoom, history`).
- For `history`, create synthetic files in `config.OutputDir`:
  - `FFXIV-Backup-2026-12-29_091000.zip` via `VerifiedZipWriter` with report `Generated: 2026-12-29 09:10:00`/`Warnings (0):`/`Errors (0):`;
  - `FFXIV-Backup-2026-12-28_203100.zip` via `VerifiedZipWriter` with `Warnings (2):`;
  - `FFXIV-Backup-2026-12-27_080000.zip` legacy manual ZIP without checksums (report with `Warnings (1):`);
  - `FFXIV-Backup-2026-12-26_070000.zip` with random bytes (Unknown/Unknown);
  - `unrelated.zip` and `notes.txt` that must not be listed.
  All under temp dir; no live folders.
- Attach `form.Shown += (_, _) => form.ShowRecentBackups();` for the `history` scenario; keep other scenarios unchanged.

- [ ] **Step 2: Update docs**

- `README.md`: add bullets about Recent backups/Verify/Open report/Reveal/Delete/retention and checksum manifest + legacy check; mention `manifest/checksums.json` in archive description.
- `docs/user-guide.md`: update Reading the result (checksum manifest, Verify backup, legacy CRC limitation), add **Recent backups** section (actions, verification results, retention 0 = keep all, auto-prune after successful backups, Clean up now confirmation, temporary report extraction), update restore/verify step.
- `docs/development.md`: add notes for `BackupFormat`/`BackupVerifier`/`BackupHistory`/`BackupRetention`, history layout budget, UI smoke `history` scenario in the scenario list; mention generated fixtures.
- `docs/ui-smoke-checklist.md`: add `## Recent backups` unchecked checklist covering both themes/minimum/zoom, list statuses/unknown, verify new+legacy+failure, open report, reveal, delete, retention persistence (only `KeepLastBackups`, unsaved edits kept, `Theme: System`), Clean up now, backup-start cancels verification/switches to Activity, refresh/mode switch cancels stale operations, empty/unreadable output folder, keyboard/focus/accessible names/contrast.

- [ ] **Step 3: Verify everything**

Run:
```powershell
dotnet build XivBackup.slnx -c Release
dotnet run --project tests/XivBackup.Tests -c Release --no-build
dotnet run --project tests/XivBackup.UiSmoke -- history
```
Expected: build succeeds, all tests pass, smoke workspace opens in Recent backups mode with synthetic rows; interactively check minimum size, 150% zoom, both themes, verification (new/legacy/corrupt), open report, delete/cleanup confirmation, retention persistence, and starting a backup while verifying. Capture light/dark workspace screenshots showing the header and lower panel and replace `docs/images/workspace-light.png`/`workspace-dark.png`; inspect them before committing.

- [ ] **Step 4: Commit**

```bash
git add tests/XivBackup.UiSmoke/Program.cs README.md docs/user-guide.md docs/development.md docs/ui-smoke-checklist.md docs/images/workspace-light.png docs/images/workspace-dark.png
git commit -m "document and smoke test backup history and verification"
```
