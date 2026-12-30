using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class EncryptionTests
{
    const string Password = "correct horse battery";

    static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T ex) { return ex; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T ex) { return ex; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)(i * 31 + 7);
        return bytes;
    }

    static string HeaderJson(
        int iterations = 1000,
        string? salt = null,
        string? nonce = null,
        string? check = null,
        string format = "XivBackup-Encrypted",
        int schema = 1,
        string cipher = "AES-256-GCM",
        string kdf = "PBKDF2-HMAC-SHA256",
        int chunkSize = 65536)
    {
        static string B64(int length, byte fill) => Convert.ToBase64String(Enumerable.Repeat(fill, length).Select(v => v).ToArray());
        salt ??= B64(16, 1);
        nonce ??= B64(4, 2);
        check ??= B64(32, 3);
        return $$"""
        {
          "format": "{{format}}",
          "schemaVersion": {{schema}},
          "cipher": "{{cipher}}",
          "kdf": "{{kdf}}",
          "iterations": {{iterations}},
          "salt": "{{salt}}",
          "noncePrefix": "{{nonce}}",
          "chunkSize": {{chunkSize}},
          "passwordCheck": "{{check}}"
        }
        """;
    }

    static async Task<byte[]> Encrypt(BackupEncryptionWriterContext writer, byte[] plain)
    {
        using var input = new MemoryStream(plain);
        using var output = new MemoryStream();
        await writer.EncryptAsync(input, output, default);
        return output.ToArray();
    }

    static async Task<byte[]> Decrypt(BackupEncryptionReaderContext reader, byte[] cipher)
    {
        using var input = new MemoryStream(cipher);
        using var output = new MemoryStream();
        await reader.DecryptAsync(input, output, default);
        return output.ToArray();
    }

    public static Task HeaderRendersParsesAndRejectsInvalid()
    {
        using var writer = new BackupEncryptionWriterContext(Password, iterations: 1000);
        Assert.True(BackupEncryptionHeaderCodec.TryParse(writer.HeaderJson, out var parsed, out string error));
        Assert.Equal("", error);
        Assert.Equal("XivBackup-Encrypted", parsed!.Format);
        Assert.Equal(1, parsed.SchemaVersion);
        Assert.Equal("AES-256-GCM", parsed.Cipher);
        Assert.Equal("PBKDF2-HMAC-SHA256", parsed.Kdf);
        Assert.Equal(1000, parsed.Iterations);
        Assert.Equal(16, parsed.Salt.Length);
        Assert.Equal(4, parsed.NoncePrefix.Length);
        Assert.Equal(65536, parsed.ChunkSize);
        Assert.Equal(32, parsed.PasswordCheck.Length);
        Assert.True(BackupEncryptionHeaderCodec.TryParse(BackupEncryptionHeaderCodec.Render(parsed), out var rerendered, out _));
        Assert.True(parsed.Salt.SequenceEqual(rerendered!.Salt) && parsed.PasswordCheck.SequenceEqual(rerendered.PasswordCheck));

        string[] invalid =
        [
            "{",
            "[]",
            HeaderJson(format: "Other"),
            HeaderJson(schema: 2),
            HeaderJson(cipher: "AES-128-GCM"),
            HeaderJson(kdf: "PBKDF2-HMAC-SHA1"),
            HeaderJson(iterations: 0),
            HeaderJson(iterations: 10_000_001),
            HeaderJson(chunkSize: 32768),
            HeaderJson(salt: Convert.ToBase64String(new byte[15])),
            HeaderJson(nonce: Convert.ToBase64String(new byte[3])),
            HeaderJson(check: Convert.ToBase64String(new byte[31])),
            HeaderJson(salt: " " + Convert.ToBase64String(new byte[16])),
            HeaderJson().Replace("\"chunkSize\": 65536,", "\"chunkSize\": 65536, \"extra\": 1,"),
            HeaderJson().Replace("\"noncePrefix\":", "\"salt\": \"AAAAAAAAAAAAAAAAAAAAAA==\", \"noncePrefix\":")
        ];
        foreach (string json in invalid)
        {
            Assert.True(!BackupEncryptionHeaderCodec.TryParse(json, out _, out _));
            var ex = Throws<BackupEncryptedDataException>(() => BackupEncryptionHeaderCodec.Parse(json));
            Assert.True(ex.Message.StartsWith("Unsupported or invalid encrypted backup header: ", StringComparison.Ordinal));
        }
        return Task.CompletedTask;
    }

    public static Task PasswordPolicyAndSecret()
    {
        _ = new BackupEncryption("12345678");
        _ = new BackupEncryption(new string('a', 1024));
        Assert.True(Throws<ArgumentException>(() => new BackupEncryption("1234567")).Message.Contains("Use at least 8 characters."));
        Assert.True(Throws<ArgumentException>(() => new BackupEncryption(new string('a', 1025))).Message.Contains("Use at most 1024 characters."));
        Assert.True(Throws<ArgumentException>(() => new BackupEncryption("")).Message.Contains("Enter a password."));
        Assert.True(Throws<ArgumentException>(() => new BackupEncryption(null!)).Message.Contains("Enter a password."));
        Assert.Equal("BackupEncryption", new BackupEncryption("12345678").ToString());

        Assert.True(!BackupPasswordPolicy.TryValidateNewPassword("", "", out string error));
        Assert.Equal("Enter a password.", error);
        Assert.True(!BackupPasswordPolicy.TryValidateNewPassword("short", "short", out error));
        Assert.Equal("Use at least 8 characters.", error);
        Assert.True(!BackupPasswordPolicy.TryValidateNewPassword(new string('a', 1025), new string('a', 1025), out error));
        Assert.Equal("Use at most 1024 characters.", error);
        Assert.True(!BackupPasswordPolicy.TryValidateNewPassword("password1", "password2", out error));
        Assert.Equal("Passwords do not match.", error);
        Assert.True(BackupPasswordPolicy.TryValidateNewPassword("password1", "password1", out error));
        Assert.Equal("", error);
        Assert.True(!BackupPasswordPolicy.TryValidatePromptPassword("", out error));
        Assert.Equal("Enter the password.", error);
        Assert.True(BackupPasswordPolicy.TryValidatePromptPassword("x", out error));

        using var writer = new BackupEncryptionWriterContext("super-secret-value-42", iterations: 1000);
        Assert.True(!writer.HeaderJson.Contains("super-secret-value-42", StringComparison.Ordinal));
        Assert.True(!writer.ToString()!.Contains("super-secret-value-42", StringComparison.Ordinal));
        return Task.CompletedTask;
    }

    public static async Task PayloadRoundTripsAtChunkBoundaries()
    {
        foreach (int length in new[] { 0, 1, 65535, 65536, 65537, 131072, 131075 })
        {
            byte[] plain = Pattern(length);
            using var writer = new BackupEncryptionWriterContext(Password, iterations: 1000);
            byte[] cipher = await Encrypt(writer, plain);
            int chunks = length == 0 ? 1 : (length + 65535) / 65536 + (length % 65536 == 0 ? 1 : 0);
            Assert.Equal(length + chunks * 20, cipher.Length);
            var header = BackupEncryptionHeaderCodec.Parse(writer.HeaderJson);
            using var reader = new BackupEncryptionReaderContext(header, Password);
            Assert.True((await Decrypt(reader, cipher)).SequenceEqual(plain));
        }
    }

    public static async Task PasswordCheckDistinguishesWrongPasswordFromTampering()
    {
        byte[] plain = Pattern(70_000);
        using var writer = new BackupEncryptionWriterContext(Password, iterations: 1000);
        byte[] cipher = await Encrypt(writer, plain);
        var header = BackupEncryptionHeaderCodec.Parse(writer.HeaderJson);

        var wrong = Throws<BackupPasswordException>(() => new BackupEncryptionReaderContext(header, "wrong password"));
        Assert.Equal("Incorrect password, or the encrypted header is damaged.", wrong.Message);
        var changedSalt = header with { Salt = header.Salt.Select((b, i) => i == 0 ? (byte)(b ^ 1) : b).ToArray() };
        Assert.True(Throws<BackupPasswordException>(() => new BackupEncryptionReaderContext(changedSalt, Password)).Message.StartsWith("Incorrect password"));

        using var reader = new BackupEncryptionReaderContext(header, Password);
        async Task<string> CorruptMessage(Func<byte[], byte[]> mutate)
        {
            byte[] bad = mutate(cipher.ToArray());
            using var output = new MemoryStream();
            var ex = await ThrowsAsync<BackupEncryptedDataException>(() => reader.DecryptAsync(new MemoryStream(bad), output, default));
            return ex.Message;
        }
        const string corrupt = "The encrypted backup payload is corrupted or has been tampered with.";
        Assert.Equal(corrupt, await CorruptMessage(b => { b[^1] ^= 1; return b; }));
        Assert.Equal(corrupt, await CorruptMessage(b => { b[4] ^= 1; return b; }));
        Assert.Equal(corrupt, await CorruptMessage(b => b[..^1]));
        byte[] appended = cipher.Concat(new byte[] { 0 }).ToArray();
        using (var output = new MemoryStream())
            Assert.Equal(corrupt, (await ThrowsAsync<BackupEncryptedDataException>(() => reader.DecryptAsync(new MemoryStream(appended), output, default))).Message);
        Assert.Equal(corrupt, await CorruptMessage(b => { b[0] = 0; b[1] = 0; b[2] = 1; b[3] = 1; return b; }));
        Assert.Equal(corrupt, await CorruptMessage(b => { b[0] = 0xFF; return b; }));
        byte[] truncated = cipher[..^20];
        using (var output = new MemoryStream())
            Assert.Equal(corrupt, (await ThrowsAsync<BackupEncryptedDataException>(() => reader.DecryptAsync(new MemoryStream(truncated), output, default))).Message);

        // A tampered single chunk must not release unauthenticated plaintext.
        byte[] small = await Encrypt(writer, Encoding.UTF8.GetBytes("unauthenticated-secret"));
        small[4] ^= 1;
        using var rejected = new MemoryStream();
        await Assert.ThrowsAsync<BackupEncryptedDataException>(() => reader.DecryptAsync(new MemoryStream(small), rejected, default));
        Assert.Equal(0L, rejected.Length);
    }

    public static async Task UnicodeAndCaseSensitivePasswords()
    {
        byte[] plain = Pattern(100);
        const string unicode = "pässwörd-猫-123";
        using var writer = new BackupEncryptionWriterContext(unicode, iterations: 1000);
        byte[] cipher = await Encrypt(writer, plain);
        var header = BackupEncryptionHeaderCodec.Parse(writer.HeaderJson);
        using (var reader = new BackupEncryptionReaderContext(header, unicode))
            Assert.True((await Decrypt(reader, cipher)).SequenceEqual(plain));
        Assert.True(Throws<BackupPasswordException>(() => new BackupEncryptionReaderContext(header, "Pässwörd-猫-123")).Message.Length > 0);
    }

    static byte[] BuildInnerZip(Action<Dictionary<string, byte[]>>? mutate = null)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["RESTORE.md"] = Encoding.UTF8.GetBytes("restore"),
            ["data/a.txt"] = [1, 2, 3],
            ["manifest/backup-report.txt"] = Encoding.UTF8.GetBytes("report")
        };
        mutate?.Invoke(entries);
        var digests = entries.Select(pair => new EntryDigest(pair.Key, pair.Value.LongLength,
            Convert.ToHexStringLower(SHA256.HashData(pair.Value)))).ToArray();
        if (!entries.ContainsKey(BackupFormat.ChecksumsEntry))
            entries[BackupFormat.ChecksumsEntry] = Encoding.UTF8.GetBytes(ChecksumManifest.Render(digests));
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }
        return memory.ToArray();
    }

    static async Task<List<(string Name, byte[] Content)>> EncryptedParts(byte[] inner, string password, int iterations = 1000)
    {
        using var context = new BackupEncryptionWriterContext(password, iterations);
        using var cipher = new MemoryStream();
        await context.EncryptAsync(new MemoryStream(inner), cipher, default);
        return
        [
            (BackupFormat.RestoreEntry, Encoding.UTF8.GetBytes("restore")),
            (BackupFormat.EncryptionHeaderEntry, Encoding.UTF8.GetBytes(context.HeaderJson)),
            (BackupFormat.EncryptedPayloadEntry, cipher.ToArray())
        ];
    }

    static string WriteZip(string directory, string name, IEnumerable<(string Name, byte[] Content)> entries)
    {
        string path = Path.Combine(directory, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryName, bytes) in entries)
        {
            var entry = zip.CreateEntry(entryName,
                entryName == BackupFormat.EncryptedPayloadEntry ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            using var stream = entry.Open();
            stream.Write(bytes);
        }
        return path;
    }

    static async Task<string> WriteEncrypted(string directory, string name, string password = Password,
        byte[]? inner = null, Action<List<(string Name, byte[] Content)>>? mutate = null)
    {
        var parts = await EncryptedParts(inner ?? BuildInnerZip(), password);
        mutate?.Invoke(parts);
        return WriteZip(directory, name, parts);
    }

    static void WritePlain(string directory, string name)
    {
        string path = Path.Combine(directory, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = zip.CreateEntry("RESTORE.md");
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes("plain"));
    }

    public static async Task ReaderOpensEncryptedAndUnencryptedArchives()
    {
        using var temp = new TempDirectory();
        WritePlain(temp.Path, "plain.zip");
        using (var plain = await BackupArchiveReader.OpenAsync(Path.Combine(temp.Path, "plain.zip"), null, default))
        {
            Assert.True(!plain.IsEncrypted);
            Assert.Equal("RESTORE.md", string.Join("|", plain.EntryNames));
            using var reader = new StreamReader(plain.OpenEntry("RESTORE.md"));
            Assert.Equal("plain", await reader.ReadToEndAsync());
            Assert.True(plain.InnerZipPath is null);
        }

        string encryptedPath = await WriteEncrypted(temp.Path, "encrypted.zip");
        var missing = await ThrowsAsync<BackupPasswordRequiredException>(() => BackupArchiveReader.OpenAsync(encryptedPath, null, default));
        Assert.Equal("This backup is encrypted. Enter its password to continue.", missing.Message);
        var wrong = await ThrowsAsync<BackupPasswordException>(() => BackupArchiveReader.OpenAsync(encryptedPath, "wrong password", default));
        Assert.Equal("Incorrect password, or the encrypted header is damaged.", wrong.Message);

        string? temporaryPath;
        using (var opened = await BackupArchiveReader.OpenAsync(encryptedPath, Password, default))
        {
            Assert.True(opened.IsEncrypted);
            Assert.True(opened.EntryNames.Contains("data/a.txt") && opened.EntryNames.Contains(BackupFormat.ChecksumsEntry));
            using var stream = opened.OpenEntry("data/a.txt");
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            Assert.Equal("1,2,3", string.Join(",", memory.ToArray()));
            temporaryPath = opened.TemporaryPath;
            Assert.True(temporaryPath is not null && File.Exists(temporaryPath));
        }
        Assert.True(temporaryPath is not null && !File.Exists(temporaryPath));
    }

    public static async Task WrapperValidationRunsBeforePassword()
    {
        using var temp = new TempDirectory();
        int index = 0;
        async Task Check(string name, Action<List<(string Name, byte[] Content)>> mutate, string prefix)
        {
            string path = await WriteEncrypted(temp.Path, $"{index++}-{name}.zip", mutate: mutate);
            using (var outer = ZipFile.OpenRead(path))
            {
                var inspection = BackupArchiveReader.Inspect(outer);
                Assert.Equal(BackupArchiveKind.InvalidEncrypted, inspection.Kind);
                Assert.True(inspection.Error!.StartsWith(prefix, StringComparison.Ordinal));
            }
            var ex = await ThrowsAsync<BackupEncryptedDataException>(() => BackupArchiveReader.OpenAsync(path, null, default));
            Assert.True(ex.Message.StartsWith(prefix, StringComparison.Ordinal));
            var exWithPassword = await ThrowsAsync<BackupEncryptedDataException>(() => BackupArchiveReader.OpenAsync(path, "wrong password", default));
            Assert.True(exWithPassword.Message.StartsWith(prefix, StringComparison.Ordinal));
        }
        const string wrapper = "Invalid encrypted backup wrapper: ";
        const string header = "Unsupported or invalid encrypted backup header: ";
        await Check("missing-header", parts => parts.RemoveAll(p => p.Name == BackupFormat.EncryptionHeaderEntry), wrapper);
        await Check("missing-payload", parts => parts.RemoveAll(p => p.Name == BackupFormat.EncryptedPayloadEntry), wrapper);
        await Check("missing-restore", parts => parts.RemoveAll(p => p.Name == BackupFormat.RestoreEntry), wrapper);
        await Check("extra", parts => parts.Add(("extra.txt", [1])), wrapper);
        await Check("duplicate", parts => parts.Add((BackupFormat.RestoreEntry, [1])), wrapper);
        await Check("empty-payload", parts => parts[parts.FindIndex(p => p.Name == BackupFormat.EncryptedPayloadEntry)] = (BackupFormat.EncryptedPayloadEntry, []), wrapper);
        await Check("malformed-header", parts => parts[parts.FindIndex(p => p.Name == BackupFormat.EncryptionHeaderEntry)] =
            (BackupFormat.EncryptionHeaderEntry, Encoding.UTF8.GetBytes("{")), header);
        await Check("unsupported-header", parts => parts[parts.FindIndex(p => p.Name == BackupFormat.EncryptionHeaderEntry)] =
            (BackupFormat.EncryptionHeaderEntry, Encoding.UTF8.GetBytes(HeaderJson(cipher: "AES-128-GCM"))), header);

        string plainPath = Path.Combine(temp.Path, "plain.zip");
        WritePlain(temp.Path, "plain.zip");
        using (var plain = ZipFile.OpenRead(plainPath))
            Assert.Equal(BackupArchiveKind.Unencrypted, BackupArchiveReader.Inspect(plain).Kind);
    }

    public static async Task VerifierClassifiesEncryptedOutcomes()
    {
        using var temp = new TempDirectory();
        string valid = await WriteEncrypted(temp.Path, "valid.zip");
        var verified = await new BackupVerifier().VerifyAsync(valid, Password, default);
        Assert.Equal(BackupVerificationOutcome.Verified, verified.Outcome);
        Assert.True(verified.UsedChecksumManifest);
        Assert.Equal(3, verified.CheckedEntries);
        Assert.Equal(0, verified.Problems.Count);
        Assert.True(verified.Encrypted && !verified.PasswordRejected);
        Assert.Equal("Encrypted backup verified: 3 entries match SHA-256.", verified.Summary);

        var missing = await new BackupVerifier().VerifyAsync(valid, default);
        Assert.Equal(BackupVerificationOutcome.Failed, missing.Outcome);
        Assert.True(missing.Encrypted && missing.PasswordRejected);
        Assert.True(missing.Problems.Contains("This backup is encrypted. Enter its password to continue."));

        var wrong = await new BackupVerifier().VerifyAsync(valid, "wrong password", default);
        Assert.Equal(BackupVerificationOutcome.Failed, wrong.Outcome);
        Assert.True(wrong.Encrypted && wrong.PasswordRejected);
        Assert.True(wrong.Problems.Contains("Incorrect password, or the encrypted header is damaged."));

        string invalidHeader = await WriteEncrypted(temp.Path, "bad-header.zip", mutate: parts =>
            parts[parts.FindIndex(p => p.Name == BackupFormat.EncryptionHeaderEntry)] =
                (BackupFormat.EncryptionHeaderEntry, Encoding.UTF8.GetBytes("{")));
        var invalid = await new BackupVerifier().VerifyAsync(invalidHeader, null, default);
        Assert.Equal(BackupVerificationOutcome.Failed, invalid.Outcome);
        Assert.True(invalid.Encrypted && !invalid.PasswordRejected);
        Assert.True(invalid.Problems.Any(p => p.StartsWith("Unsupported or invalid encrypted backup header: ", StringComparison.Ordinal)));

        string invalidWrapper = await WriteEncrypted(temp.Path, "bad-wrapper.zip", mutate: parts =>
            parts.RemoveAll(p => p.Name == BackupFormat.EncryptionHeaderEntry));
        var wrapperResult = await new BackupVerifier().VerifyAsync(invalidWrapper, null, default);
        Assert.Equal(BackupVerificationOutcome.Failed, wrapperResult.Outcome);
        Assert.True(wrapperResult.Encrypted && !wrapperResult.PasswordRejected);
        Assert.True(wrapperResult.Problems.Any(p => p.StartsWith("Invalid encrypted backup wrapper: ", StringComparison.Ordinal)));

        string corrupt = await WriteEncrypted(temp.Path, "corrupt.zip", mutate: parts =>
        {
            int index = parts.FindIndex(p => p.Name == BackupFormat.EncryptedPayloadEntry);
            var bytes = parts[index].Content.ToArray();
            bytes[^1] ^= 1;
            parts[index] = (BackupFormat.EncryptedPayloadEntry, bytes);
        });
        var corruptResult = await new BackupVerifier().VerifyAsync(corrupt, Password, default);
        Assert.Equal(BackupVerificationOutcome.Failed, corruptResult.Outcome);
        Assert.True(corruptResult.Encrypted && !corruptResult.PasswordRejected);
        Assert.True(corruptResult.Problems.Contains("The encrypted backup payload is corrupted or has been tampered with."));

        string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        var badDigests = new EntryDigest[]
        {
            new("RESTORE.md", 7, Hash(Encoding.UTF8.GetBytes("restore"))),
            new("data/a.txt", 3, new string('a', 64)),
            new("manifest/backup-report.txt", 6, Hash(Encoding.UTF8.GetBytes("report")))
        };
        byte[] badInner = BuildInnerZip(entries =>
            entries[BackupFormat.ChecksumsEntry] = Encoding.UTF8.GetBytes(ChecksumManifest.Render(badDigests)));
        string badChecksum = await WriteEncrypted(temp.Path, "bad-checksum.zip", inner: badInner);
        var badChecksumResult = await new BackupVerifier().VerifyAsync(badChecksum, Password, default);
        Assert.Equal(BackupVerificationOutcome.Failed, badChecksumResult.Outcome);
        Assert.True(badChecksumResult.Encrypted && !badChecksumResult.PasswordRejected);
        Assert.True(badChecksumResult.Problems.Any(p => p.Contains("SHA-256 mismatch: data/a.txt", StringComparison.Ordinal)));
    }

    public static async Task DecryptToFileVerifiesAndCleansUp()
    {
        using var temp = new TempDirectory();
        string source = await WriteEncrypted(temp.Path, "source.zip");
        string destination = Path.Combine(temp.Path, "decrypted.zip");
        await BackupArchiveReader.DecryptToFileAsync(source, Password, destination, default);
        Assert.True(File.Exists(destination));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());
        Assert.Equal(BackupVerificationOutcome.Verified, (await new BackupVerifier().VerifyAsync(destination, default)).Outcome);

        File.WriteAllText(destination, "keep me");
        await ThrowsAsync<BackupPasswordException>(() => BackupArchiveReader.DecryptToFileAsync(source, "wrong password", destination, default));
        Assert.Equal("keep me", File.ReadAllText(destination));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());

        string corrupt = await WriteEncrypted(temp.Path, "corrupt-decrypt.zip", mutate: parts =>
        {
            int index = parts.FindIndex(p => p.Name == BackupFormat.EncryptedPayloadEntry);
            var bytes = parts[index].Content.ToArray();
            bytes[^1] ^= 1;
            parts[index] = (BackupFormat.EncryptedPayloadEntry, bytes);
        });
        var corruptEx = await ThrowsAsync<BackupEncryptedDataException>(() =>
            BackupArchiveReader.DecryptToFileAsync(corrupt, Password, destination, default));
        Assert.Equal("The encrypted backup payload is corrupted or has been tampered with.", corruptEx.Message);
        Assert.Equal("keep me", File.ReadAllText(destination));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());

        var same = await ThrowsAsync<ArgumentException>(() =>
            BackupArchiveReader.DecryptToFileAsync(source, Password, source, default));
        Assert.True(same.Message.Contains("different destination", StringComparison.OrdinalIgnoreCase));

        WritePlain(temp.Path, "plain.zip");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BackupArchiveReader.DecryptToFileAsync(Path.Combine(temp.Path, "plain.zip"), Password, destination, default));

        string cancelDestination = Path.Combine(temp.Path, "canceled.zip");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            BackupArchiveReader.DecryptToFileAsync(source, Password, cancelDestination, cancel.Token));
        Assert.True(!File.Exists(cancelDestination));
    }

    static string ReadText(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    public static async Task WriterEncryptedArchiveLayoutAndRoundTrip()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "out.zip");
        var writer = new VerifiedZipWriter { EncryptionIterationsOverride = 1000 };
        var result = await writer.WriteAsync(path, [
            new("manifest/mods.md", Content: Encoding.UTF8.GetBytes("mods"), Required: true),
            new("secret/sentinel.txt", Content: Encoding.UTF8.GetBytes("TOP-SECRET-SENTINEL-123"), Required: true)
        ], summary => ReportRenderer.Render(new BackupReport(new DateTime(2026, 1, 2, 3, 4, 5), "mods", "launcher",
                summary.OutputFileName, 1, 0, 0, 0, false, null, [], [], 1.0, summary.Encrypted)) +
            $"report encrypted={summary.Encrypted} file={summary.OutputFileName}", default,
            new BackupEncryption(Password));
        Assert.Equal(path, result.Path);
        Assert.True(result.Summary.Encrypted);
        Assert.Equal("manifest/mods.md|secret/sentinel.txt", string.Join("|", result.Summary.EntryNames.OrderBy(n => n, StringComparer.Ordinal)));

        using (var outer = ZipFile.OpenRead(path))
        {
            Assert.Equal("RESTORE.md|manifest/encryption.json|payload.enc",
                string.Join("|", outer.Entries.Select(e => e.FullName)));
            var payload = outer.GetEntry("payload.enc")!;
            Assert.Equal(payload.Length, payload.CompressedLength);
            string restore = ReadText(outer, "RESTORE.md");
            Assert.True(restore.Contains("This backup is encrypted", StringComparison.Ordinal));
            Assert.True(restore.Contains("## 1. Guided restore (Penumbra and Dalamud)", StringComparison.Ordinal));
            Assert.True(restore.Contains("## 6. Verify a backup", StringComparison.Ordinal));
            string header = ReadText(outer, "manifest/encryption.json");
            Assert.True(BackupEncryptionHeaderCodec.TryParse(header, out var parsed, out _));
            Assert.Equal(1000, parsed!.Iterations);
        }
        byte[] outerBytes = File.ReadAllBytes(path);
        Assert.Equal(-1, outerBytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes("TOP-SECRET-SENTINEL-123")));
        Assert.Equal(-1, outerBytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes("secret/sentinel.txt")));

        using (var archive = await BackupArchiveReader.OpenAsync(path, Password, default))
        {
            Assert.True(archive.IsEncrypted);
            string report = ReadText(archive.Zip, BackupFormat.ReportEntry);
            Assert.True(report.Contains("Encryption: AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)"));
            Assert.True(report.Contains("report encrypted=True file=out.zip"));
            using var sentinel = new StreamReader(archive.OpenEntry("secret/sentinel.txt"));
            Assert.Equal("TOP-SECRET-SENTINEL-123", await sentinel.ReadToEndAsync());
            Assert.True(ChecksumManifest.TryParse(ReadText(archive.Zip, BackupFormat.ChecksumsEntry), out var digests, out _));
            Assert.True(digests.Any(d => d.Name == "secret/sentinel.txt") && digests.Any(d => d.Name == BackupFormat.ReportEntry));
            Assert.True(!digests.Any(d => d.Name == BackupFormat.ChecksumsEntry));
        }
        var verified = await new BackupVerifier().VerifyAsync(path, Password, default);
        Assert.Equal(BackupVerificationOutcome.Verified, verified.Outcome);
        Assert.True(verified.Encrypted);
        Assert.True((await ThrowsAsync<BackupPasswordException>(() => BackupArchiveReader.OpenAsync(path, "wrong password", default))).Message.Length > 0);
    }

    public static async Task WriterEncryptedFailureCleanupAndCollision()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "out.zip");
        static string Report(ArchiveWriteSummary _) => "report";
        var writer = new VerifiedZipWriter { EncryptionIterationsOverride = 1000 };
        var badItem = new ArchiveItem("bad", SourcePath: "unused");

        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter(new BrokenEncryptionSource()) { EncryptionIterationsOverride = 1000 }
            .WriteAsync(path, [badItem], Report, default, new BackupEncryption(Password)));
        Assert.True(!Directory.EnumerateFiles(temp.Path).Any());

        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter(verifier: new BrokenEncryptionVerifier()) { EncryptionIterationsOverride = 1000 }
            .WriteAsync(path, [new("ok", Content: [1], Required: true)], Report, default, new BackupEncryption(Password)));
        Assert.True(!Directory.EnumerateFiles(temp.Path).Any());

        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(() => writer.WriteAsync(path,
                [new("ok", Content: [1], Required: true)], Report, cancel.Token, new BackupEncryption(Password)));
            Assert.True(!Directory.EnumerateFiles(temp.Path).Any());
        }

        using (var cancel = new CancellationTokenSource())
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                new VerifiedZipWriter(new CancelingEncryptionSource(cancel)) { EncryptionIterationsOverride = 1000 }
                    .WriteAsync(path, [new("ok", SourcePath: "unused")], Report, cancel.Token, new BackupEncryption(Password)));
            Assert.True(!Directory.EnumerateFiles(temp.Path).Any());
        }

        File.WriteAllText(path, "existing");
        var collision = await writer.WriteAsync(path, [new("ok", Content: [1], Required: true)], Report, default, new BackupEncryption(Password));
        Assert.True(collision.Path != path && File.Exists(collision.Path));
        Assert.Equal("existing", File.ReadAllText(path));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());

        string collisionPath = Path.Combine(temp.Path, "collide.zip");
        var verifier = new CollidingEncryptionVerifier(collisionPath);
        var result = await new VerifiedZipWriter(verifier: verifier) { EncryptionIterationsOverride = 1000 }
            .WriteAsync(collisionPath, [new("ok", Content: [1])], s => s.OutputFileName, default, new BackupEncryption(Password));
        Assert.Equal(2, verifier.Calls);
        Assert.Equal("existing", File.ReadAllText(collisionPath));
        Assert.True(result.Path.EndsWith("-1.zip", StringComparison.Ordinal));
        using (var archive = await BackupArchiveReader.OpenAsync(result.Path, Password, default))
            Assert.Equal(Path.GetFileName(result.Path), ReadText(archive.Zip, BackupFormat.ReportEntry));
        Assert.True(!Directory.EnumerateFiles(temp.Path, "*.tmp").Any());
    }

    public static async Task ServiceEncryptsAndLogsWithoutPassword()
    {
        const string password = "s3cret-passphrase";
        using var temp = new TempDirectory();
        var config = BackupConfig.Defaults(temp.Path);
        config.ModsDir = Path.Combine(temp.Path, "mods");
        config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
        config.JustBackupDir = Path.Combine(temp.Path, "jb");
        config.IncludeJustBackup = false;
        config.IncludePenumbra = false;
        config.EncryptBackups = true;
        Directory.CreateDirectory(Path.Combine(config.ModsDir, "[test]"));
        File.WriteAllText(Path.Combine(config.ModsDir, "[test]", "meta.json"), """{"Name":"Test"}""");
        Directory.CreateDirectory(config.XIVLauncherDir);
        Directory.CreateDirectory(Path.Combine(config.XIVLauncherDir, "pluginConfigs"));
        File.WriteAllText(Path.Combine(config.XIVLauncherDir, "pluginConfigs", "Penumbra.json"), "{}");
        File.WriteAllText(Path.Combine(config.XIVLauncherDir, "dalamudConfig.json"), """{"ok":true}""");
        var service = new BackupService(new QuietProbe(), new VerifiedZipWriter { EncryptionIterationsOverride = 1000 });
        var result = await service.RunAsync(config, null, null, default, null, new BackupEncryption(password));
        Assert.Equal("Success", result.Status);
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Encrypted);
        Assert.True(result.SummaryMessage.StartsWith("Encrypted backup saved to ", StringComparison.Ordinal));
        Assert.True(result.ZipPath is not null && File.Exists(result.ZipPath));
        Assert.True(!result.SummaryMessage.Contains(password));
        string log = File.ReadAllText(result.LogPath!);
        Assert.True(log.Contains("Encryption enabled: AES-256-GCM with PBKDF2-HMAC-SHA256 (600000 iterations)."));
        Assert.True(log.Contains("Verified encrypted backup:"));
        Assert.True(!log.Contains(password));
        using (var archive = await BackupArchiveReader.OpenAsync(result.ZipPath!, password, default))
        {
            Assert.True(ReadText(archive.Zip, BackupFormat.ReportEntry).Contains("Encryption: AES-256-GCM"));
            Assert.True(archive.EntryNames.Contains(BackupFormat.ModsHtmlEntry));
            Assert.True(ReadText(archive.Zip, BackupFormat.ModsHtmlEntry).Contains("<h1>FFXIV Mod Inventory</h1>"));
            Assert.True(ChecksumManifest.TryParse(ReadText(archive.Zip, BackupFormat.ChecksumsEntry), out var digests, out _));
            Assert.True(digests.Any(d => d.Name == BackupFormat.ModsHtmlEntry));
        }
        Assert.True((await new BackupVerifier().VerifyAsync(result.ZipPath!, password, default)).Outcome == BackupVerificationOutcome.Verified);
    }

    public static async Task ServiceRejectsMismatchedEncryptionFlags()
    {
        using var temp = new TempDirectory();
        BackupConfig Config()
        {
            var config = BackupConfig.Defaults(temp.Path);
            config.ModsDir = Path.Combine(temp.Path, "mods");
            config.XIVLauncherDir = Path.Combine(temp.Path, "launcher");
            config.JustBackupDir = Path.Combine(temp.Path, "jb");
            config.OutputDir = Path.Combine(temp.Path, "out-" + Guid.NewGuid().ToString("N"));
            config.IncludeJustBackup = false;
            config.IncludePenumbra = false;
            return config;
        }
        var missing = Config();
        missing.EncryptBackups = true;
        var missingResult = await new BackupService().RunAsync(missing, null, null, default);
        Assert.Equal("Failed", missingResult.Status);
        Assert.Equal(2, missingResult.ExitCode);
        Assert.True(missingResult.ZipPath is null);
        Assert.True(missingResult.LogPath is not null && File.Exists(missingResult.LogPath));
        Assert.True(File.ReadAllText(missingResult.LogPath!).Contains("Encryption is enabled but no password was provided."));
        Assert.True(!Directory.Exists(missing.OutputDir) || !Directory.EnumerateFiles(missing.OutputDir).Any());

        var extra = Config();
        extra.EncryptBackups = false;
        var extraResult = await new BackupService().RunAsync(extra, null, null, default, null, new BackupEncryption("some-password"));
        Assert.Equal("Failed", extraResult.Status);
        Assert.Equal(2, extraResult.ExitCode);
        Assert.True(extraResult.ZipPath is null);
        Assert.True(extraResult.LogPath is not null && File.ReadAllText(extraResult.LogPath!).Contains("Encryption was provided but EncryptBackups is disabled."));
        Assert.True(!Directory.Exists(extra.OutputDir) || !Directory.EnumerateFiles(extra.OutputDir).Any());
    }

    public static Task EncryptionPreferenceDefaultsAndRoundTrips()
    {
        using var temp = new TempDirectory();
        Assert.Equal(false, BackupConfig.Defaults(temp.Path).EncryptBackups);
        File.WriteAllText(Path.Combine(temp.Path, "config.json"), """{"ModsDir":"D:\\Mods","IncludeMods":false}""");
        Assert.Equal(false, ConfigStore.Load(temp.Path).EncryptBackups);
        var config = BackupConfig.Defaults(temp.Path);
        config.EncryptBackups = true;
        ConfigStore.Save(temp.Path, config);
        var loaded = ConfigStore.Load(temp.Path);
        Assert.True(loaded.EncryptBackups);
        string json = File.ReadAllText(Path.Combine(temp.Path, "config.json"));
        Assert.True(json.Contains("\"EncryptBackups\": true"));
        Assert.True(!json.Contains("Password", StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    }

    sealed class QuietProbe : IPreflightProbe
    {
        readonly WindowsPreflightProbe real = new();
        public bool DirectoryExists(string path) => real.DirectoryExists(path);
        public void CreateDirectory(string path) => real.CreateDirectory(path);
        public bool CanWriteDirectory(string path) => real.CanWriteDirectory(path);
        public long? AvailableBytes(string path) => real.AvailableBytes(path);
        public IReadOnlyList<string> RunningProcessNames() => [];
    }

    sealed class BrokenEncryptionSource : IArchiveSource
    {
        public Stream OpenRead(ArchiveItem item) => new BrokenEncryptionStream();
    }
    sealed class BrokenEncryptionStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            ValueTask.FromException<int>(new IOException("read failed"));
    }
    sealed class BrokenEncryptionVerifier : IZipVerifier
    {
        public Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token) =>
            Task.FromException(new IOException("verification failed"));
    }
    sealed class CancelingEncryptionSource(CancellationTokenSource cancel) : IArchiveSource
    {
        public Stream OpenRead(ArchiveItem item) => new CancelingEncryptionStream(cancel);
    }
    sealed class CancelingEncryptionStream(CancellationTokenSource cancel) : MemoryStream([1, 2, 3])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            cancel.Cancel();
            return ValueTask.FromCanceled<int>(token);
        }
    }
    sealed class CollidingEncryptionVerifier(string path) : IZipVerifier
    {
        public int Calls { get; private set; }
        public async Task VerifyAsync(string temporary, IReadOnlyList<EntryDigest> expected, CancellationToken token)
        {
            await new ZipVerifier().VerifyAsync(temporary, expected, token);
            if (++Calls == 1) File.WriteAllText(path, "existing");
        }
    }
}
