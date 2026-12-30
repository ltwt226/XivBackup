using System.IO.Compression;
using System.Text;

namespace XivBackup.Core;

public enum BackupArchiveKind { Unencrypted, Encrypted, InvalidEncrypted }

public sealed record BackupArchiveInspection(BackupArchiveKind Kind, string? Error);

public static class BackupArchiveReader
{
    const string InvalidWrapperPrefix = "Invalid encrypted backup wrapper: ";

    sealed record InspectionDetails(BackupArchiveKind Kind, string? Error, BackupEncryptionHeader? Header);

    public static BackupArchiveInspection Inspect(ZipArchive zip)
    {
        InspectionDetails details = InspectDetails(zip);
        return new(details.Kind, details.Error);
    }

    static InspectionDetails InspectDetails(ZipArchive zip)
    {
        bool hasHeader = false, hasPayload = false;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == BackupFormat.EncryptionHeaderEntry) hasHeader = true;
            if (entry.FullName == BackupFormat.EncryptedPayloadEntry) hasPayload = true;
        }
        if (!hasHeader && !hasPayload) return new(BackupArchiveKind.Unencrypted, null, null);

        var names = new HashSet<string>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            BackupFormat.RestoreEntry, BackupFormat.EncryptionHeaderEntry, BackupFormat.EncryptedPayloadEntry
        };
        foreach (var entry in zip.Entries)
        {
            if (!names.Add(entry.FullName))
                return InvalidWrapper($"duplicate entry '{entry.FullName}'.");
            if (!required.Contains(entry.FullName))
                return InvalidWrapper($"unexpected entry '{entry.FullName}'.");
        }
        foreach (string name in required)
        {
            if (!names.Contains(name))
                return InvalidWrapper($"missing '{name}'.");
        }
        var payload = zip.GetEntry(BackupFormat.EncryptedPayloadEntry)!;
        if (payload.Length == 0)
            return InvalidWrapper($"{BackupFormat.EncryptedPayloadEntry} is empty.");

        string json;
        try
        {
            using var stream = zip.GetEntry(BackupFormat.EncryptionHeaderEntry)!.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            json = reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
        {
            return InvalidWrapper($"cannot read {BackupFormat.EncryptionHeaderEntry}: {ex.Message}");
        }
        try
        {
            return new(BackupArchiveKind.Encrypted, null, BackupEncryptionHeaderCodec.Parse(json));
        }
        catch (BackupEncryptedDataException ex)
        {
            return new(BackupArchiveKind.InvalidEncrypted, ex.Message, null);
        }
    }

    static InspectionDetails InvalidWrapper(string reason) =>
        new(BackupArchiveKind.InvalidEncrypted, InvalidWrapperPrefix + reason, null);

    public static async Task<BackupArchive> OpenAsync(string path, string? password, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string fullPath = Path.GetFullPath(path);
        ZipArchive outerZip;
        FileStream? outerStream = null;
        try
        {
            outerStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            outerZip = new ZipArchive(outerStream, ZipArchiveMode.Read, leaveOpen: false, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            outerStream?.Dispose();
            throw new InvalidDataException("Cannot open archive: " + ex.Message, ex);
        }

        InspectionDetails details = InspectDetails(outerZip);
        if (details.Kind == BackupArchiveKind.Unencrypted)
            return new BackupArchive(outerZip, false, fullPath, null);
        if (details.Kind == BackupArchiveKind.InvalidEncrypted)
        {
            outerZip.Dispose();
            throw new BackupEncryptedDataException(details.Error ?? InvalidWrapperPrefix + "invalid header.");
        }

        string? temporaryPath = null;
        FileStream? temporaryStream = null;
        ZipArchive? innerZip = null;
        bool outerDisposed = false;
        try
        {
            var header = details.Header!;
            if (string.IsNullOrEmpty(password)) throw new BackupPasswordRequiredException();
            using var crypto = new BackupEncryptionReaderContext(header, password);
            token.ThrowIfCancellationRequested();
            string tempDirectory = Path.Combine(Path.GetTempPath(), "XivBackup");
            Directory.CreateDirectory(tempDirectory);
            temporaryPath = Path.Combine(tempDirectory, "decrypt-" + Guid.NewGuid().ToString("N") + ".zip");
            await using (var writeStream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
            {
                try
                {
                    var payloadEntry = outerZip.GetEntry(BackupFormat.EncryptedPayloadEntry)!;
                    await using var payloadStream = payloadEntry.Open();
                    await crypto.DecryptAsync(payloadStream, writeStream, token);
                    await writeStream.FlushAsync(token);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (BackupEncryptedDataException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
                {
                    throw new BackupEncryptedDataException(BackupEncryptionFormat.CorruptPayloadMessage);
                }
            }

            outerZip.Dispose();
            outerDisposed = true;
            try
            {
                temporaryStream = new FileStream(temporaryPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.Asynchronous);
                innerZip = new ZipArchive(temporaryStream, ZipArchiveMode.Read, leaveOpen: false, Encoding.UTF8);
                temporaryStream = null;
                if (!innerZip.Entries.Any())
                    throw new BackupEncryptedDataException(BackupEncryptionFormat.CorruptPayloadMessage);
            }
            catch (BackupEncryptedDataException)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                throw new BackupEncryptedDataException(BackupEncryptionFormat.CorruptPayloadMessage);
            }
            var archive = new BackupArchive(innerZip, true, fullPath, temporaryPath);
            innerZip = null;
            temporaryPath = null;
            return archive;
        }
        catch
        {
            if (!outerDisposed) outerZip.Dispose();
            innerZip?.Dispose();
            if (temporaryStream is not null) temporaryStream.Dispose();
            if (temporaryPath is not null) TryDelete(temporaryPath);
            throw;
        }
    }

    public static async Task DecryptToFileAsync(string sourcePath, string password, string destinationPath,
        CancellationToken token)
    {
        using var archive = await OpenAsync(sourcePath, password, token);
        if (!archive.IsEncrypted) throw new InvalidOperationException("This backup is not encrypted.");
        await archive.SaveDecryptedCopyAsync(destinationPath, token);
    }

    internal static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

public sealed class BackupArchive : IDisposable
{
    readonly ZipArchive zip;
    readonly string sourcePath;
    readonly string? temporaryPath;

    public bool IsEncrypted { get; }
    public IReadOnlyList<string> EntryNames { get; }

    internal ZipArchive Zip => zip;
    internal string? InnerZipPath => temporaryPath;
    internal string? TemporaryPath => temporaryPath;

    internal BackupArchive(ZipArchive zip, bool encrypted, string sourcePath, string? temporaryPath)
    {
        this.zip = zip;
        this.sourcePath = sourcePath;
        this.temporaryPath = temporaryPath;
        IsEncrypted = encrypted;
        EntryNames = zip.Entries.Select(entry => entry.FullName).ToArray();
    }

    public ZipArchiveEntry? FindEntry(string entryName) => zip.GetEntry(entryName);

    public Stream OpenEntry(string entryName)
    {
        var entry = zip.GetEntry(entryName) ?? throw new FileNotFoundException($"Archive entry not found: {entryName}", entryName);
        return entry.Open();
    }

    public async Task SaveDecryptedCopyAsync(string destinationPath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!IsEncrypted || temporaryPath is null || !File.Exists(temporaryPath))
            throw new InvalidOperationException("This backup is not encrypted.");
        string destination = Path.GetFullPath(destinationPath);
        if (string.Equals(destination, sourcePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a different destination; the encrypted backup cannot be overwritten.",
                nameof(destinationPath));

        var verification = await new BackupVerifier().VerifyOpenArchiveAsync(this, token);
        if (verification.Outcome == BackupVerificationOutcome.Failed)
            throw new InvalidDataException("Decrypted backup failed verification: " +
                string.Join("; ", verification.Problems));
        token.ThrowIfCancellationRequested();

        string? directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory ?? ".", "." + Guid.NewGuid().ToString("N") + ".decrypt.tmp");
        try
        {
            await using (var source = new FileStream(temporaryPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
            {
                await source.CopyToAsync(output, 65536, token);
                await output.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            BackupArchiveReader.TryDelete(temp);
        }
    }

    public void Dispose()
    {
        zip.Dispose();
        if (temporaryPath is not null) BackupArchiveReader.TryDelete(temporaryPath);
    }
}
