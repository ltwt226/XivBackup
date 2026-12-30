using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace XivBackup.Core;

public sealed class FileArchiveSource : IArchiveSource
{
    public Stream OpenRead(ArchiveItem item) => item.Content is not null
        ? new MemoryStream(item.Content, false)
        : new FileStream(item.SourcePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
}

public sealed class ZipVerifier : IZipVerifier
{
    public async Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count != expected.Count) throw new IOException("ZIP entry count mismatch.");
        foreach (var digest in expected)
        {
            token.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(digest.Name) ?? throw new IOException($"Missing ZIP entry: {digest.Name}");
            await using var stream = entry.Open();
            var hash = await ZipHashing.Sha256Async(stream, token);
            if (entry.Length != digest.Length || hash != digest.Sha256) throw new IOException($"ZIP verification failed: {digest.Name}");
        }
    }
}

public sealed class VerifiedZipWriter
{
    readonly IArchiveSource source;
    readonly IZipVerifier verifier;
    public VerifiedZipWriter(IArchiveSource? source = null, IZipVerifier? verifier = null)
    { this.source = source ?? new FileArchiveSource(); this.verifier = verifier ?? new ZipVerifier(); }

    public async Task<ZipWriteResult> WriteAsync(string finalPath, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, CancellationToken cancellationToken)
    {
        finalPath = Path.GetFullPath(finalPath);
        var directory = Path.GetDirectoryName(finalPath)!;
        Directory.CreateDirectory(directory);
        for (int n = 0; ; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = n == 0 ? finalPath : Path.Combine(directory,
                $"{Path.GetFileNameWithoutExtension(finalPath)}-{n}{Path.GetExtension(finalPath)}");
            if (File.Exists(candidate)) continue;
            var result = await WriteAttemptAsync(candidate, directory, items, reportFactory, cancellationToken);
            if (result is not null) return result;
        }
    }

    async Task<ZipWriteResult?> WriteAttemptAsync(string candidate, string directory, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, CancellationToken token)
    {
        string tmp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".zip.tmp");
        List<EntryDigest> digests = [];
        List<string> warnings = [];
        HashSet<string> names = new(StringComparer.Ordinal);
        try
        {
            await using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                using var zip = new ZipArchive(file, ZipArchiveMode.Create, true, Encoding.UTF8);
                foreach (var item in items)
                {
                    token.ThrowIfCancellationRequested();
                    Stream input;
                    try { input = source.OpenRead(item); }
                    catch (Exception ex) when (!item.Required && ex is IOException or UnauthorizedAccessException)
                    { warnings.Add($"Skipped {item.EntryName}: {ex.Message}"); continue; }
                    await using (input)
                    {
                        if (!names.Add(item.EntryName) || item.EntryName is BackupFormat.ReportEntry or BackupFormat.ChecksumsEntry)
                            throw new IOException($"Duplicate ZIP entry: {item.EntryName}");
                        digests.Add(await WriteEntry(zip, item, input, token));
                    }
                }
                if (digests.Count == 0) throw new IOException("No usable backup data.");
                var summary = new ArchiveWriteSummary(digests.Select(d => d.Name).ToArray(), warnings.ToArray(),
                    digests.ToArray(), Path.GetFileName(candidate));
                await using var report = new MemoryStream(Encoding.UTF8.GetBytes(reportFactory(summary)), false);
                digests.Add(await WriteEntry(zip, new(BackupFormat.ReportEntry), report, token));
                var manifestBytes = Encoding.UTF8.GetBytes(ChecksumManifest.Render(digests));
                await using var manifest = new MemoryStream(manifestBytes, false);
                digests.Add(await WriteEntry(zip, new(BackupFormat.ChecksumsEntry), manifest, token));
            }
            await verifier.VerifyAsync(tmp, digests, token);
            token.ThrowIfCancellationRequested();
            try { File.Move(tmp, candidate, false); }
            catch (IOException) when (File.Exists(candidate)) { return null; }
            var payload = digests.Where(d => d.Name is not (BackupFormat.ReportEntry or BackupFormat.ChecksumsEntry)).ToArray();
            return new(candidate, new(payload.Select(d => d.Name).ToArray(), warnings.ToArray(), payload, Path.GetFileName(candidate)));
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    static async Task<EntryDigest> WriteEntry(ZipArchive zip, ArchiveItem item, Stream input, CancellationToken token)
    {
        var entry = zip.CreateEntry(item.EntryName, item.Store ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        await using var output = entry.Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long length = 0;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), token)) != 0)
        {
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            length += read;
        }
        return new(item.EntryName, length, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}
