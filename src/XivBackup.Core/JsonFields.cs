using System.Text.Json;

namespace XivBackup.Core;

internal static class JsonFields
{
    public static JsonElement Get(JsonElement obj, string name)
    {
        if (obj.ValueKind == JsonValueKind.Object)
            foreach (var p in obj.EnumerateObject())
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return default;
    }
    public static string Text(JsonElement obj, string name) =>
        Get(obj, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() ?? "" : "";
    public static bool Bool(JsonElement obj, string name) => Get(obj, name).ValueKind == JsonValueKind.True;
    public static int Int(JsonElement obj, string name) =>
        Get(obj, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out int n) ? n : 0;
}
