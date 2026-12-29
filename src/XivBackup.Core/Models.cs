namespace XivBackup.Core;

public sealed record CollectionEntry(string Collection, bool Enabled, int Priority);
public sealed record RawFile(string SourcePath, string RelativePath);
public sealed class PenumbraState
{
    public List<RawFile> RawFiles { get; } = [];
    public Dictionary<string, List<CollectionEntry>> ModEntries { get; } = new(StringComparer.Ordinal);
}
public sealed record ModEntry(string FolderName, string Name, string Author, string Version,
    string Description, string Website, IReadOnlyList<CollectionEntry> Collections, string Status, string Warning);
public sealed record OrphanEntry(string FolderName, IReadOnlyList<CollectionEntry> Collections);
public sealed record Inventory(IReadOnlyList<ModEntry> Mods, IReadOnlyList<OrphanEntry> Orphans, int TotalFolders, int WarningCount);
