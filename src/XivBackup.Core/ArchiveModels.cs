namespace XivBackup.Core;

public sealed record ArchiveItem(string EntryName, string? SourcePath = null, byte[]? Content = null, bool Required = false, bool Store = false);
public sealed record EntryDigest(string Name, long Length, string Sha256);
public sealed record ArchiveWriteSummary(IReadOnlyList<string> EntryNames, IReadOnlyList<string> SkippedWarnings,
    IReadOnlyList<EntryDigest> Digests, string OutputFileName, bool Encrypted = false);
public sealed record ZipWriteResult(string Path, ArchiveWriteSummary Summary);
public interface IArchiveSource { Stream OpenRead(ArchiveItem item); }
public interface IZipVerifier { Task VerifyAsync(string path, IReadOnlyList<EntryDigest> expected, CancellationToken token); }
