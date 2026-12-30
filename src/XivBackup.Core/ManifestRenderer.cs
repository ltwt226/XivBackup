using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XivBackup.Core;

public static partial class ManifestRenderer
{
    static string Stamp(DateTime date) => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    static string Cell(string? s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\r\n", "<br>").Replace("\r", "<br>").Replace("\n", "<br>").Replace("|", "\\|").Replace("`", "\\`").Trim();
    static string Collections(IReadOnlyList<CollectionEntry> entries) =>
        string.Join("; ", entries.Select(c => $"{c.Collection} ({(c.Enabled ? "On" : "Off")}, Prio {c.Priority})"));

    public static string Json(Inventory inventory, DateTime generatedAt, bool includeOrphans) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = 1, generatedAt = Stamp(generatedAt), totalFolders = inventory.TotalFolders,
            warningCount = inventory.WarningCount, orphansIncluded = includeOrphans, orphanCount = inventory.Orphans.Count,
            mods = inventory.Mods, orphans = includeOrphans ? inventory.Orphans : Array.Empty<OrphanEntry>()
        }, new JsonSerializerOptions { WriteIndented = true });

    public static string Markdown(Inventory inventory, DateTime generatedAt, bool includeOrphans)
    {
        var b = new StringBuilder();
        b.AppendLine("# FFXIV Mod Inventory").AppendLine()
            .AppendLine($"- **Generated:** {Stamp(generatedAt)}")
            .AppendLine($"- **Total mod folders:** {inventory.TotalFolders}")
            .AppendLine($"- **Warnings:** {inventory.WarningCount}")
            .AppendLine($"- **Orphaned Penumbra entries:** {inventory.Orphans.Count}{(includeOrphans ? "" : " (excluded)")}")
            .AppendLine().AppendLine("| Name | Exact Folder | Author | Version | Website | Penumbra Collections | Status |")
            .AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
        foreach (var m in inventory.Mods)
        {
            var status = string.IsNullOrEmpty(m.Warning) ? m.Status : $"{m.Status}: {m.Warning}";
            b.AppendLine($"| {Cell(m.Name)} | {Cell(m.FolderName)} | {Cell(m.Author)} | {Cell(m.Version)} | {Cell(m.Website)} | {Cell(Collections(m.Collections))} | {Cell(status)} |");
        }
        if (includeOrphans && inventory.Orphans.Count > 0)
        {
            b.AppendLine().AppendLine("## Orphaned Penumbra Entries")
                .AppendLine("These folder names appear in Penumbra collection JSONs but were not found on disk:")
                .AppendLine().AppendLine("| Exact Folder | Penumbra Collections |").AppendLine("| --- | --- |");
            foreach (var o in inventory.Orphans) b.AppendLine($"| {Cell(o.FolderName)} | {Cell(Collections(o.Collections))} |");
        }
        return b.ToString();
    }
}
