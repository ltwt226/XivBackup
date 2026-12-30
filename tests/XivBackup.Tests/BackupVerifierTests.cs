using System.IO.Compression;
using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class BackupVerifierTests
{
    static async Task<string> CreateValid(string directory, string name = "backup.zip")
    {
        var path = Path.Combine(directory, name);
        await new VerifiedZipWriter().WriteAsync(path, [
            new("RESTORE.md", Content: Encoding.UTF8.GetBytes("restore"), Required: true),
            new("data/a.txt", Content: [1, 2, 3], Required: true)
        ], _ => "report", default);
        return path;
    }

    static void Rewrite(string source, string destination, Action<Dictionary<string, byte[]>> mutate)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var zip = ZipFile.OpenRead(source))
        {
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                entries[entry.FullName] = memory.ToArray();
            }
        }
        mutate(entries);
        using var output = ZipFile.Open(destination, ZipArchiveMode.Create);
        foreach (var (name, bytes) in entries)
        {
            var entry = output.CreateEntry(name);
            using var stream = entry.Open();
            stream.Write(bytes);
        }
    }

    public static async Task ValidArchiveVerifies()
    {
        using var temp = new TempDirectory();
        var path = await CreateValid(temp.Path);
        var result = await new BackupVerifier().VerifyAsync(path, default);
        Assert.Equal(BackupVerificationOutcome.Verified, result.Outcome);
        Assert.True(result.UsedChecksumManifest);
        Assert.Equal(3, result.CheckedEntries);
        Assert.Equal(0, result.Problems.Count);
        Assert.True(result.Summary.Contains("SHA-256"));
    }

    public static async Task ManifestContentMismatchesFail()
    {
        using var temp = new TempDirectory();
        var source = await CreateValid(temp.Path);
        var cases = new (string Name, Action<Dictionary<string, byte[]>> Mutate, string Problem)[]
        {
            ("hash.zip", entries => entries["RESTORE.md"] = Encoding.UTF8.GetBytes("restorX"), "SHA-256 mismatch: RESTORE.md"),
            ("missing.zip", entries => entries.Remove("RESTORE.md"), "Missing ZIP entry: RESTORE.md"),
            ("extra.zip", entries => entries["extra.txt"] = [1], "Unexpected ZIP entry: extra.txt"),
            ("length.zip", entries => entries["data/a.txt"] = [1, 2, 3, 4], "Length mismatch: data/a.txt (expected 3, got 4)")
        };
        foreach (var (name, mutate, problem) in cases)
        {
            var path = Path.Combine(temp.Path, name);
            Rewrite(source, path, mutate);
            var result = await new BackupVerifier().VerifyAsync(path, default);
            Assert.Equal(BackupVerificationOutcome.Failed, result.Outcome);
            if (!result.Problems.Any(p => p.Contains(problem, StringComparison.Ordinal)))
                throw new Exception($"{name} expected {problem}, got {string.Join("; ", result.Problems)}");
        }
    }

    public static async Task InvalidManifestFails()
    {
        using var temp = new TempDirectory();
        var source = await CreateValid(temp.Path);
        var selfPath = Path.Combine(temp.Path, "self.zip");
        Rewrite(source, selfPath, entries =>
        {
            Assert.True(ChecksumManifest.TryParse(Encoding.UTF8.GetString(entries[BackupFormat.ChecksumsEntry]), out var parsed, out _));
            var extended = parsed.Append(new EntryDigest(BackupFormat.ChecksumsEntry, 0, new string('a', 64))).ToArray();
            entries[BackupFormat.ChecksumsEntry] = Encoding.UTF8.GetBytes(ChecksumManifest.Render(extended));
        });
        var self = await new BackupVerifier().VerifyAsync(selfPath, default);
        Assert.Equal(BackupVerificationOutcome.Failed, self.Outcome);
        Assert.True(self.Problems.Any(p => p.Contains("must not list itself", StringComparison.Ordinal)));

        var malformedPath = Path.Combine(temp.Path, "malformed.zip");
        Rewrite(source, malformedPath, entries => entries[BackupFormat.ChecksumsEntry] = Encoding.UTF8.GetBytes("{"));
        var malformed = await new BackupVerifier().VerifyAsync(malformedPath, default);
        Assert.Equal(BackupVerificationOutcome.Failed, malformed.Outcome);
        Assert.True(malformed.Problems.Any(p => p.Contains("Invalid checksum manifest", StringComparison.Ordinal)));

        string hashA = new('a', 64);
        string duplicateJson = $"{{\"schemaVersion\":1,\"algorithm\":\"SHA-256\",\"entries\":[" +
            $"{{\"name\":\"x\",\"length\":1,\"sha256\":\"{hashA}\"}}," +
            $"{{\"name\":\"x\",\"length\":2,\"sha256\":\"{new string('b', 64)}\"}}]}}";
        string badHashJson = """{"schemaVersion":1,"algorithm":"SHA-256","entries":[{"name":"x","length":1,"sha256":"abc"}]}""";
        foreach (var json in new[]
        {
            """{"schemaVersion":1,"algorithm":"MD5","entries":[]}""",
            """{"schemaVersion":2,"algorithm":"SHA-256","entries":[]}""",
            duplicateJson,
            badHashJson
        })
        {
            var path = Path.Combine(temp.Path, "unsupported-" + Guid.NewGuid().ToString("N") + ".zip");
            Rewrite(source, path, entries => entries[BackupFormat.ChecksumsEntry] = Encoding.UTF8.GetBytes(json));
            var result = await new BackupVerifier().VerifyAsync(path, default);
            Assert.Equal(BackupVerificationOutcome.Failed, result.Outcome);
            Assert.True(result.Problems.Any(p => p.Contains("Invalid checksum manifest", StringComparison.Ordinal)));
        }
    }

    public static async Task UnreadableAndDuplicateArchivesFail()
    {
        using var temp = new TempDirectory();
        var random = Path.Combine(temp.Path, "random.zip");
        File.WriteAllText(random, "not a zip");
        var unreadable = await new BackupVerifier().VerifyAsync(random, default);
        Assert.Equal(BackupVerificationOutcome.Failed, unreadable.Outcome);
        Assert.True(unreadable.Problems.Any(p => p.Contains("Cannot open archive", StringComparison.Ordinal)));
        var missing = await new BackupVerifier().VerifyAsync(Path.Combine(temp.Path, "missing.zip"), default);
        Assert.Equal(BackupVerificationOutcome.Failed, missing.Outcome);
        Assert.True(missing.Problems.Any(p => p.Contains("Cannot open archive", StringComparison.Ordinal)));

        var duplicate = Path.Combine(temp.Path, "duplicate.zip");
        using (var zip = ZipFile.Open(duplicate, ZipArchiveMode.Create))
        {
            foreach (var text in new[] { "one", "two" })
            {
                var entry = zip.CreateEntry("a.txt");
                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        var duplicateResult = await new BackupVerifier().VerifyAsync(duplicate, default);
        Assert.Equal(BackupVerificationOutcome.Failed, duplicateResult.Outcome);
        Assert.True(duplicateResult.Problems.Any(p => p.Contains("Duplicate ZIP entry: a.txt", StringComparison.Ordinal)));
    }

    public static async Task LegacyArchiveUsesCrcCheck()
    {
        using var temp = new TempDirectory();
        var legacy = Path.Combine(temp.Path, "legacy.zip");
        using (var zip = ZipFile.Open(legacy, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("only.txt", CompressionLevel.NoCompression);
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes("hello"));
        }
        var result = await new BackupVerifier().VerifyAsync(legacy, default);
        Assert.Equal(BackupVerificationOutcome.LegacyVerified, result.Outcome);
        Assert.True(!result.UsedChecksumManifest);
        Assert.Equal(1, result.CheckedEntries);
        Assert.Equal(0, result.Problems.Count);
        Assert.True(result.Summary.Contains("Legacy check passed"));

        var corrupted = Path.Combine(temp.Path, "corrupted.zip");
        var bytes = File.ReadAllBytes(legacy);
        int offset = -1;
        for (int i = 0; i <= bytes.Length - 5; i++)
        {
            if (bytes[i] == (byte)'h' && bytes[i + 1] == (byte)'e' && bytes[i + 2] == (byte)'l' &&
                bytes[i + 3] == (byte)'l' && bytes[i + 4] == (byte)'o')
            {
                offset = i;
                break;
            }
        }
        Assert.True(offset >= 0);
        bytes[offset] = (byte)'x';
        File.WriteAllBytes(corrupted, bytes);
        var corruptResult = await new BackupVerifier().VerifyAsync(corrupted, default);
        Assert.Equal(BackupVerificationOutcome.Failed, corruptResult.Outcome);
        Assert.True(corruptResult.Problems.Count > 0);

        var truncated = Path.Combine(temp.Path, "truncated.zip");
        File.WriteAllBytes(truncated, bytes[..10]);
        var truncatedResult = await new BackupVerifier().VerifyAsync(truncated, default);
        Assert.Equal(BackupVerificationOutcome.Failed, truncatedResult.Outcome);

        var empty = Path.Combine(temp.Path, "empty.zip");
        using (ZipFile.Open(empty, ZipArchiveMode.Create)) { }
        var emptyResult = await new BackupVerifier().VerifyAsync(empty, default);
        Assert.Equal(BackupVerificationOutcome.Failed, emptyResult.Outcome);
        Assert.True(emptyResult.Problems.Any(p => p.Contains("Archive contains no entries", StringComparison.Ordinal)));
    }

    public static async Task VerificationHonorsCancellation()
    {
        using var temp = new TempDirectory();
        var path = await CreateValid(temp.Path);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => new BackupVerifier().VerifyAsync(path, cancel.Token));
    }
}
