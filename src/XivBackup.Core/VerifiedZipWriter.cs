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
    internal int? EncryptionIterationsOverride { get; init; }

    public VerifiedZipWriter(IArchiveSource? source = null, IZipVerifier? verifier = null)
    { this.source = source ?? new FileArchiveSource(); this.verifier = verifier ?? new ZipVerifier(); }

    public async Task<ZipWriteResult> WriteAsync(string finalPath, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, CancellationToken cancellationToken,
        BackupEncryption? encryption = null)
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
            var result = await WriteAttemptAsync(candidate, directory, items, reportFactory, encryption, cancellationToken);
            if (result is not null) return result;
        }
    }

    sealed record InnerWriteResult(List<EntryDigest> PayloadDigests, List<EntryDigest> AllDigests, List<string> Warnings);

    async Task<ZipWriteResult?> WriteAttemptAsync(string candidate, string directory, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, BackupEncryption? encryption, CancellationToken token)
    {
        if (encryption is null) return await WritePlainAttemptAsync(candidate, directory, items, reportFactory, token);

        string tmp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".zip.tmp");
        string tempDir = Path.Combine(Path.GetTempPath(), "XivBackup");
        string innerTmp = Path.Combine(tempDir, "inner-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            Directory.CreateDirectory(tempDir);
            var written = await WriteZipAsync(innerTmp, items, reportFactory, true, Path.GetFileName(candidate), token);
            using var context = new BackupEncryptionWriterContext(encryption.Password,
                EncryptionIterationsOverride ?? BackupEncryptionFormat.DefaultIterations);
            await using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            using (var outer = new ZipArchive(file, ZipArchiveMode.Create, true, Encoding.UTF8))
            {
                await WriteTextEntryAsync(outer, BackupFormat.RestoreEntry,
                    Encoding.UTF8.GetBytes(ReportRenderer.EncryptedRestoreGuide()), token);
                await WriteTextEntryAsync(outer, BackupFormat.EncryptionHeaderEntry,
                    Encoding.UTF8.GetBytes(context.HeaderJson), token);
                var payloadEntry = outer.CreateEntry(BackupFormat.EncryptedPayloadEntry, CompressionLevel.NoCompression);
                await using var output = payloadEntry.Open();
                await using var input = new FileStream(innerTmp, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await context.EncryptAsync(input, output, token);
            }

            using (var opened = await BackupArchiveReader.OpenAsync(tmp, encryption.Password, token))
            {
                if (!opened.IsEncrypted || opened.InnerZipPath is null)
                    throw new InvalidDataException("Encrypted backup did not open as an encrypted archive.");
                await verifier.VerifyAsync(opened.InnerZipPath, written.AllDigests, token);
            }
            token.ThrowIfCancellationRequested();
            try { File.Move(tmp, candidate, false); }
            catch (IOException) when (File.Exists(candidate)) { return null; }
            return Result(candidate, written, encrypted: true);
        }
        finally
        {
            TryDelete(tmp);
            TryDelete(innerTmp);
        }
    }

    async Task<ZipWriteResult?> WritePlainAttemptAsync(string candidate, string directory, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, CancellationToken token)
    {
        string tmp = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".zip.tmp");
        try
        {
            var written = await WriteZipAsync(tmp, items, reportFactory, false, Path.GetFileName(candidate), token);
            await verifier.VerifyAsync(tmp, written.AllDigests, token);
            token.ThrowIfCancellationRequested();
            try { File.Move(tmp, candidate, false); }
            catch (IOException) when (File.Exists(candidate)) { return null; }
            return Result(candidate, written, encrypted: false);
        }
        finally { TryDelete(tmp); }
    }

    static ZipWriteResult Result(string candidate, InnerWriteResult written, bool encrypted)
    {
        var payload = written.PayloadDigests;
        return new(candidate, new ArchiveWriteSummary(payload.Select(d => d.Name).ToArray(), written.Warnings.ToArray(),
            payload.ToArray(), Path.GetFileName(candidate), encrypted));
    }

    async Task<InnerWriteResult> WriteZipAsync(string path, IReadOnlyList<ArchiveItem> items,
        Func<ArchiveWriteSummary, string> reportFactory, bool encrypted, string outputFileName, CancellationToken token)
    {
        List<EntryDigest> payloadDigests = [];
        List<EntryDigest> allDigests = [];
        List<string> warnings = [];
        HashSet<string> names = new(StringComparer.Ordinal);
        await using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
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
                    var digest = await WriteEntry(zip, item, input, token);
                    payloadDigests.Add(digest);
                    allDigests.Add(digest);
                }
            }
            if (payloadDigests.Count == 0) throw new IOException("No usable backup data.");
            var summary = new ArchiveWriteSummary(payloadDigests.Select(d => d.Name).ToArray(), warnings.ToArray(),
                payloadDigests.ToArray(), outputFileName, encrypted);
            await using var report = new MemoryStream(Encoding.UTF8.GetBytes(reportFactory(summary)), false);
            allDigests.Add(await WriteEntry(zip, new(BackupFormat.ReportEntry), report, token));
            var manifestBytes = Encoding.UTF8.GetBytes(ChecksumManifest.Render(allDigests));
            await using var manifest = new MemoryStream(manifestBytes, false);
            allDigests.Add(await WriteEntry(zip, new(BackupFormat.ChecksumsEntry), manifest, token));
        }
        return new(payloadDigests, allDigests, warnings);
    }

    static async Task WriteTextEntryAsync(ZipArchive zip, string name, byte[] content, CancellationToken token)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var output = entry.Open();
        await output.WriteAsync(content, token);
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
