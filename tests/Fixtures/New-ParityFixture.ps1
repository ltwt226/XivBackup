param([Parameter(Mandatory = $true)][string]$Root)
$ErrorActionPreference = 'Stop'
$Root = [System.IO.Path]::GetFullPath($Root)
if ([System.IO.Directory]::Exists($Root) -and @([System.IO.Directory]::EnumerateFileSystemEntries($Root)).Count -gt 0) {
    throw 'Fixture root must be empty.'
}
[System.IO.Directory]::CreateDirectory($Root) | Out-Null
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repo 'Backup-Core.ps1')
$mods = Join-Path $Root 'mods'
$launcher = Join-Path $Root 'launcher'
$collections = Join-Path $launcher 'pluginConfigs\Penumbra\collections'
$jb = Join-Path $Root 'justbackup'
foreach ($dir in @($mods, $collections, $jb)) { [System.IO.Directory]::CreateDirectory($dir) | Out-Null }
$folder = '[{0}] Mod' -f [char]0x732B
[System.IO.Directory]::CreateDirectory((Join-Path $mods $folder)) | Out-Null
Write-Utf8NoBom (Join-Path $mods "$folder\meta.json") '{"Name":"Example | Mod","Author":"Author","Version":"1.0","Description":"Fixture","Website":"https://example.com"}'
Write-Utf8NoBom (Join-Path $collections 'default.json') ('{"Name":"Default","Settings":{"' + $folder + '":{"Enabled":true,"Priority":10},"Gone":{"Enabled":false,"Priority":0}}}')
Write-Utf8NoBom (Join-Path $launcher 'pluginConfigs\Penumbra.json') '{}'
Write-Utf8NoBom (Join-Path $launcher 'dalamudConfig.json') '{"test":true}'
Write-Utf8NoBom (Join-Path $jb 'fixture.zip') 'opaque fixture archive'
$cfg = Get-DefaultXivBackupConfig
$cfg.ModsDir = $mods
$cfg.XIVLauncherDir = $launcher
$cfg.JustBackupDir = $jb
$cfg.OutputDir = Join-Path $Root 'baseline-out'
$cfg.LogDir = Join-Path $Root 'baseline-logs'
$cfg.IncludeOrphans = $true
Write-Utf8NoBom (Join-Path $Root 'fixture-config.json') ($cfg | ConvertTo-Json -Depth 8)
$result = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
if ($result.Status -eq 'Failed' -or -not $result.ZipPath) { throw "Baseline failed: $($result.SummaryMessage)" }
Write-Utf8NoBom (Join-Path $Root 'baseline-archive.txt') $result.ZipPath
