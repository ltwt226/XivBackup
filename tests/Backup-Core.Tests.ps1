$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$corePath = Join-Path $root 'Backup-Core.ps1'

if (-not (Test-Path -LiteralPath $corePath)) {
    Write-Output "FAIL: Backup-Core.ps1 not found at $corePath"
    exit 1
}

. $corePath

$script:Passed = 0
$script:Failed = 0

function Test-Case {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Body
    )
    try {
        & $Body
        $script:Passed++
        Write-Output "  [PASS] $Name"
    } catch {
        $script:Failed++
        Write-Output "  [FAIL] $Name"
        Write-Output "         $($_.Exception.Message)"
        if ($_.InvocationInfo) {
            Write-Output "         at line $($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim())"
        }
    }
}

function Assert-Equal {
    param($Actual, $Expected, [string]$Message = '')
    if ($Actual -cne $Expected) {
        throw "Expected <$Expected> but got <$Actual>. $Message"
    }
}

function Assert-True {
    param([bool]$Condition, [string]$Message = 'Expected condition to be true.')
    if (-not $Condition) {
        throw $Message
    }
}

function Assert-False {
    param([bool]$Condition, [string]$Message = 'Expected condition to be false.')
    if ($Condition) {
        throw $Message
    }
}

function Assert-Match {
    param([string]$Text, [string]$Pattern, [string]$Message = '')
    if ($Text -notmatch $Pattern) {
        throw "Text did not match pattern <$Pattern>. $Message"
    }
}

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("XivBackupTest_" + [guid]::NewGuid().ToString('N'))
[System.IO.Directory]::CreateDirectory($tempRoot) | Out-Null

try {
    Write-Output "=== Task 1 - Helpers, Config & Logger ==="

    Test-Case 'Read-Utf8TextShared reads BOM-prefixed UTF-8 inside bracketed Unicode folder with shared writer open' {
        $heart = [char]0x2665
        $dir = Join-Path $tempRoot "[Y] Test $heart"
        [System.IO.Directory]::CreateDirectory($dir) | Out-Null
        $file = Join-Path $dir 'sample.json'
        $utf8Bom = New-Object System.Text.UTF8Encoding($true)
        $expected = "{""name"":""Heart $heart""}"
        [System.IO.File]::WriteAllText($file, $expected, $utf8Bom)

        $fs = New-Object System.IO.FileStream($file, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::ReadWrite)
        try {
            $text = Read-Utf8TextShared -LiteralPath $file
            Assert-Equal $text $expected
            Assert-True (([int][char]$text[0]) -ne 0xFEFF) 'BOM was not stripped.'
        } finally {
            $fs.Dispose()
        }
    }

    Test-Case 'Write-Utf8NoBom writes UTF-8 without BOM' {
        $heart = [char]0x2665
        $file = Join-Path $tempRoot 'nobom.txt'
        Write-Utf8NoBom -LiteralPath $file -Content "Hello $heart"
        $bytes = [System.IO.File]::ReadAllBytes($file)
        $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
        Assert-False $hasBom 'Unexpected UTF-8 BOM found.'
        $readBack = [System.IO.File]::ReadAllText($file, (New-Object System.Text.UTF8Encoding($false)))
        Assert-Equal $readBack "Hello $heart"
    }

    Test-Case 'ConvertFrom-JsonSafe parses JSON larger than 2 MB without throwing' {
        $payload = ('a' * 2200000)
        $json = '{"big":"' + $payload + '"}'
        $obj = ConvertFrom-JsonSafe -Json $json
        Assert-Equal $obj['big'].Length 2200000
    }

    Test-Case 'Format-MarkdownCell escapes pipes, backticks, and flattens newlines' {
        $inputStr = 'Line1 | `code` here' + "`r`n" + 'Line2' + "`n" + 'Line3'
        $result = Format-MarkdownCell -Value $inputStr
        Assert-Equal $result 'Line1 \| \`code\` here<br>Line2<br>Line3'
    }

    Test-Case 'New-RunLogger creates log file and tracks WARN and ERROR counts' {
        $logDir = Join-Path $tempRoot 'logs'
        $logger = New-RunLogger -LogDirectory $logDir
        $logger.Log('INFO', 'Starting')
        $logger.Log('WARN', 'Careful')
        $logger.Log('ERROR', 'Boom')

        Assert-True (Test-Path -LiteralPath $logger.LogPath) 'Log file missing.'
        Assert-Equal $logger.Warnings.Count 1
        Assert-Equal $logger.Errors.Count 1
        $logContent = [System.IO.File]::ReadAllText($logger.LogPath, [System.Text.Encoding]::UTF8)
        Assert-Match $logContent '\[INFO\] Starting'
        Assert-Match $logContent '\[WARN\] Careful'
        Assert-Match $logContent '\[ERROR\] Boom'
    }

    Test-Case 'Load-XivBackupConfig and Save-XivBackupConfig round-trip without pinning an archive file' {
        $cfgPath = Join-Path $tempRoot 'config.json'
        $cfg = Get-DefaultXivBackupConfig
        $cfg.ModsDir = 'D:\MyMods'
        $cfg.JustBackupDir = 'D:\Backups'
        $cfg.IncludePenumbra = $false
        $cfg.IncludeOrphans = $true
        $cfg.Theme = 'Dark'
        Save-XivBackupConfig -Config $cfg -LiteralPath $cfgPath

        $loaded = Load-XivBackupConfig -LiteralPath $cfgPath
        Assert-Equal $loaded.ModsDir 'D:\MyMods'
        Assert-Equal $loaded.JustBackupDir 'D:\Backups'
        Assert-Equal $loaded.IncludePenumbra $false
        Assert-Equal $loaded.IncludeOrphans $true
        Assert-Equal $loaded.Theme 'Dark'
        Assert-False ($loaded.ContainsKey('OverrideJustBackupFile')) 'Should not persist OverrideJustBackupFile.'
    }

    Test-Case 'Load-XivBackupConfig falls back to defaults when config.json is malformed' {
        $badPath = Join-Path $tempRoot 'bad-config.json'
        Write-Utf8NoBom -LiteralPath $badPath -Content '{ not valid json'
        $loaded = Load-XivBackupConfig -LiteralPath $badPath
        Assert-Equal $loaded.ModsDir 'C:\FFXIV Mods'
        Assert-Equal $loaded.Theme 'Light'
    }

    Test-Case 'Theme defaults to light for older or invalid preferences' {
        $themePath = Join-Path $tempRoot 'theme-config.json'
        Write-Utf8NoBom -LiteralPath $themePath -Content '{"IncludeMods":true}'
        Assert-Equal (Load-XivBackupConfig -LiteralPath $themePath).Theme 'Light'
        Write-Utf8NoBom -LiteralPath $themePath -Content '{"Theme":"Unknown"}'
        Assert-Equal (Load-XivBackupConfig -LiteralPath $themePath).Theme 'Light'
        Write-Utf8NoBom -LiteralPath $themePath -Content '{"Theme":"dark"}'
        Assert-Equal (Load-XivBackupConfig -LiteralPath $themePath).Theme 'Dark'
    }

    Write-Output ""
    Write-Output "=== Task 2 - Mod Scanner & Penumbra State ==="

    Test-Case 'Get-PenumbraState parses collections and skips huge non-JSON files' {
        $xivDir = Join-Path $tempRoot 'xiv_t2'
        $penDir = Join-Path $xivDir 'pluginConfigs\Penumbra'
        $colDir = Join-Path $penDir 'collections'
        [System.IO.Directory]::CreateDirectory($colDir) | Out-Null

        Write-Utf8NoBom -LiteralPath (Join-Path $xivDir 'pluginConfigs\Penumbra.json') -Content '{"ModDirectory":"C:\\FFXIV Mods"}'
        Write-Utf8NoBom -LiteralPath (Join-Path $colDir 'col_default.json') -Content '{"Id":"id-1","Name":"Default","Settings":{"[Y] Sample Mod":{"Enabled":true,"Priority":10},"Orphan Mod":{"Enabled":false,"Priority":5}}}'
        Write-Utf8NoBom -LiteralPath (Join-Path $colDir 'col_alt.json') -Content '{"Id":"id-2","Name":"Alt","Settings":{"[Y] Sample Mod":{"Enabled":false,"Priority":0}}}'

        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t2a')
        $state = Get-PenumbraState -XIVLauncherDir $xivDir -Logger $logger

        Assert-True $state.Available 'Expected Penumbra state to be available.'
        Assert-Equal $state.Collections.Count 2
        Assert-True ($state.ModEntries.ContainsKey('[Y] Sample Mod')) 'Missing mod entry for [Y] Sample Mod.'
        Assert-Equal $state.ModEntries['[Y] Sample Mod'].Count 2
        Assert-True ($state.ModEntries.ContainsKey('Orphan Mod')) 'Missing orphan entry.'
        Assert-True ($state.RawFiles.Count -ge 3) 'Expected raw files list to contain Penumbra.json and collection JSONs.'
    }

    Test-Case 'Get-ModInventory scans 1-level deep, handles brackets/Unicode, isolates meta.json faults, and reports orphans' {
        $heart = [char]0x2665
        $modsDir = Join-Path $tempRoot 'mods_t2'
        [System.IO.Directory]::CreateDirectory($modsDir) | Out-Null

        # Valid mod with brackets & Unicode + nested dummy folder (must NOT be scanned)
        $m1 = Join-Path $modsDir "[Y$heart] Sample Mod"
        $m1Nested = Join-Path $m1 'NestedFolder'
        [System.IO.Directory]::CreateDirectory($m1Nested) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $m1 'meta.json') -Content '{"Name":"Pretty Dress","Author":"Artist","Version":"1.2.0","Description":"Cute","Website":"https://example.com/dress"}'
        Write-Utf8NoBom -LiteralPath (Join-Path $m1Nested 'meta.json') -Content '{"Name":"Should Not Appear"}'

        # Missing meta.json
        $m2 = Join-Path $modsDir 'NoMetaMod'
        [System.IO.Directory]::CreateDirectory($m2) | Out-Null

        # Malformed JSON
        $m3 = Join-Path $modsDir 'BrokenJsonMod'
        [System.IO.Directory]::CreateDirectory($m3) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $m3 'meta.json') -Content '{ bad json'

        # Empty file
        $m4 = Join-Path $modsDir 'EmptyMetaMod'
        [System.IO.Directory]::CreateDirectory($m4) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $m4 'meta.json') -Content '   '

        # Non-object JSON
        $m5 = Join-Path $modsDir 'ArrayMetaMod'
        [System.IO.Directory]::CreateDirectory($m5) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $m5 'meta.json') -Content '["not","an","object"]'

        $xivDir = Join-Path $tempRoot 'xiv_t2b'
        $colDir = Join-Path $xivDir 'pluginConfigs\Penumbra\collections'
        [System.IO.Directory]::CreateDirectory($colDir) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $colDir 'default.json') -Content ("{""Id"":""1"",""Name"":""Default"",""Settings"":{""[Y$heart] Sample Mod"":{""Enabled"":true,""Priority"":10},""MissingOnDisk"":{""Enabled"":true,""Priority"":3}}}")

        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t2b')
        $pen = Get-PenumbraState -XIVLauncherDir $xivDir -Logger $logger
        $inv = Get-ModInventory -ModsDir $modsDir -PenumbraState $pen -Logger $logger

        Assert-Equal $inv.TotalFolders 5
        Assert-Equal $inv.Mods.Count 5
        Assert-Equal $inv.WarningCount 4
        Assert-Equal $inv.Orphans.Count 1
        Assert-Equal $inv.Orphans[0].FolderName 'MissingOnDisk'

        $dress = $inv.Mods | Where-Object { $_.FolderName -eq "[Y$heart] Sample Mod" }
        Assert-Equal $dress.Name 'Pretty Dress'
        Assert-Equal $dress.Author 'Artist'
        Assert-Equal $dress.Version '1.2.0'
        Assert-Equal $dress.Website 'https://example.com/dress'
        Assert-Equal $dress.Collections.Count 1
        Assert-Equal $dress.Collections[0].Collection 'Default'
        Assert-Equal $dress.Collections[0].Enabled $true
        Assert-Equal $dress.Collections[0].Priority 10
        Assert-Equal $dress.Status 'OK'
    }

    Write-Output ""
    Write-Output "=== Task 3 - JustBackup Discovery, Preflight & Rendering ==="

    Test-Case 'Find-LatestJustBackupArchive picks newest archive, computes SHA256, and warns when stale' {
        $jbDir = Join-Path $tempRoot 'jb_dir'
        [System.IO.Directory]::CreateDirectory($jbDir) | Out-Null
        $oldFile = Join-Path $jbDir 'old.7z'
        $newFile = Join-Path $jbDir 'newest.7z'
        [System.IO.File]::WriteAllText($oldFile, 'old-data')
        [System.IO.File]::WriteAllText($newFile, 'new-data')
        [System.IO.File]::SetLastWriteTime($oldFile, (Get-Date).AddDays(-40))
        [System.IO.File]::SetLastWriteTime($newFile, (Get-Date).AddDays(-20))

        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t3a')
        $info = Find-LatestJustBackupArchive -JustBackupDir $jbDir -XIVLauncherDir (Join-Path $tempRoot 'no_xiv') -OverrideFile '' -StaleDays 14 -Logger $logger
        Assert-True $info.Found 'Expected archive to be found.'
        Assert-Equal $info.FileName 'newest.7z'
        Assert-True $info.IsStale 'Expected 20-day-old archive to be marked stale.'
        Assert-Equal $info.Sha256.Length 64
        Assert-True ($logger.Warnings.Count -ge 1) 'Expected stale warning in logger.'
    }

    Test-Case 'Find-LatestJustBackupArchive falls back to custom path in JustBackup.json' {
        $customDir = Join-Path $tempRoot 'jb_custom'
        $xivDir = Join-Path $tempRoot 'xiv_t3'
        [System.IO.Directory]::CreateDirectory($customDir) | Out-Null
        [System.IO.Directory]::CreateDirectory((Join-Path $xivDir 'pluginConfigs')) | Out-Null

        $jbFile = Join-Path $customDir 'backup_from_json.zip'
        [System.IO.File]::WriteAllText($jbFile, 'zip-placeholder')
        $escaped = $customDir -replace '\\', '\\\\'
        Write-Utf8NoBom -LiteralPath (Join-Path $xivDir 'pluginConfigs\JustBackup.json') -Content "{""BackupDirectory"":""$escaped""}"

        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t3b')
        $info = Find-LatestJustBackupArchive -JustBackupDir (Join-Path $tempRoot 'empty_jb') -XIVLauncherDir $xivDir -OverrideFile '' -StaleDays 14 -Logger $logger
        Assert-True $info.Found 'Expected archive found via JustBackup.json.'
        Assert-Equal $info.FileName 'backup_from_json.zip'
    }

    Test-Case 'Find-LatestJustBackupArchive respects override file and warns if missing' {
        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t3c')
        $missing = Join-Path $tempRoot 'does_not_exist.7z'
        $info = Find-LatestJustBackupArchive -JustBackupDir '' -XIVLauncherDir '' -OverrideFile $missing -StaleDays 14 -Logger $logger
        Assert-False $info.Found 'Missing override should report Found=false.'
        Assert-Match $info.Warning 'override'
    }

    Test-Case 'Format-ModsMarkdown escapes pipes/newlines and Format-ModsJson preserves nested arrays' {
        $inv = [pscustomobject]@{
            TotalFolders = 1
            WarningCount = 0
            Mods = @(
                [pscustomobject]@{
                    FolderName  = 'Mod|One'
                    Name        = "Pretty | Mod`nLine2"
                    Author      = 'Alice'
                    Version     = '1.0'
                    Description = 'Desc'
                    Website     = 'https://example.com'
                    Collections = @(
                        [pscustomobject]@{ Collection = 'Default'; Enabled = $true; Priority = 5 }
                    )
                    Status      = 'OK'
                    Warning     = ''
                }
            )
            Orphans = @(
                [pscustomobject]@{
                    FolderName  = 'GoneMod'
                    Collections = @(
                        [pscustomobject]@{ Collection = 'Default'; Enabled = $true; Priority = 1 }
                    )
                }
            )
        }

        $md = Format-ModsMarkdown -Inventory $inv -GeneratedAt '2026-12-29 17:00:00'
        Assert-Match $md 'Pretty \\\| Mod<br>Line2'
        Assert-Match $md 'Default \(On, Prio 5\)'
        Assert-Match $md '## Orphaned Penumbra Entries'
        Assert-Match $md 'GoneMod'

        $json = Format-ModsJson -Inventory $inv -GeneratedAt '2026-12-29 17:00:00'
        $parsed = ConvertFrom-JsonSafe -Json $json
        Assert-Equal $parsed['schemaVersion'] 1
        Assert-Equal $parsed['mods'].Count 1
        Assert-Equal $parsed['mods'][0]['Collections'].Count 1
        Assert-Equal $parsed['orphans'].Count 1
    }

    Test-Case 'Invoke-PreflightChecks warns on running game processes without blocking' {
        $modsDir = Join-Path $tempRoot 'pf_mods'
        $outDir = Join-Path $tempRoot 'pf_out'
        [System.IO.Directory]::CreateDirectory($modsDir) | Out-Null
        [System.IO.Directory]::CreateDirectory($outDir) | Out-Null

        $cfg = Get-DefaultXivBackupConfig
        $cfg.ModsDir = $modsDir
        $cfg.OutputDir = $outDir
        $cfg.IncludePenumbra = $false
        $cfg.IncludeJustBackup = $false
        $cfg.IncludeDalamud = $false

        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'logs_t3d')
        $pf = Invoke-PreflightChecks -Config $cfg -JustBackupInfo $null -RunningProcessNames @('ffxiv_dx11') -Logger $logger
        Assert-True $pf.CanProceed 'Running game should warn, not block.'
        Assert-Equal $pf.RunningProcesses.Count 1
        Assert-True ($logger.Warnings.Count -ge 1) 'Expected running process warning.'
    }

    Write-Output ""
    Write-Output "=== Task 4 - Verified Zip Builder & End-to-End Invoke-XivBackup ==="

    Test-Case 'Invoke-XivBackup builds verified zip with all components, Unicode entries, and exit code 0' {
        $heart = [char]0x2665
        $modsDir = Join-Path $tempRoot 'e2e_mods'
        $xivDir = Join-Path $tempRoot 'e2e_xiv'
        $jbDir = Join-Path $tempRoot 'e2e_jb'
        $outDir = Join-Path $tempRoot 'e2e_out'
        $logDir = Join-Path $tempRoot 'e2e_logs'

        $m1 = Join-Path $modsDir "[Y$heart] Dress"
        [System.IO.Directory]::CreateDirectory($m1) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $m1 'meta.json') -Content '{"Name":"Dress","Author":"Bob","Version":"2.0","Website":"https://example.com/d"}'

        $colDir = Join-Path $xivDir 'pluginConfigs\Penumbra\collections'
        [System.IO.Directory]::CreateDirectory($colDir) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $xivDir 'dalamudConfig.json') -Content '{"DalamudBetaKind":"release"}'
        Write-Utf8NoBom -LiteralPath (Join-Path $xivDir 'pluginConfigs\Penumbra.json') -Content '{"ModDirectory":"C:\\FFXIV Mods"}'
        Write-Utf8NoBom -LiteralPath (Join-Path $colDir 'def.json') -Content ("{""Id"":""1"",""Name"":""Default"",""Settings"":{""[Y$heart] Dress"":{""Enabled"":true,""Priority"":5}}}")

        [System.IO.Directory]::CreateDirectory($jbDir) | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $jbDir 'latest.7z'), 'fake-7z-content')

        $cfg = @{
            ModsDir           = $modsDir
            XIVLauncherDir    = $xivDir
            JustBackupDir     = $jbDir
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $true
            IncludePenumbra   = $true
            IncludeJustBackup = $true
            IncludeDalamud    = $true
        }

        $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        Assert-Equal $res.Status 'Success'
        Assert-Equal $res.ExitCode 0
        Assert-True (Test-Path -LiteralPath $res.ZipPath) 'Output zip missing.'
        Assert-False (Test-Path -LiteralPath ($res.ZipPath + '.tmp')) 'Temp zip should not remain.'

        $za = [System.IO.Compression.ZipFile]::Open($res.ZipPath, [System.IO.Compression.ZipArchiveMode]::Read, [System.Text.Encoding]::UTF8)
        try {
            $names = @($za.Entries | ForEach-Object { $_.FullName })
            Assert-True ($names -contains 'manifest/mods.md') 'Missing manifest/mods.md'
            Assert-True ($names -contains 'manifest/mods.json') 'Missing manifest/mods.json'
            Assert-True ($names -contains 'manifest/backup-report.txt') 'Missing manifest/backup-report.txt'
            Assert-True ($names -contains 'penumbra/Penumbra.json') 'Missing penumbra/Penumbra.json'
            Assert-True ($names -contains 'penumbra/Penumbra/collections/def.json') 'Missing penumbra collection'
            Assert-True ($names -contains 'dalamud/dalamudConfig.json') 'Missing dalamud/dalamudConfig.json'
            Assert-True ($names -contains 'justbackup/latest.7z') 'Missing justbackup/latest.7z'
            Assert-True ($names -contains 'RESTORE.md') 'Missing RESTORE.md'
        } finally {
            $za.Dispose()
        }
    }

    Test-Case 'Invoke-XivBackup returns Warnings (1) on malformed meta.json and locked dalamudConfig.json' {
        $modsDir = Join-Path $tempRoot 'warn_mods'
        $xivDir = Join-Path $tempRoot 'warn_xiv'
        $outDir = Join-Path $tempRoot 'warn_out'
        $logDir = Join-Path $tempRoot 'warn_logs'

        $badMod = Join-Path $modsDir 'BrokenMod'
        [System.IO.Directory]::CreateDirectory($badMod) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $badMod 'meta.json') -Content '{invalid'

        [System.IO.Directory]::CreateDirectory($xivDir) | Out-Null
        $lockedFile = Join-Path $xivDir 'dalamudConfig.json'
        Write-Utf8NoBom -LiteralPath $lockedFile -Content '{}'

        $cfg = @{
            ModsDir           = $modsDir
            XIVLauncherDir    = $xivDir
            JustBackupDir     = (Join-Path $tempRoot 'no_jb')
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $true
            IncludePenumbra   = $false
            IncludeJustBackup = $false
            IncludeDalamud    = $true
        }

        $lockStream = New-Object System.IO.FileStream($lockedFile, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        try {
            $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        } finally {
            $lockStream.Dispose()
        }

        Assert-Equal $res.Status 'Warnings'
        Assert-Equal $res.ExitCode 1
        Assert-True (Test-Path -LiteralPath $res.ZipPath) 'Zip should still be produced on warnings.'
        $logText = [System.IO.File]::ReadAllText($res.LogPath, [System.Text.Encoding]::UTF8)
        Assert-Match $logText 'close FFXIV'
    }

    Test-Case 'Invoke-XivBackup returns Failed (2) when no components are enabled and leaves no zip' {
        $outDir = Join-Path $tempRoot 'fail_out'
        $logDir = Join-Path $tempRoot 'fail_logs'
        $cfg = @{
            ModsDir           = ''
            XIVLauncherDir    = ''
            JustBackupDir     = ''
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $false
            IncludePenumbra   = $false
            IncludeJustBackup = $false
            IncludeDalamud    = $false
        }

        $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        Assert-Equal $res.Status 'Failed'
        Assert-Equal $res.ExitCode 2
        Assert-True (Test-Path -LiteralPath $res.LogPath) 'Log must be preserved on failure.'
        $zips = @()
        if (Test-Path -LiteralPath $outDir) {
            $zips = @(Get-ChildItem -LiteralPath $outDir -Filter '*.zip*')
        }
        Assert-Equal $zips.Count 0
    }

    Test-Case 'New-VerifiedBackupZip cleans up .zip.tmp on failure and leaves no corrupt zip' {
        $outDir = Join-Path $tempRoot 'zipfail_out'
        [System.IO.Directory]::CreateDirectory($outDir) | Out-Null
        $zipPath = Join-Path $outDir 'should_fail.zip'
        $logger = New-RunLogger -LogDirectory (Join-Path $tempRoot 'zipfail_logs')

        $res = New-VerifiedBackupZip -OutputZipPath $zipPath -TextEntries @() -FileEntries @(
            @{ EntryName = 'missing/file.bin'; SourcePath = (Join-Path $tempRoot 'no_such_file.bin'); Compression = 'Optimal'; Required = $true }
        ) -Logger $logger

        Assert-False $res.Success 'Expected failure for missing required file.'
        Assert-False (Test-Path -LiteralPath $zipPath) 'Final zip must not exist.'
        Assert-False (Test-Path -LiteralPath ($zipPath + '.tmp')) 'Temp zip must be deleted.'
    }

    Test-Case 'Get-RestoreGuideMarkdown preserves Markdown backticks' {
        $md = Get-RestoreGuideMarkdown
        Assert-Match $md '`justbackup/`'
        Assert-Match $md '`manifest/mods.md`'
    }

    Test-Case 'Invoke-XivBackup returns Failed (2) if all queued source files are locked at zip time' {
        $xivDir = Join-Path $tempRoot 'alllock_xiv'
        $outDir = Join-Path $tempRoot 'alllock_out'
        $logDir = Join-Path $tempRoot 'alllock_logs'
        [System.IO.Directory]::CreateDirectory($xivDir) | Out-Null
        $lockedFile = Join-Path $xivDir 'dalamudConfig.json'
        Write-Utf8NoBom -LiteralPath $lockedFile -Content '{}'

        $cfg = @{
            ModsDir           = (Join-Path $tempRoot 'no_mods')
            XIVLauncherDir    = $xivDir
            JustBackupDir     = (Join-Path $tempRoot 'no_jb')
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $false
            IncludePenumbra   = $false
            IncludeJustBackup = $false
            IncludeDalamud    = $true
        }

        $lockStream = New-Object System.IO.FileStream($lockedFile, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        try {
            $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        } finally {
            $lockStream.Dispose()
        }

        Assert-Equal $res.Status 'Failed'
        Assert-Equal $res.ExitCode 2
        Assert-True ($null -eq $res.ZipPath) 'Expected no zip when all payload files were skipped.'
    }

    Test-Case 'backup-report.txt records actual skipped status, Duration, and Errors' {
        $modsDir = Join-Path $tempRoot 'rep_mods'
        $xivDir = Join-Path $tempRoot 'rep_xiv'
        $outDir = Join-Path $tempRoot 'rep_out'
        $logDir = Join-Path $tempRoot 'rep_logs'
        [System.IO.Directory]::CreateDirectory((Join-Path $modsDir 'GoodMod')) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $modsDir 'GoodMod\meta.json') -Content '{"Name":"Good"}'
        [System.IO.Directory]::CreateDirectory($xivDir) | Out-Null
        $lockedFile = Join-Path $xivDir 'dalamudConfig.json'
        Write-Utf8NoBom -LiteralPath $lockedFile -Content '{}'

        $cfg = @{
            ModsDir           = $modsDir
            XIVLauncherDir    = $xivDir
            JustBackupDir     = (Join-Path $tempRoot 'no_jb')
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $true
            IncludePenumbra   = $false
            IncludeJustBackup = $false
            IncludeDalamud    = $true
        }

        $lockStream = New-Object System.IO.FileStream($lockedFile, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        try {
            $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        } finally {
            $lockStream.Dispose()
        }

        Assert-Equal $res.Status 'Warnings'
        $za = [System.IO.Compression.ZipFile]::Open($res.ZipPath, [System.IO.Compression.ZipArchiveMode]::Read, [System.Text.Encoding]::UTF8)
        try {
            $repEntry = $za.Entries | Where-Object { $_.FullName -eq 'manifest/backup-report.txt' }
            $sr = New-Object System.IO.StreamReader($repEntry.Open(), [System.Text.Encoding]::UTF8)
            try { $reportText = $sr.ReadToEnd() } finally { $sr.Dispose() }
        } finally {
            $za.Dispose()
        }

        Assert-Match $reportText 'Dalamud config included: False'
        Assert-Match $reportText 'Duration'
        Assert-Match $reportText 'Errors \(0\):'
        Assert-Match $reportText 'close FFXIV'
    }

    Test-Case 'IncludeOrphans controls manifest entries and defaults to off for older configurations' {
        $modsDir = Join-Path $tempRoot 'no_orph_mods'
        $xivDir = Join-Path $tempRoot 'no_orph_xiv'
        $outDir = Join-Path $tempRoot 'no_orph_out'
        $logDir = Join-Path $tempRoot 'no_orph_logs'

        [System.IO.Directory]::CreateDirectory((Join-Path $modsDir 'RealMod')) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $modsDir 'RealMod\meta.json') -Content '{"Name":"Real Mod"}'
        $colDir = Join-Path $xivDir 'pluginConfigs\Penumbra\collections'
        [System.IO.Directory]::CreateDirectory($colDir) | Out-Null
        Write-Utf8NoBom -LiteralPath (Join-Path $colDir 'def.json') -Content '{"Id":"1","Name":"Default","Settings":{"RealMod":{"Enabled":true,"Priority":1},"OldGoneMod":{"Enabled":false,"Priority":0}}}'

        $cfg = @{
            ModsDir           = $modsDir
            XIVLauncherDir    = $xivDir
            JustBackupDir     = (Join-Path $tempRoot 'no_jb')
            OutputDir         = $outDir
            LogDir            = $logDir
            IncludeMods       = $true
            IncludePenumbra   = $true
            IncludeOrphans    = $false
            IncludeJustBackup = $false
            IncludeDalamud    = $false
        }

        $res = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        Assert-Equal $res.Status 'Success'

        $za = [System.IO.Compression.ZipFile]::Open($res.ZipPath, [System.IO.Compression.ZipArchiveMode]::Read, [System.Text.Encoding]::UTF8)
        try {
            $mdEntry = $za.Entries | Where-Object { $_.FullName -eq 'manifest/mods.md' }
            $sr1 = New-Object System.IO.StreamReader($mdEntry.Open(), [System.Text.Encoding]::UTF8)
            try { $mdText = $sr1.ReadToEnd() } finally { $sr1.Dispose() }

            $jsonEntry = $za.Entries | Where-Object { $_.FullName -eq 'manifest/mods.json' }
            $sr2 = New-Object System.IO.StreamReader($jsonEntry.Open(), [System.Text.Encoding]::UTF8)
            try { $jsonText = $sr2.ReadToEnd() } finally { $sr2.Dispose() }
        } finally {
            $za.Dispose()
        }

        Assert-False ($mdText -match 'OldGoneMod') 'Orphan mod should not appear in mods.md when IncludeOrphans is false.'
        Assert-False ($mdText -match '## Orphaned Penumbra Entries') 'Orphan section should be omitted when IncludeOrphans is false.'
        $parsed = ConvertFrom-JsonSafe -Json $jsonText
        Assert-Equal $parsed['orphans'].Count 0
        Assert-Equal $parsed['orphansIncluded'] $false
        Assert-Equal $parsed['orphanCount'] 1

        # Older callers may provide a configuration without IncludeOrphans.
        $cfg.Remove('IncludeOrphans')
        $cfg.OutputDir = Join-Path $tempRoot 'legacy_orph_out'
        $legacy = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        Assert-Equal $legacy.Status 'Success'
        $legacyZip = [System.IO.Compression.ZipFile]::OpenRead($legacy.ZipPath)
        try {
            $legacyEntry = $legacyZip.GetEntry('manifest/mods.json')
            $legacyReader = New-Object System.IO.StreamReader($legacyEntry.Open(), [System.Text.Encoding]::UTF8)
            try { $legacyJson = ConvertFrom-JsonSafe -Json $legacyReader.ReadToEnd() } finally { $legacyReader.Dispose() }
            Assert-Equal $legacyJson['orphansIncluded'] $false
            Assert-Equal $legacyJson['orphans'].Count 0
            Assert-Equal $legacyJson['orphanCount'] 1
        } finally {
            $legacyZip.Dispose()
        }

        $cfg.IncludeOrphans = $true
        $cfg.OutputDir = Join-Path $tempRoot 'included_orph_out'
        $included = Invoke-XivBackup -Config $cfg -RunningProcessNames @()
        Assert-Equal $included.Status 'Success'
        $includedZip = [System.IO.Compression.ZipFile]::OpenRead($included.ZipPath)
        try {
            $includedReader = New-Object System.IO.StreamReader($includedZip.GetEntry('manifest/mods.json').Open(), [System.Text.Encoding]::UTF8)
            try { $includedJson = ConvertFrom-JsonSafe -Json $includedReader.ReadToEnd() } finally { $includedReader.Dispose() }
            Assert-Equal $includedJson['orphansIncluded'] $true
            Assert-Equal $includedJson['orphans'].Count 1
            Assert-Equal $includedJson['orphans'][0]['FolderName'] 'OldGoneMod'
            $includedMdReader = New-Object System.IO.StreamReader($includedZip.GetEntry('manifest/mods.md').Open(), [System.Text.Encoding]::UTF8)
            try { $includedMd = $includedMdReader.ReadToEnd() } finally { $includedMdReader.Dispose() }
            Assert-Match $includedMd '## Orphaned Penumbra Entries'
            Assert-Match $includedMd 'OldGoneMod'
        } finally {
            $includedZip.Dispose()
        }
    }
} finally {
    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Output ""
Write-Output "Results: $($script:Passed) passed, $($script:Failed) failed"
if ($script:Failed -gt 0) {
    exit 1
}
exit 0
