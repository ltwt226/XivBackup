using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace XivBackup.Core;

public enum BackupVerificationOutcome { Verified, LegacyVerified, Failed }

public sealed record BackupVerificationResult(BackupVerificationOutcome Outcome, bool UsedChecksumManifest,
    int CheckedEntries, IReadOnlyList<string> Problems, string Summary, bool Encrypted = false,
    bool PasswordRejected = false);

public sealed class BackupVerifier
{
    static uint[]? crcTable;

    public Task<BackupVerificationResult> VerifyAsync(string path, CancellationToken cancellationToken) =>
        VerifyAsync(path, null, cancellationToken);

    public async Task<BackupVerificationResult> VerifyAsync(string path, string? password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BackupArchive? archive = null;
        try
        {
            archive = await BackupArchiveReader.OpenAsync(path, password, cancellationToken);
            return await VerifyOpenArchiveAsync(archive, cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (BackupPasswordRequiredException ex)
        {
            return Failed([ex.Message], false, 0, encrypted: true, passwordRejected: true);
        }
        catch (BackupPasswordException ex)
        {
            return Failed([ex.Message], false, 0, encrypted: true, passwordRejected: true);
        }
        catch (BackupEncryptedDataException ex)
        {
            return Failed([ex.Message], false, 0, encrypted: true, passwordRejected: false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            string message = ex.Message.StartsWith("Cannot open archive: ", StringComparison.Ordinal)
                ? ex.Message
                : $"Cannot open archive: {ex.Message}";
            return Failed([message], false, 0);
        }
        finally
        {
            archive?.Dispose();
        }
    }

    public async Task<BackupVerificationResult> VerifyOpenArchiveAsync(BackupArchive archive, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var zip = archive.Zip;
            var duplicates = zip.Entries.GroupBy(e => e.FullName, StringComparer.Ordinal)
                .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (duplicates.Count > 0)
                return Failed(duplicates.Select(name => $"Duplicate ZIP entry: {name}").ToList(), false, 0,
                    encrypted: archive.IsEncrypted);
            var manifestEntry = zip.Entries.FirstOrDefault(e => e.FullName == BackupFormat.ChecksumsEntry);
            var result = manifestEntry is null
                ? await VerifyLegacyAsync(zip, token)
                : await VerifyManifestAsync(zip, manifestEntry, token);
            return WithEncryption(result, archive.IsEncrypted);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return Failed([$"Cannot open archive: {ex.Message}"], false, 0, encrypted: archive.IsEncrypted);
        }
    }

    static BackupVerificationResult WithEncryption(BackupVerificationResult result, bool encrypted)
    {
        if (!encrypted) return result;
        string summary = result.Summary;
        if (result.Outcome is BackupVerificationOutcome.Verified or BackupVerificationOutcome.LegacyVerified)
        {
            if (summary.Length > 0) summary = "Encrypted " + char.ToLowerInvariant(summary[0]) + summary[1..];
        }
        return result with { Encrypted = true, Summary = summary };
    }

    static async Task<BackupVerificationResult> VerifyLegacyAsync(ZipArchive zip, CancellationToken token)
    {
        int count = zip.Entries.Count;
        if (count == 0) return Failed(["Archive contains no entries."], false, 0);
        var problems = new List<string>();
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await using var stream = entry.Open();
                var buffer = new byte[65536];
                long length = 0;
                uint crc = 0xFFFFFFFFu;
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), token)) != 0)
                {
                    length += read;
                    crc = UpdateCrc(crc, buffer.AsSpan(0, read));
                }
                uint actual = crc ^ 0xFFFFFFFFu;
                if (length != entry.Length)
                    problems.Add($"Length mismatch: {entry.FullName} (expected {entry.Length}, got {length})");
                if (actual != entry.Crc32)
                    problems.Add($"CRC mismatch: {entry.FullName}");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                problems.Add($"Cannot read ZIP entry {entry.FullName}: {ex.Message}");
            }
        }
        return problems.Count == 0
            ? new(BackupVerificationOutcome.LegacyVerified, false, count, problems,
                $"Legacy check passed: {count} entries readable (no SHA-256 manifest).")
            : Failed(problems, false, count);
    }

    static async Task<BackupVerificationResult> VerifyManifestAsync(ZipArchive zip, ZipArchiveEntry manifestEntry, CancellationToken token)
    {
        string json;
        try
        {
            await using var stream = manifestEntry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            json = await reader.ReadToEndAsync(token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
        {
            return Failed([$"Cannot read ZIP entry {BackupFormat.ChecksumsEntry}: {ex.Message}"], true, 0);
        }
        if (!ChecksumManifest.TryParse(json, out var manifestEntries, out string error))
            return Failed([$"Invalid checksum manifest: {error}"], true, 0);
        if (manifestEntries.Count == 0)
            return Failed(["Archive contains no entries."], true, 0);
        if (manifestEntries.Any(e => e.Name == BackupFormat.ChecksumsEntry))
            return Failed(["Checksum manifest must not list itself."], true, manifestEntries.Count);
        var actual = zip.Entries.Where(e => e.FullName != BackupFormat.ChecksumsEntry)
            .ToDictionary(e => e.FullName, StringComparer.Ordinal);
        var expectedNames = manifestEntries.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var digest in manifestEntries)
        {
            token.ThrowIfCancellationRequested();
            if (!actual.TryGetValue(digest.Name, out var entry))
            {
                problems.Add($"Missing ZIP entry: {digest.Name}");
                continue;
            }
            try
            {
                await using var stream = entry.Open();
                var (length, sha256) = await ZipHashing.Sha256AndLengthAsync(stream, token);
                if (length != digest.Length)
                    problems.Add($"Length mismatch: {digest.Name} (expected {digest.Length}, got {length})");
                if (sha256 != digest.Sha256)
                    problems.Add($"SHA-256 mismatch: {digest.Name}");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                problems.Add($"Cannot read ZIP entry {digest.Name}: {ex.Message}");
            }
        }
        foreach (var name in actual.Keys.Where(name => !expectedNames.Contains(name)).OrderBy(name => name, StringComparer.Ordinal))
            problems.Add($"Unexpected ZIP entry: {name}");
        int checkedEntries = manifestEntries.Count;
        return problems.Count == 0
            ? new(BackupVerificationOutcome.Verified, true, checkedEntries, problems,
                $"Backup verified: {checkedEntries} entries match SHA-256.")
            : Failed(problems, true, checkedEntries);
    }

    static BackupVerificationResult Failed(IReadOnlyList<string> problems, bool usedChecksumManifest, int checkedEntries,
        bool encrypted = false, bool passwordRejected = false) =>
        new(BackupVerificationOutcome.Failed, usedChecksumManifest, checkedEntries, problems,
            $"Backup verification failed: {problems.Count} problem(s).", encrypted, passwordRejected);

    static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        var table = crcTable ??= CreateCrcTable();
        foreach (byte value in data) crc = table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            table[i] = value;
        }
        return table;
    }
}
