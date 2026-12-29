namespace XivBackup.Core;

public sealed record PreflightResult(bool CanProceed, string? FatalReason, IReadOnlyList<string> Warnings);
public static class Preflight
{
    public static PreflightResult Check(BackupConfig config, JustBackupInfo? archive, IPreflightProbe probe)
    {
        List<string> warnings = [];
        if (!config.IncludeMods && !config.IncludePenumbra && !config.IncludeDalamud && !config.IncludeJustBackup)
            return new(false, "No components selected.", warnings);
        if (config.IncludeMods && !probe.DirectoryExists(config.ModsDir)) warnings.Add($"Mods folder not found: {config.ModsDir}");
        if ((config.IncludePenumbra || config.IncludeDalamud) && !probe.DirectoryExists(config.XIVLauncherDir))
            warnings.Add($"XIVLauncher folder not found: {config.XIVLauncherDir}");
        if (string.IsNullOrWhiteSpace(config.OutputDir)) return new(false, "Output folder is empty.", warnings);
        try
        {
            if (!probe.DirectoryExists(config.OutputDir)) probe.CreateDirectory(config.OutputDir);
            if (!probe.CanWriteDirectory(config.OutputDir)) return new(false, "Output folder is not writable.", warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { return new(false, $"Output folder is not writable: {ex.Message}", warnings); }
        var space = probe.AvailableBytes(config.OutputDir);
        if (space is null) warnings.Add("Unable to determine available disk space.");
        else if (space < 50L * 1024 * 1024 + (archive?.SizeBytes ?? 0))
            return new(false, "Insufficient free disk space.", warnings);
        foreach (var process in probe.RunningProcessNames().Where(p => p.Equals("ffxiv_dx11", StringComparison.OrdinalIgnoreCase) || p.Equals("XIVLauncher", StringComparison.OrdinalIgnoreCase)))
            warnings.Add($"{process} is running. Live configuration files may be changing.");
        return new(true, null, warnings);
    }
}
