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
}
