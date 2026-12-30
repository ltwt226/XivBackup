using System.Text.Json;

namespace XivBackup.Core;

public static class ModInventory
{
    public static Inventory Scan(string modsDir, PenumbraState state, Action<string> warn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<ModEntry> mods = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        int warnings = 0;
        foreach (var dir in Directory.EnumerateDirectories(modsDir).OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folder = Path.GetFileName(dir);
            seen.Add(folder);
            string name = "", author = "", version = "", description = "", website = "", warning = "";
            try
            {
                using var stream = new FileStream(Path.Combine(dir, "meta.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var json = JsonDocument.Parse(stream);
                var root = json.RootElement;
                if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a metadata object");
                name = JsonFields.Text(root, "Name"); author = JsonFields.Text(root, "Author");
                version = JsonFields.Text(root, "Version"); description = JsonFields.Text(root, "Description");
                website = JsonFields.Text(root, "Website");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { warning = ex.Message; warnings++; warn($"Mod {folder}: {warning}"); }
            var collections = state.ModEntries.GetValueOrDefault(folder) ?? [];
            mods.Add(new(folder, string.IsNullOrWhiteSpace(name) ? folder : name, author, version, description, website,
                collections.OrderBy(c => c.Collection, StringComparer.Ordinal).ToArray(), warning.Length == 0 ? "OK" : "Warning", warning));
        }
        var orphans = state.ModEntries.Where(pair => !seen.Contains(pair.Key)).OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new OrphanEntry(pair.Key, pair.Value.OrderBy(c => c.Collection, StringComparer.Ordinal).ToArray())).ToArray();
        return new(mods, orphans, mods.Count, warnings);
    }
}
