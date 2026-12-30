using System.Globalization;
using System.Text;
using XivBackup.Core;

namespace XivBackup.App;

internal static class CompareTextFormatter
{
    static string Inv(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string FormatComparison(BackupComparison comparison, string backupName)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(backupName)) lines.Add("Backup: " + backupName);
        if (comparison.Warnings.Count > 0)
        {
            lines.Add($"Warnings ({comparison.Warnings.Count})");
            foreach (string warning in comparison.Warnings) lines.Add("  ! " + warning);
        }
        if (comparison.Scope.Errors.Count > 0)
        {
            lines.Add($"Restore unavailable ({comparison.Scope.Errors.Count})");
            foreach (string error in comparison.Scope.Errors) lines.Add("  ! " + error);
        }
        if (comparison.Warnings.Count > 0 || comparison.Scope.Errors.Count > 0) lines.Add("");

        if (comparison.ManifestState == ModManifestState.Available)
        {
            lines.Add($"Summary: {Inv(comparison.Added.Count)} added, {Inv(comparison.Removed.Count)} removed, " +
                $"{Inv(comparison.Renamed.Count)} renamed, {Inv(comparison.Changed.Count)} changed");
            if (comparison.Added.Count == 0 && comparison.Removed.Count == 0 &&
                comparison.Renamed.Count == 0 && comparison.Changed.Count == 0)
            {
                lines.Add("No differences between the backup manifest and the current mods.");
            }
            else
            {
                if (comparison.Added.Count > 0)
                {
                    lines.Add("");
                    lines.Add($"Added ({comparison.Added.Count})");
                    foreach (var mod in comparison.Added) lines.Add("  + " + FormatMod(mod));
                }
                if (comparison.Removed.Count > 0)
                {
                    lines.Add("");
                    lines.Add($"Removed ({comparison.Removed.Count})");
                    foreach (var mod in comparison.Removed) lines.Add("  - " + FormatMod(mod));
                }
                if (comparison.Renamed.Count > 0)
                {
                    lines.Add("");
                    lines.Add($"Renamed ({comparison.Renamed.Count})");
                    foreach (var rename in comparison.Renamed)
                    {
                        lines.Add(rename.Possible
                            ? $"  ? {rename.OldFolderName} -> {rename.NewFolderName} (possible rename)"
                            : $"  ~ {rename.OldFolderName} -> {rename.NewFolderName}");
                        AppendChanges(lines, rename.Metadata, rename.Collections, "    ");
                    }
                }
                if (comparison.Changed.Count > 0)
                {
                    lines.Add("");
                    lines.Add($"Changed ({comparison.Changed.Count})");
                    foreach (var change in comparison.Changed)
                    {
                        lines.Add("  " + change.FolderName);
                        AppendChanges(lines, change.Metadata, change.Collections, "    ");
                    }
                }
            }
        }
        else
        {
            lines.Add("Mod comparison unavailable.");
        }

        lines.Add("");
        lines.Add("Restore contents:");
        lines.Add($"  Penumbra files: {Inv(comparison.Scope.PenumbraFileCount)}");
        lines.Add($"  Dalamud config: {(comparison.Scope.IncludesDalamud ? "included" : "not included")}");
        lines.Add($"  Restore available: {(comparison.RestoreAvailable ? "yes" : "no")}");
        return string.Join(Environment.NewLine, lines);
    }

    static string FormatMod(ModEntry mod)
    {
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(mod.Name)) details.Add(mod.Name);
        if (!string.IsNullOrWhiteSpace(mod.Author)) details.Add(mod.Author);
        if (!string.IsNullOrWhiteSpace(mod.Version)) details.Add("v" + mod.Version);
        return details.Count == 0 ? mod.FolderName : $"{mod.FolderName} ({string.Join(", ", details)})";
    }

    static void AppendChanges(List<string> lines, IReadOnlyList<MetadataChange> metadata,
        IReadOnlyList<CollectionChange> collections, string indent)
    {
        foreach (var change in metadata)
            lines.Add($"{indent}{change.Field}: \"{change.Before}\" -> \"{change.After}\"");
        foreach (var change in collections)
        {
            switch (change.Kind)
            {
                case CollectionChangeKind.Added:
                    lines.Add($"{indent}Collection {change.Collection}: Added ({OnOff(change.AfterEnabled)}, " +
                        $"Priority {Inv(change.AfterPriority ?? 0)})");
                    break;
                case CollectionChangeKind.Removed:
                    lines.Add($"{indent}Collection {change.Collection}: Removed ({OnOff(change.BeforeEnabled)}, " +
                        $"Priority {Inv(change.BeforePriority ?? 0)})");
                    break;
                case CollectionChangeKind.Updated:
                    var parts = new List<string>();
                    if (change.BeforeEnabled != change.AfterEnabled)
                        parts.Add($"Enabled {OnOff(change.BeforeEnabled)} -> {OnOff(change.AfterEnabled)}");
                    if (change.BeforePriority != change.AfterPriority)
                        parts.Add($"Priority {Inv(change.BeforePriority ?? 0)} -> {Inv(change.AfterPriority ?? 0)}");
                    lines.Add($"{indent}Collection {change.Collection}: {string.Join("; ", parts)}");
                    break;
            }
        }
    }

    static string OnOff(bool? value) => value == true ? "On" : "Off";

    public static string FormatRestoreResult(RestoreResult result)
    {
        var lines = new List<string>();
        lines.Add(result.Outcome switch
        {
            RestoreOutcome.Success => "Restore complete.",
            RestoreOutcome.Canceled => "Restore canceled.",
            _ => "Restore failed."
        });
        if (result.Outcome == RestoreOutcome.Success)
        {
            lines.Add($"Files: {Inv(result.FilesAdded)} added, {Inv(result.FilesOverwritten)} overwritten, " +
                $"{Inv(result.FilesUnchanged)} unchanged.");
        }
        if (result.SnapshotPath is not null) lines.Add("Safety snapshot: " + result.SnapshotPath);
        if (result.RollbackAttempted)
            lines.Add("Rollback: " + (result.RollbackSucceeded ? "complete" : "incomplete"));
        if (result.Warnings.Count > 0)
        {
            lines.Add($"Warnings ({result.Warnings.Count})");
            foreach (string warning in result.Warnings) lines.Add("  ! " + warning);
        }
        if (result.Errors.Count > 0)
        {
            lines.Add($"Errors ({result.Errors.Count})");
            foreach (string error in result.Errors) lines.Add("  ! " + error);
        }
        if (!string.IsNullOrWhiteSpace(result.Summary)) lines.Add("Summary: " + result.Summary);
        return string.Join(Environment.NewLine, lines);
    }
}
