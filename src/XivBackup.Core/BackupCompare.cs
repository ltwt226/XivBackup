using System.Text;
using System.Text.Json;

namespace XivBackup.Core;

public enum ModManifestState { Available, Missing, Invalid }

public sealed record MetadataChange(string Field, string Before, string After);

public enum CollectionChangeKind { Added, Removed, Updated }

public sealed record CollectionChange(string Collection, CollectionChangeKind Kind,
    bool? BeforeEnabled, bool? AfterEnabled, int? BeforePriority, int? AfterPriority);

public sealed record ModChange(string FolderName, IReadOnlyList<MetadataChange> Metadata,
    IReadOnlyList<CollectionChange> Collections);

public sealed record ModRename(string OldFolderName, string NewFolderName, bool Possible, ModEntry Backup,
    ModEntry Current, IReadOnlyList<MetadataChange> Metadata, IReadOnlyList<CollectionChange> Collections);

public sealed record BackupComparison(ModManifestState ManifestState, IReadOnlyList<string> Warnings,
    IReadOnlyList<ModEntry> Added, IReadOnlyList<ModEntry> Removed, IReadOnlyList<ModRename> Renamed,
    IReadOnlyList<ModChange> Changed, RestoreScope Scope)
{
    public bool RestoreAvailable => Scope.IsRestorable;
}

public static class BackupModManifest
{
    public static bool TryParse(string json, out IReadOnlyList<ModEntry> mods, out string error)
    {
        mods = [];
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "Mods manifest root must be an object.";
                return false;
            }
            if (root.TryGetProperty("schemaVersion", out var versionElement))
            {
                if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out int version) || version != 1)
                {
                    error = "Unsupported mods manifest schema version.";
                    return false;
                }
            }
            if (!root.TryGetProperty("mods", out var modsElement) || modsElement.ValueKind != JsonValueKind.Array)
            {
                error = "Mods manifest must contain a mods array.";
                return false;
            }
            var list = new List<ModEntry>();
            var folders = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in modsElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    error = "Invalid mod entry in mods manifest.";
                    return false;
                }
                if (!TryRequiredString(item, "FolderName", out string folder) || string.IsNullOrWhiteSpace(folder))
                {
                    error = "Mod entry is missing FolderName.";
                    return false;
                }
                if (!folders.Add(folder))
                {
                    error = $"Duplicate folder in mods manifest: {folder}";
                    return false;
                }
                if (!TryOptionalString(item, "Name", out string name) ||
                    !TryOptionalString(item, "Author", out string author) ||
                    !TryOptionalString(item, "Version", out string version) ||
                    !TryOptionalString(item, "Description", out string description) ||
                    !TryOptionalString(item, "Website", out string website) ||
                    !TryOptionalString(item, "Status", out string status) ||
                    !TryOptionalString(item, "Warning", out string warning))
                {
                    error = $"Invalid metadata field in mod entry: {folder}";
                    return false;
                }
                var collections = new List<CollectionEntry>();
                if (JsonFields.Get(item, "Collections") is { ValueKind: not JsonValueKind.Undefined } collectionsElement)
                {
                    if (collectionsElement.ValueKind != JsonValueKind.Array)
                    {
                        error = $"Collections must be an array for mod entry: {folder}";
                        return false;
                    }
                    foreach (var collectionElement in collectionsElement.EnumerateArray())
                    {
                        if (collectionElement.ValueKind != JsonValueKind.Object ||
                            !TryRequiredString(collectionElement, "Collection", out string collection) ||
                            collection.Length == 0)
                        {
                            error = $"Invalid collection entry for mod: {folder}";
                            return false;
                        }
                        var enabled = JsonFields.Get(collectionElement, "Enabled");
                        var priority = JsonFields.Get(collectionElement, "Priority");
                        if (enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                            priority.ValueKind != JsonValueKind.Number || !priority.TryGetInt32(out int priorityValue))
                        {
                            error = $"Invalid collection settings for mod: {folder}";
                            return false;
                        }
                        collections.Add(new CollectionEntry(collection, enabled.ValueKind == JsonValueKind.True, priorityValue));
                    }
                }
                list.Add(new ModEntry(folder, name, author, version, description, website, collections,
                    status.Length == 0 ? "OK" : status, warning));
            }
            mods = list;
            error = "";
            return true;
        }
        catch (JsonException ex)
        {
            error = "Invalid mods manifest JSON: " + ex.Message;
            return false;
        }
    }

    static bool TryRequiredString(JsonElement obj, string name, out string value)
    {
        var element = JsonFields.Get(obj, name);
        if (element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString() ?? "";
            return true;
        }
        value = "";
        return false;
    }

    static bool TryOptionalString(JsonElement obj, string name, out string value)
    {
        var element = JsonFields.Get(obj, name);
        if (element.ValueKind == JsonValueKind.Undefined || element.ValueKind == JsonValueKind.Null)
        {
            value = "";
            return true;
        }
        if (element.ValueKind == JsonValueKind.String)
        {
            value = element.GetString() ?? "";
            return true;
        }
        value = "";
        return false;
    }
}

public static class BackupComparer
{
    const string ManifestEntry = "manifest/mods.json";

    public static async Task<BackupComparison> CompareAsync(BackupArchive archive, string? modsDir,
        string? xivLauncherDir, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var warnings = new List<string>();
        var scope = RestorePathMapper.Map(archive.EntryNames);
        ModManifestState state;
        IReadOnlyList<ModEntry> backupMods = [];
        var manifestEntry = archive.FindEntry(ManifestEntry);
        if (manifestEntry is null)
        {
            state = ModManifestState.Missing;
            warnings.Add("This backup has no manifest/mods.json.");
        }
        else
        {
            string json;
            try
            {
                await using var stream = manifestEntry.Open();
                using var reader = new StreamReader(stream, Encoding.UTF8, true);
                json = await reader.ReadToEndAsync(token);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
            {
                state = ModManifestState.Invalid;
                warnings.Add("Cannot read manifest/mods.json: " + ex.Message);
                json = "";
            }
            if (warnings.Count == 0)
            {
                if (BackupModManifest.TryParse(json, out var parsed, out string error))
                {
                    state = ModManifestState.Available;
                    backupMods = parsed;
                }
                else
                {
                    state = ModManifestState.Invalid;
                    warnings.Add("Invalid manifest/mods.json: " + error);
                }
            }
            else state = ModManifestState.Invalid;
        }

        List<ModEntry> added = [], removed = [];
        List<ModChange> changed = [];
        List<ModRename> renamed = [];
        if (state == ModManifestState.Available)
        {
            var backupByFolder = backupMods.ToDictionary(m => m.FolderName, StringComparer.Ordinal);
            bool modsExists = !string.IsNullOrWhiteSpace(modsDir) && Directory.Exists(modsDir);
            bool launcherExists = !string.IsNullOrWhiteSpace(xivLauncherDir) && Directory.Exists(xivLauncherDir);
            var penumbra = new PenumbraState();
            if (!modsExists) warnings.Add($"Mods folder not found: {modsDir}");
            if (!launcherExists) warnings.Add($"XIVLauncher folder not found: {xivLauncherDir}");
            else if (modsExists) penumbra = PenumbraReader.Read(xivLauncherDir!, warnings.Add, token);
            IReadOnlyList<ModEntry> currentMods = [];
            if (modsExists)
            {
                token.ThrowIfCancellationRequested();
                currentMods = ModInventory.Scan(modsDir!, penumbra, warnings.Add, token).Mods;
            }
            var currentByFolder = currentMods.ToDictionary(m => m.FolderName, StringComparer.Ordinal);
            added.AddRange(currentByFolder.Values.Where(m => !backupByFolder.ContainsKey(m.FolderName)));
            removed.AddRange(backupByFolder.Values.Where(m => !currentByFolder.ContainsKey(m.FolderName)));
            foreach (string folder in backupByFolder.Keys
                .Where(currentByFolder.ContainsKey).OrderBy(f => f, StringComparer.Ordinal))
            {
                var metadata = DiffMetadata(backupByFolder[folder], currentByFolder[folder]);
                var collections = DiffCollections(backupByFolder[folder], currentByFolder[folder]);
                if (metadata.Count > 0 || collections.Count > 0)
                    changed.Add(new(folder, metadata, collections));
            }
            (renamed, added, removed) = PairRenames(removed, added);
            added.Sort((a, b) => string.CompareOrdinal(a.FolderName, b.FolderName));
            removed.Sort((a, b) => string.CompareOrdinal(a.FolderName, b.FolderName));
            renamed.Sort((a, b) => string.CompareOrdinal(a.NewFolderName, b.NewFolderName));
        }
        return new(state, warnings.ToArray(), added.ToArray(), removed.ToArray(), renamed.ToArray(),
            changed.ToArray(), scope);
    }

    static (List<ModRename> Renames, List<ModEntry> Added, List<ModEntry> Removed) PairRenames(
        List<ModEntry> removed, List<ModEntry> added)
    {
        var renames = new List<ModRename>();
        var pairedOld = new HashSet<string>(StringComparer.Ordinal);
        var pairedNew = new HashSet<string>(StringComparer.Ordinal);
        foreach (var removedGroup in Eligible(removed).GroupBy(m => (m.Name, m.Author, m.Version, m.Website))
                     .Where(g => !string.IsNullOrWhiteSpace(g.Key.Name) &&
                         (!string.IsNullOrWhiteSpace(g.Key.Author) || !string.IsNullOrWhiteSpace(g.Key.Version) ||
                          !string.IsNullOrWhiteSpace(g.Key.Website))))
        {
            var addedGroup = Eligible(added).GroupBy(m => (m.Name, m.Author, m.Version, m.Website))
                .FirstOrDefault(g => g.Key == removedGroup.Key);
            var oldList = removedGroup.ToList();
            var newList = addedGroup?.ToList() ?? [];
            if (oldList.Count == 1 && newList.Count == 1)
            {
                pairedOld.Add(oldList[0].FolderName);
                pairedNew.Add(newList[0].FolderName);
                renames.Add(CreateRename(oldList[0], newList[0], possible: false));
            }
        }
        foreach (var removedGroup in Eligible(removed).Where(m => !pairedOld.Contains(m.FolderName))
                     .GroupBy(m => (m.Name, m.Author, m.Website))
                     .Where(g => !string.IsNullOrWhiteSpace(g.Key.Name) &&
                         (!string.IsNullOrWhiteSpace(g.Key.Author) || !string.IsNullOrWhiteSpace(g.Key.Website))))
        {
            var oldList = removedGroup.Where(m => !pairedOld.Contains(m.FolderName)).ToList();
            if (oldList.Count != 1) continue;
            var newList = Eligible(added).Where(m => !pairedNew.Contains(m.FolderName))
                .Where(m => m.Name == oldList[0].Name && m.Author == oldList[0].Author && m.Website == oldList[0].Website)
                .ToList();
            if (newList.Count != 1) continue;
            pairedOld.Add(oldList[0].FolderName);
            pairedNew.Add(newList[0].FolderName);
            renames.Add(CreateRename(oldList[0], newList[0], possible: true));
        }
        return (renames, added.Where(m => !pairedNew.Contains(m.FolderName)).ToList(),
            removed.Where(m => !pairedOld.Contains(m.FolderName)).ToList());
    }

    static IEnumerable<ModEntry> Eligible(IEnumerable<ModEntry> mods) =>
        mods.Where(m => string.IsNullOrEmpty(m.Warning) && !string.IsNullOrWhiteSpace(m.Name));

    static ModRename CreateRename(ModEntry backup, ModEntry current, bool possible) =>
        new(backup.FolderName, current.FolderName, possible, backup, current,
            DiffMetadata(backup, current), DiffCollections(backup, current));

    static IReadOnlyList<MetadataChange> DiffMetadata(ModEntry backup, ModEntry current)
    {
        (string Field, string Before, string After)[] fields =
        [
            ("Name", backup.Name, current.Name),
            ("Author", backup.Author, current.Author),
            ("Version", backup.Version, current.Version),
            ("Description", backup.Description, current.Description),
            ("Website", backup.Website, current.Website)
        ];
        return fields.Where(f => !string.Equals(f.Before, f.After, StringComparison.Ordinal))
            .Select(f => new MetadataChange(f.Field, f.Before, f.After)).ToArray();
    }

    static IReadOnlyList<CollectionChange> DiffCollections(ModEntry backup, ModEntry current)
    {
        var before = ToCollectionMap(backup.Collections);
        var after = ToCollectionMap(current.Collections);
        var changes = new List<CollectionChange>();
        foreach (string name in before.Keys.Union(after.Keys, StringComparer.Ordinal)
                     .OrderBy(n => n, StringComparer.Ordinal))
        {
            bool hasBefore = before.TryGetValue(name, out var oldEntry);
            bool hasAfter = after.TryGetValue(name, out var newEntry);
            if (!hasBefore)
            {
                var added = newEntry!;
                changes.Add(new(name, CollectionChangeKind.Added, null, added.Enabled, null, added.Priority));
            }
            else if (!hasAfter)
            {
                var removed = oldEntry!;
                changes.Add(new(name, CollectionChangeKind.Removed, removed.Enabled, null, removed.Priority, null));
            }
            else
            {
                var oldValue = oldEntry!;
                var newValue = newEntry!;
                if (oldValue.Enabled != newValue.Enabled || oldValue.Priority != newValue.Priority)
                    changes.Add(new(name, CollectionChangeKind.Updated, oldValue.Enabled, newValue.Enabled,
                        oldValue.Priority, newValue.Priority));
            }
        }
        return changes;
    }

    static Dictionary<string, CollectionEntry> ToCollectionMap(IReadOnlyList<CollectionEntry> entries)
    {
        var map = new Dictionary<string, CollectionEntry>(StringComparer.Ordinal);
        foreach (var entry in entries) map[entry.Collection] = entry;
        return map;
    }
}
