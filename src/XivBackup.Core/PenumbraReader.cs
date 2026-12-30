using System.Text.Json;

namespace XivBackup.Core;

public static class PenumbraReader
{
    public static PenumbraState Read(string xivLauncherDir, Action<string> warn, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var state = new PenumbraState();
        var plugins = Path.Combine(xivLauncherDir, "pluginConfigs");
        var config = Path.Combine(plugins, "Penumbra.json");
        var dir = Path.Combine(plugins, "Penumbra");
        if (File.Exists(config)) state.RawFiles.Add(new(config, "Penumbra.json"));
        if (!Directory.Exists(dir))
        {
            if (!File.Exists(config)) warn($"Penumbra configuration not found under {plugins}");
            return state;
        }
        var pending = new Stack<string>();
        pending.Push(dir);
        while (pending.TryPop(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (var file in Directory.EnumerateFiles(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase) && new FileInfo(file).Length > 50 * 1024 * 1024)
                    { warn($"Skipping large non-JSON Penumbra file: {file}"); continue; }
                    state.RawFiles.Add(new(file, "Penumbra/" + Path.GetRelativePath(dir, file).Replace('\\', '/')));
                }
                foreach (var sub in Directory.EnumerateDirectories(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) pending.Push(sub);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { warn($"Cannot enumerate {current}: {ex.Message}"); }
        }
        var collections = Path.Combine(dir, "collections");
        if (!Directory.Exists(collections)) return state;
        string[] collectionFiles;
        try { collectionFiles = Directory.EnumerateFiles(collections, "*.json").Order(StringComparer.Ordinal).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { warn($"Cannot enumerate {collections}: {ex.Message}"); return state; }
        foreach (var file in collectionFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var json = JsonDocument.Parse(stream);
                if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected an object");
                var name = JsonFields.Text(json.RootElement, "Name");
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(file);
                var settings = JsonFields.Get(json.RootElement, "Settings");
                if (settings.ValueKind != JsonValueKind.Object) continue;
                foreach (var setting in settings.EnumerateObject())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (setting.Value.ValueKind != JsonValueKind.Object) continue;
                    if (!state.ModEntries.TryGetValue(setting.Name, out var entries)) state.ModEntries[setting.Name] = entries = [];
                    entries.Add(new(name, JsonFields.Bool(setting.Value, "Enabled"), JsonFields.Int(setting.Value, "Priority")));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            { warn($"Cannot read collection {file}: {ex.Message}"); }
        }
        return state;
    }
}
