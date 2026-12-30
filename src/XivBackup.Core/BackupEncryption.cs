using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace XivBackup.Core;

public static class BackupEncryptionFormat
{
    public const string FormatName = "XivBackup-Encrypted";
    public const int SchemaVersion = 1;
    public const string CipherName = "AES-256-GCM";
    public const string KdfName = "PBKDF2-HMAC-SHA256";
    public const int DefaultIterations = 600000;
    public const int MinIterations = 1;
    public const int MaxIterations = 10_000_000;
    public const int SaltSize = 16;
    public const int NoncePrefixSize = 4;
    public const int ChunkSize = 65536;
    public const int TagSize = 16;
    public const int KeySize = 32;
    public const string PasswordCheckPrefix = "XivBackup password check v1\n";
    public const string CorruptPayloadMessage = "The encrypted backup payload is corrupted or has been tampered with.";
    public const string ReportDescription = "AES-256-GCM (PBKDF2-HMAC-SHA256, 600000 iterations)";

    public static string Descriptor(BackupEncryptionHeader header) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{FormatName}|{SchemaVersion}|{CipherName}|{KdfName}|{header.Iterations}|" +
            $"{Convert.ToBase64String(header.Salt)}|{Convert.ToBase64String(header.NoncePrefix)}|{header.ChunkSize}");
}

public sealed record BackupEncryptionHeader(
    string Format,
    int SchemaVersion,
    string Cipher,
    string Kdf,
    int Iterations,
    byte[] Salt,
    byte[] NoncePrefix,
    int ChunkSize,
    byte[] PasswordCheck);

public sealed class BackupPasswordRequiredException : IOException
{
    public const string DefaultMessage = "This backup is encrypted. Enter its password to continue.";
    public BackupPasswordRequiredException() : base(DefaultMessage) { }
}

public sealed class BackupPasswordException : IOException
{
    public const string DefaultMessage = "Incorrect password, or the encrypted header is damaged.";
    public BackupPasswordException() : base(DefaultMessage) { }
}

public sealed class BackupEncryptedDataException : IOException
{
    public BackupEncryptedDataException(string message) : base(message) { }
}

public static class BackupEncryptionHeaderCodec
{
    const string InvalidPrefix = "Unsupported or invalid encrypted backup header: ";

    static readonly string[] RequiredFields =
    [
        "format", "schemaVersion", "cipher", "kdf", "iterations",
        "salt", "noncePrefix", "chunkSize", "passwordCheck"
    ];

    static readonly JsonSerializerOptions RenderOptions = new() { WriteIndented = true };

    public static string Render(BackupEncryptionHeader header)
    {
        var document = new
        {
            format = header.Format,
            schemaVersion = header.SchemaVersion,
            cipher = header.Cipher,
            kdf = header.Kdf,
            iterations = header.Iterations,
            salt = Convert.ToBase64String(header.Salt),
            noncePrefix = Convert.ToBase64String(header.NoncePrefix),
            chunkSize = header.ChunkSize,
            passwordCheck = Convert.ToBase64String(header.PasswordCheck)
        };
        return JsonSerializer.Serialize(document, RenderOptions);
    }

    public static BackupEncryptionHeader Parse(string json)
    {
        if (TryParse(json, out var header, out string error)) return header!;
        throw new BackupEncryptedDataException(InvalidPrefix + error);
    }

    public static bool TryParse(string json, out BackupEncryptionHeader? header, out string error)
    {
        header = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "root must be a JSON object.";
                return false;
            }
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                if (!RequiredFields.Contains(property.Name, StringComparer.Ordinal))
                {
                    error = $"unknown field '{property.Name}'.";
                    return false;
                }
                if (!fields.TryAdd(property.Name, property.Value))
                {
                    error = $"duplicate field '{property.Name}'.";
                    return false;
                }
            }
            foreach (string required in RequiredFields)
            {
                if (!fields.ContainsKey(required))
                {
                    error = $"missing field '{required}'.";
                    return false;
                }
            }
            if (!TryString(fields["format"], out string format) || format != BackupEncryptionFormat.FormatName)
            {
                error = "unsupported format.";
                return false;
            }
            if (!TryInt(fields["schemaVersion"], out int schemaVersion) || schemaVersion != BackupEncryptionFormat.SchemaVersion)
            {
                error = "unsupported schema version.";
                return false;
            }
            if (!TryString(fields["cipher"], out string cipher) || cipher != BackupEncryptionFormat.CipherName)
            {
                error = "unsupported cipher.";
                return false;
            }
            if (!TryString(fields["kdf"], out string kdf) || kdf != BackupEncryptionFormat.KdfName)
            {
                error = "unsupported KDF.";
                return false;
            }
            if (!TryInt(fields["iterations"], out int iterations) ||
                iterations < BackupEncryptionFormat.MinIterations || iterations > BackupEncryptionFormat.MaxIterations)
            {
                error = "invalid iteration count.";
                return false;
            }
            if (!TryInt(fields["chunkSize"], out int chunkSize) || chunkSize != BackupEncryptionFormat.ChunkSize)
            {
                error = "invalid chunk size.";
                return false;
            }
            if (!TryBase64(fields["salt"], BackupEncryptionFormat.SaltSize, out byte[] salt))
            {
                error = "invalid salt.";
                return false;
            }
            if (!TryBase64(fields["noncePrefix"], BackupEncryptionFormat.NoncePrefixSize, out byte[] noncePrefix))
            {
                error = "invalid nonce prefix.";
                return false;
            }
            if (!TryBase64(fields["passwordCheck"], 32, out byte[] passwordCheck))
            {
                error = "invalid password check.";
                return false;
            }
            header = new(format, schemaVersion, cipher, kdf, iterations, salt, noncePrefix, chunkSize, passwordCheck);
            error = "";
            return true;
        }
        catch (JsonException ex)
        {
            error = "invalid JSON: " + ex.Message;
            return false;
        }
    }

    static bool TryString(JsonElement element, out string value)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString()!;
            return true;
        }
        value = "";
        return false;
    }

    static bool TryInt(JsonElement element, out int value)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value)) return true;
        value = 0;
        return false;
    }

    static bool TryBase64(JsonElement element, int expectedLength, out byte[] bytes)
    {
        bytes = [];
        if (element.ValueKind != JsonValueKind.String) return false;
        string text = element.GetString()!;
        try
        {
            byte[] decoded = Convert.FromBase64String(text);
            if (decoded.Length != expectedLength) return false;
            if (!string.Equals(Convert.ToBase64String(decoded), text, StringComparison.Ordinal)) return false;
            bytes = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public static class BackupPasswordPolicy
{
    public static bool TryValidateNewPassword(string? password, string? confirmation, out string error)
    {
        if (string.IsNullOrEmpty(password))
        {
            error = "Enter a password.";
            return false;
        }
        if (password.Length < BackupEncryption.MinPasswordLength)
        {
            error = $"Use at least {BackupEncryption.MinPasswordLength} characters.";
            return false;
        }
        if (password.Length > BackupEncryption.MaxPasswordLength)
        {
            error = $"Use at most {BackupEncryption.MaxPasswordLength} characters.";
            return false;
        }
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            error = "Passwords do not match.";
            return false;
        }
        error = "";
        return true;
    }

    public static bool TryValidatePromptPassword(string? password, out string error)
    {
        if (string.IsNullOrEmpty(password))
        {
            error = "Enter the password.";
            return false;
        }
        error = "";
        return true;
    }
}

public sealed class BackupEncryption
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 1024;

    internal string Password { get; }

    public BackupEncryption(string password)
    {
        if (!BackupPasswordPolicy.TryValidateNewPassword(password, password, out string error))
            throw new ArgumentException(error, nameof(password));
        Password = password;
    }

    public override string ToString() => nameof(BackupEncryption);
}

internal static class BackupEncryptionCrypto
{
    public static byte[] DeriveKeys(string password, byte[] salt, int iterations)
    {
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, BackupEncryptionFormat.KeySize * 2);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public static byte[] ComputePasswordCheck(byte[] checkKey, BackupEncryptionHeader header)
    {
        byte[] descriptor = Encoding.UTF8.GetBytes(BackupEncryptionFormat.PasswordCheckPrefix + BackupEncryptionFormat.Descriptor(header));
        return HMACSHA256.HashData(checkKey, descriptor);
    }

    public static byte[] BuildNonce(byte[] noncePrefix, ulong index)
    {
        var nonce = new byte[12];
        Buffer.BlockCopy(noncePrefix, 0, nonce, 0, BackupEncryptionFormat.NoncePrefixSize);
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(BackupEncryptionFormat.NoncePrefixSize), index);
        return nonce;
    }

    public static byte[] BuildAad(string descriptor, ulong index, bool isFinal) =>
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{descriptor}\nchunk={index}\nfinal={(isFinal ? "1" : "0")}"));

    public static async Task<int> ReadUpToAsync(Stream input, Memory<byte> buffer, CancellationToken token)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await input.ReadAsync(buffer[total..], token);
            if (read == 0) break;
            total += read;
        }
        return total;
    }

    public static async Task<bool> TryReadExactlyAsync(Stream input, Memory<byte> buffer, CancellationToken token)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await input.ReadAsync(buffer[total..], token);
            if (read == 0) break;
            total += read;
        }
        if (total == 0) return false;
        if (total != buffer.Length) throw Corrupt();
        return true;
    }

    public static async Task ReadExactlyAsync(Stream input, Memory<byte> buffer, CancellationToken token)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await input.ReadAsync(buffer[total..], token);
            if (read == 0) throw Corrupt();
            total += read;
        }
    }

    public static BackupEncryptedDataException Corrupt() => new(BackupEncryptionFormat.CorruptPayloadMessage);
}

internal sealed class BackupEncryptionWriterContext : IDisposable
{
    readonly byte[] encryptionKey;
    readonly byte[] checkKey;
    readonly string descriptor;

    public BackupEncryptionHeader Header { get; }
    public string HeaderJson { get; }

    public BackupEncryptionWriterContext(string password, int iterations = BackupEncryptionFormat.DefaultIterations)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Enter a password.", nameof(password));
        if (iterations < BackupEncryptionFormat.MinIterations || iterations > BackupEncryptionFormat.MaxIterations)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        byte[] salt = RandomNumberGenerator.GetBytes(BackupEncryptionFormat.SaltSize);
        byte[] noncePrefix = RandomNumberGenerator.GetBytes(BackupEncryptionFormat.NoncePrefixSize);
        byte[] keys = BackupEncryptionCrypto.DeriveKeys(password, salt, iterations);
        encryptionKey = keys[..BackupEncryptionFormat.KeySize];
        checkKey = keys[BackupEncryptionFormat.KeySize..];
        CryptographicOperations.ZeroMemory(keys);
        var header = new BackupEncryptionHeader(BackupEncryptionFormat.FormatName, BackupEncryptionFormat.SchemaVersion,
            BackupEncryptionFormat.CipherName, BackupEncryptionFormat.KdfName, iterations, salt, noncePrefix,
            BackupEncryptionFormat.ChunkSize, []);
        descriptor = BackupEncryptionFormat.Descriptor(header);
        Header = header with { PasswordCheck = BackupEncryptionCrypto.ComputePasswordCheck(checkKey, header) };
        HeaderJson = BackupEncryptionHeaderCodec.Render(Header);
    }

    public async Task EncryptAsync(Stream plaintext, Stream ciphertext, CancellationToken token)
    {
        using var aes = new AesGcm(encryptionKey, BackupEncryptionFormat.TagSize);
        var plainBuffer = new byte[BackupEncryptionFormat.ChunkSize];
        var cipherBuffer = new byte[BackupEncryptionFormat.ChunkSize];
        var tag = new byte[BackupEncryptionFormat.TagSize];
        var lengthBuffer = new byte[4];
        ulong index = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int read = await BackupEncryptionCrypto.ReadUpToAsync(plaintext, plainBuffer, token);
            token.ThrowIfCancellationRequested();
            bool isFinal = read < BackupEncryptionFormat.ChunkSize;
            BinaryPrimitives.WriteUInt32BigEndian(lengthBuffer, (uint)read);
            await ciphertext.WriteAsync(lengthBuffer, token);
            byte[] nonce = BackupEncryptionCrypto.BuildNonce(Header.NoncePrefix, index);
            byte[] aad = BackupEncryptionCrypto.BuildAad(descriptor, index, isFinal);
            aes.Encrypt(nonce, plainBuffer.AsSpan(0, read), cipherBuffer.AsSpan(0, read), tag, aad);
            if (read > 0) await ciphertext.WriteAsync(cipherBuffer.AsMemory(0, read), token);
            await ciphertext.WriteAsync(tag, token);
            if (isFinal) break;
            index++;
        }
        await ciphertext.FlushAsync(token);
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(encryptionKey);
        CryptographicOperations.ZeroMemory(checkKey);
    }
}

internal sealed class BackupEncryptionReaderContext : IDisposable
{
    readonly byte[] encryptionKey;
    readonly byte[] noncePrefix;
    readonly string descriptor;

    public BackupEncryptionReaderContext(BackupEncryptionHeader header, string password)
    {
        if (string.IsNullOrEmpty(password)) throw new BackupPasswordRequiredException();
        byte[] keys = BackupEncryptionCrypto.DeriveKeys(password, header.Salt, header.Iterations);
        encryptionKey = keys[..BackupEncryptionFormat.KeySize];
        noncePrefix = header.NoncePrefix.ToArray();
        byte[] checkKey = keys[BackupEncryptionFormat.KeySize..];
        try
        {
            byte[] derivedCheck = BackupEncryptionCrypto.ComputePasswordCheck(checkKey, header);
            if (!CryptographicOperations.FixedTimeEquals(derivedCheck, header.PasswordCheck))
                throw new BackupPasswordException();
        }
        catch
        {
            CryptographicOperations.ZeroMemory(encryptionKey);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keys);
            CryptographicOperations.ZeroMemory(checkKey);
        }
        descriptor = BackupEncryptionFormat.Descriptor(header);
    }

    public async Task DecryptAsync(Stream ciphertext, Stream plaintext, CancellationToken token)
    {
        using var aes = new AesGcm(encryptionKey, BackupEncryptionFormat.TagSize);
        var cipherBuffer = new byte[BackupEncryptionFormat.ChunkSize];
        var plainBuffer = new byte[BackupEncryptionFormat.ChunkSize];
        var tag = new byte[BackupEncryptionFormat.TagSize];
        var lengthBuffer = new byte[4];
        ulong index = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!await BackupEncryptionCrypto.TryReadExactlyAsync(ciphertext, lengthBuffer, token))
                throw BackupEncryptionCrypto.Corrupt();
            uint length = BinaryPrimitives.ReadUInt32BigEndian(lengthBuffer);
            if (length > BackupEncryptionFormat.ChunkSize) throw BackupEncryptionCrypto.Corrupt();
            int count = (int)length;
            await BackupEncryptionCrypto.ReadExactlyAsync(ciphertext, cipherBuffer.AsMemory(0, count), token);
            await BackupEncryptionCrypto.ReadExactlyAsync(ciphertext, tag, token);
            bool isFinal = count < BackupEncryptionFormat.ChunkSize;
            byte[] nonce = BackupEncryptionCrypto.BuildNonce(noncePrefix, index);
            byte[] aad = BackupEncryptionCrypto.BuildAad(descriptor, index, isFinal);
            try
            {
                aes.Decrypt(nonce, cipherBuffer.AsSpan(0, count), tag, plainBuffer.AsSpan(0, count), aad);
            }
            catch (CryptographicException)
            {
                throw BackupEncryptionCrypto.Corrupt();
            }
            if (count > 0) await plaintext.WriteAsync(plainBuffer.AsMemory(0, count), token);
            if (isFinal) break;
            index++;
        }
        var extra = new byte[1];
        if (await ciphertext.ReadAsync(extra, token) != 0) throw BackupEncryptionCrypto.Corrupt();
        await plaintext.FlushAsync(token);
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(encryptionKey);
}
