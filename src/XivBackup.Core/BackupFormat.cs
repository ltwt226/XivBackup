using System.Security.Cryptography;
using System.Text.Json;

namespace XivBackup.Core;

public static class BackupFormat
{
    public const string RestoreEntry = "RESTORE.md";
    public const string EncryptionHeaderEntry = "manifest/encryption.json";
    public const string EncryptedPayloadEntry = "payload.enc";
    public const string ReportEntry = "manifest/backup-report.txt";
    public const string ChecksumsEntry = "manifest/checksums.json";
    public const string ModsHtmlEntry = "manifest/mods.html";
    public const string ChecksumAlgorithm = "SHA-256";
    public const int ChecksumSchemaVersion = 1;
}

public static class ZipHashing
{
    public static async Task<string> Sha256Async(Stream stream, CancellationToken token) =>
        (await Sha256AndLengthAsync(stream, token)).Sha256;

    public static async Task<(long Length, string Sha256)> Sha256AndLengthAsync(Stream stream, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long length = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), token)) != 0)
        {
            hash.AppendData(buffer, 0, read);
            length += read;
        }
        return (length, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}

public static class ChecksumManifest
{
    public static string Render(IReadOnlyList<EntryDigest> digests)
    {
        var entries = digests.OrderBy(d => d.Name, StringComparer.Ordinal)
            .Select(d => new { name = d.Name, length = d.Length, sha256 = d.Sha256 }).ToArray();
        var document = new
        {
            schemaVersion = BackupFormat.ChecksumSchemaVersion,
            algorithm = BackupFormat.ChecksumAlgorithm,
            entries
        };
        return JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true });
    }

    public static bool TryParse(string json, out IReadOnlyList<EntryDigest> entries, out string error)
    {
        entries = [];
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "Checksum manifest root must be an object.";
                return false;
            }
            if (!root.TryGetProperty("schemaVersion", out var versionElement) ||
                versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out int version) ||
                version != BackupFormat.ChecksumSchemaVersion)
            {
                error = "Unsupported checksum manifest schema version.";
                return false;
            }
            if (!root.TryGetProperty("algorithm", out var algorithmElement) ||
                algorithmElement.ValueKind != JsonValueKind.String ||
                algorithmElement.GetString() != BackupFormat.ChecksumAlgorithm)
            {
                error = "Unsupported checksum algorithm.";
                return false;
            }
            if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            {
                error = "Checksum manifest entries must be an array.";
                return false;
            }
            var list = new List<EntryDigest>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in entriesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("name", out var nameElement) || nameElement.ValueKind != JsonValueKind.String ||
                    string.IsNullOrEmpty(nameElement.GetString()) ||
                    !item.TryGetProperty("length", out var lengthElement) || lengthElement.ValueKind != JsonValueKind.Number ||
                    !lengthElement.TryGetInt64(out long length) || length < 0 ||
                    !item.TryGetProperty("sha256", out var hashElement) || hashElement.ValueKind != JsonValueKind.String)
                {
                    error = "Invalid checksum manifest entry.";
                    return false;
                }
                string name = nameElement.GetString()!;
                string hash = hashElement.GetString()!;
                if (hash.Length != 64 || !hash.All(IsHexDigit))
                {
                    error = $"Invalid SHA-256 digest for entry: {name}";
                    return false;
                }
                if (!names.Add(name))
                {
                    error = $"Duplicate checksum entry: {name}";
                    return false;
                }
                list.Add(new EntryDigest(name, length, hash.ToLowerInvariant()));
            }
            entries = list;
            error = "";
            return true;
        }
        catch (JsonException ex)
        {
            error = "Invalid checksum manifest JSON: " + ex.Message;
            return false;
        }
    }

    static bool IsHexDigit(char value) =>
        value is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
}
