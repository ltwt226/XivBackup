Add-Type -AssemblyName System.Web.Extensions
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:DefaultModsDir = 'C:\FFXIV Mods'
$script:DefaultXIVLauncherDir = Join-Path $env:APPDATA 'XIVLauncher'
$script:DefaultJustBackupDir = Join-Path $env:LOCALAPPDATA 'JustBackup'

function Read-Utf8TextShared {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$LiteralPath
    )

    $fs = $null
    $reader = $null
    try {
        $fs = New-Object System.IO.FileStream(
            $LiteralPath,
            [System.IO.FileMode]::Open,
            [System.IO.FileAccess]::Read,
            [System.IO.FileShare]::ReadWrite
        )
        $reader = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8, $true)
        $text = $reader.ReadToEnd()
        if ($text.Length -gt 0 -and ([int][char]$text[0]) -eq 0xFEFF) {
            $text = $text.Substring(1)
        }
        return $text
    } finally {
        if ($null -ne $reader) { $reader.Dispose() }
        elseif ($null -ne $fs) { $fs.Dispose() }
    }
}

function Write-Utf8NoBom {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$LiteralPath,

        [Parameter(Mandatory = $true)]
        [AllowEmptyString()]
        [string]$Content
    )

    $parent = [System.IO.Path]::GetDirectoryName($LiteralPath)
    if (-not [string]::IsNullOrEmpty($parent) -and -not [System.IO.Directory]::Exists($parent)) {
        [System.IO.Directory]::CreateDirectory($parent) | Out-Null
    }
    [System.IO.File]::WriteAllText($LiteralPath, $Content, $script:Utf8NoBom)
}

function ConvertFrom-JsonSafe {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [AllowEmptyString()]
        [string]$Json
    )

    $trimmed = $Json.Trim()
    if ($trimmed.Length -gt 0 -and ([int][char]$trimmed[0]) -eq 0xFEFF) {
        $trimmed = $trimmed.Substring(1).Trim()
    }
    if ([string]::IsNullOrEmpty($trimmed)) {
        throw [System.FormatException]::new('JSON content is empty.')
    }

    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $serializer.MaxJsonLength = 67108864
    $serializer.RecursionLimit = 256
    return $serializer.DeserializeObject($trimmed)
}

function Format-MarkdownCell {
    [CmdletBinding()]
    param(
        [AllowNull()]
        [AllowEmptyString()]
        [string]$Value
    )

    if ([string]::IsNullOrEmpty($Value)) {
        return ''
    }
    $s = $Value -replace "`r`n", '<br>'
    $s = $s -replace "`r", '<br>'
    $s = $s -replace "`n", '<br>'
    $s = $s -replace '\|', '\|'
    $s = $s -replace '`', '\`'
    return $s.Trim()
}

function New-RunLogger {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$LogDirectory,

        [scriptblock]$Callback = $null
    )

    if (-not [System.IO.Directory]::Exists($LogDirectory)) {
        [System.IO.Directory]::CreateDirectory($LogDirectory) | Out-Null
    }

    $stamp = (Get-Date).ToString('yyyy-MM-dd_HHmmss')
    $logPath = Join-Path $LogDirectory ("xivbackup-{0}.log" -f $stamp)
    $counter = 1
    while ([System.IO.File]::Exists($logPath)) {
        $logPath = Join-Path $LogDirectory ("xivbackup-{0}_{1}.log" -f $stamp, $counter)
        $counter++
    }

    Write-Utf8NoBom -LiteralPath $logPath -Content ''

    $logger = [pscustomobject]@{
        LogPath  = $logPath
        Entries  = (New-Object System.Collections.Generic.List[string])
        Warnings = (New-Object System.Collections.Generic.List[string])
        Errors   = (New-Object System.Collections.Generic.List[string])
        Callback = $Callback
    }

    $logger | Add-Member -MemberType ScriptMethod -Name Log -Value {
        param([string]$Level, [string]$Message)

        $lvl = $Level.ToUpperInvariant()
        $line = "[{0}] [{1}] {2}" -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'), $lvl, $Message
        $this.Entries.Add($line) | Out-Null
        if ($lvl -eq 'WARN') {
            $this.Warnings.Add($Message) | Out-Null
        } elseif ($lvl -eq 'ERROR') {
            $this.Errors.Add($Message) | Out-Null
        }

        try {
            $enc = New-Object System.Text.UTF8Encoding($false)
            [System.IO.File]::AppendAllText($this.LogPath, $line + [Environment]::NewLine, $enc)
        } catch {
            # Do not crash backup just because appending a log line failed
        }

        if ($null -ne $this.Callback) {
            try {
                & $this.Callback $line
            } catch {
                # UI callback failure must not abort backup
            }
        }
    }

    return $logger
}

function Get-DefaultXivBackupConfig {
    [CmdletBinding()]
    param()

    $baseDir = $PSScriptRoot
    if ([string]::IsNullOrEmpty($baseDir)) {
        $baseDir = (Get-Location).Path
    }

    return @{
        ModsDir           = $script:DefaultModsDir
        XIVLauncherDir    = $script:DefaultXIVLauncherDir
        JustBackupDir     = $script:DefaultJustBackupDir
        OutputDir         = (Join-Path $baseDir 'out')
        LogDir            = (Join-Path $baseDir 'logs')
        Theme             = 'Light'
        IncludeMods       = $true
        IncludePenumbra   = $true
        IncludeOrphans    = $false
        IncludeJustBackup = $true
        IncludeDalamud    = $true
    }
}

function Load-XivBackupConfig {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$LiteralPath,

        [object]$Logger = $null
    )

    $cfg = Get-DefaultXivBackupConfig
    if (-not [System.IO.File]::Exists($LiteralPath)) {
        return $cfg
    }

    try {
        $raw = Read-Utf8TextShared -LiteralPath $LiteralPath
        $parsed = ConvertFrom-JsonSafe -Json $raw
        if ($parsed -is [System.Collections.IDictionary]) {
            foreach ($key in @($cfg.Keys)) {
                if ($parsed.ContainsKey($key) -and $null -ne $parsed[$key]) {
                    $cfg[$key] = $parsed[$key]
                }
            }
        } elseif ($null -ne $Logger) {
            $Logger.Log('WARN', "Config file '$LiteralPath' is not a JSON object; using defaults.")
        }
    } catch {
        if ($null -ne $Logger) {
            $Logger.Log('WARN', "Failed to load config '$LiteralPath': $($_.Exception.Message). Using defaults.")
        }
    }

    $cfg.Theme = Resolve-XivBackupTheme -Theme ([string]$cfg.Theme)
    return $cfg
}

function Resolve-XivBackupTheme {
    param([string]$Theme)
    if ($Theme -eq 'Dark') { return 'Dark' }
    return 'Light'
}

function Save-XivBackupConfig {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Config,

        [Parameter(Mandatory = $true)]
        [string]$LiteralPath
    )

    $toSave = [ordered]@{
        ModsDir           = [string]$Config.ModsDir
        XIVLauncherDir    = [string]$Config.XIVLauncherDir
        JustBackupDir     = [string]$Config.JustBackupDir
        OutputDir         = [string]$Config.OutputDir
        LogDir            = [string]$Config.LogDir
        Theme             = (Resolve-XivBackupTheme -Theme ([string]$Config.Theme))
        IncludeMods       = [bool]$Config.IncludeMods
        IncludePenumbra   = [bool]$Config.IncludePenumbra
        IncludeOrphans    = $(if ($Config.ContainsKey('IncludeOrphans')) { [bool]$Config.IncludeOrphans } else { $false })
        IncludeJustBackup = [bool]$Config.IncludeJustBackup
        IncludeDalamud    = [bool]$Config.IncludeDalamud
    }

    $json = $toSave | ConvertTo-Json -Depth 8
    Write-Utf8NoBom -LiteralPath $LiteralPath -Content $json
}

function Get-DictionaryValue {
    param(
        [System.Collections.IDictionary]$Dict,
        [string]$Key,
        $Default = $null
    )

    if ($null -eq $Dict) { return $Default }
    if ($Dict.ContainsKey($Key)) { return $Dict[$Key] }
    foreach ($k in $Dict.Keys) {
        if ([string]::Equals([string]$k, $Key, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $Dict[$k]
        }
    }
    return $Default
}

function Get-PenumbraState {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$XIVLauncherDir,

        [object]$Logger = $null
    )

    $pluginConfigsDir = Join-Path $XIVLauncherDir 'pluginConfigs'
    $configFile = Join-Path $pluginConfigsDir 'Penumbra.json'
    $stateDir = Join-Path $pluginConfigsDir 'Penumbra'

    $hasConfig = [System.IO.File]::Exists($configFile)
    $hasStateDir = [System.IO.Directory]::Exists($stateDir)

    $collections = New-Object System.Collections.Generic.List[object]
    $modEntries = New-Object 'System.Collections.Generic.Dictionary[string,System.Collections.Generic.List[object]]' ([System.StringComparer]::Ordinal)
    $rawFiles = New-Object System.Collections.Generic.List[object]

    if (-not $hasConfig -and -not $hasStateDir) {
        if ($null -ne $Logger) {
            $Logger.Log('WARN', "Penumbra configuration not found under '$pluginConfigsDir'.")
        }
        return [pscustomobject]@{
            Available   = $false
            ConfigFile  = $null
            StateDir    = $null
            Collections = @()
            ModEntries  = $modEntries
            RawFiles    = @()
        }
    }

    if ($hasConfig) {
        $rawFiles.Add([pscustomobject]@{
            SourcePath   = $configFile
            RelativePath = 'Penumbra.json'
        }) | Out-Null
    }

    if ($hasStateDir) {
        $stateDirInfo = New-Object System.IO.DirectoryInfo($stateDir)
        $prefixLen = $stateDirInfo.FullName.TrimEnd('\', '/').Length + 1
        $dirStack = New-Object 'System.Collections.Generic.Stack[System.IO.DirectoryInfo]'
        $dirStack.Push($stateDirInfo)
        while ($dirStack.Count -gt 0) {
            $curDir = $dirStack.Pop()
            try {
                foreach ($fi in $curDir.GetFiles('*', [System.IO.SearchOption]::TopDirectoryOnly)) {
                    $ext = $fi.Extension.ToLowerInvariant()
                    if ($ext -ne '.json' -and $fi.Length -gt 52428800) {
                        if ($null -ne $Logger) {
                            $Logger.Log('WARN', "Skipping large non-JSON Penumbra file ($($fi.Length) bytes): $($fi.FullName)")
                        }
                        continue
                    }
                    $rel = $fi.FullName.Substring($prefixLen) -replace '\\', '/'
                    $rawFiles.Add([pscustomobject]@{
                        SourcePath   = $fi.FullName
                        RelativePath = "Penumbra/$rel"
                    }) | Out-Null
                }
            } catch {
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Could not enumerate files in '$($curDir.FullName)': $($_.Exception.Message)")
                }
            }
            try {
                foreach ($sub in $curDir.GetDirectories()) {
                    $dirStack.Push($sub)
                }
            } catch {
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Could not enumerate subdirectories in '$($curDir.FullName)': $($_.Exception.Message)")
                }
            }
        }

        $collectionsDir = Join-Path $stateDir 'collections'
        if ([System.IO.Directory]::Exists($collectionsDir)) {
            $colFiles = @()
            try {
                $colDirInfo = New-Object System.IO.DirectoryInfo($collectionsDir)
                $colFiles = $colDirInfo.GetFiles('*.json', [System.IO.SearchOption]::TopDirectoryOnly)
            } catch {
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Could not enumerate Penumbra collections folder '$collectionsDir': $($_.Exception.Message)")
                }
            }
            foreach ($cf in $colFiles) {
                try {
                    $raw = Read-Utf8TextShared -LiteralPath $cf.FullName
                    $parsed = ConvertFrom-JsonSafe -Json $raw
                    if (-not ($parsed -is [System.Collections.IDictionary])) {
                        if ($null -ne $Logger) {
                            $Logger.Log('WARN', "Penumbra collection file '$($cf.FullName)' is not a JSON object.")
                        }
                        continue
                    }

                    $colId = [string](Get-DictionaryValue -Dict $parsed -Key 'Id' -Default '')
                    $colName = [string](Get-DictionaryValue -Dict $parsed -Key 'Name' -Default $cf.BaseName)
                    if ([string]::IsNullOrWhiteSpace($colName)) {
                        $colName = $cf.BaseName
                    }

                    $collections.Add([pscustomobject]@{
                        Id       = $colId
                        Name     = $colName
                        FileName = $cf.Name
                    }) | Out-Null

                    $settings = Get-DictionaryValue -Dict $parsed -Key 'Settings' -Default $null
                    if ($settings -is [System.Collections.IDictionary]) {
                        foreach ($modKeyObj in $settings.Keys) {
                            $modKey = [string]$modKeyObj
                            $modSetting = $settings[$modKeyObj]
                            if (-not ($modSetting -is [System.Collections.IDictionary])) {
                                continue
                            }

                            $enabledVal = Get-DictionaryValue -Dict $modSetting -Key 'Enabled' -Default $false
                            $prioVal = Get-DictionaryValue -Dict $modSetting -Key 'Priority' -Default 0

                            if (-not $modEntries.ContainsKey($modKey)) {
                                $modEntries[$modKey] = New-Object System.Collections.Generic.List[object]
                            }
                            $modEntries[$modKey].Add([pscustomobject]@{
                                Collection = $colName
                                Enabled    = [bool]$enabledVal
                                Priority   = [int]$prioVal
                            }) | Out-Null
                        }
                    }
                } catch [System.IO.IOException] {
                    if ($null -ne $Logger) {
                        $Logger.Log('WARN', "Penumbra collection file is in use or unreadable (close FFXIV/XIVLauncher and retry): '$($cf.FullName)' - $($_.Exception.Message)")
                    }
                } catch [System.UnauthorizedAccessException] {
                    if ($null -ne $Logger) {
                        $Logger.Log('WARN', "Access denied reading Penumbra collection file '$($cf.FullName)': $($_.Exception.Message)")
                    }
                } catch {
                    if ($null -ne $Logger) {
                        $Logger.Log('WARN', "Failed to parse Penumbra collection file '$($cf.FullName)': $($_.Exception.Message)")
                    }
                }
            }
        }
    }

    return [pscustomobject]@{
        Available   = $true
        ConfigFile  = $(if ($hasConfig) { $configFile } else { $null })
        StateDir    = $(if ($hasStateDir) { $stateDir } else { $null })
        Collections = @($collections.ToArray())
        ModEntries  = $modEntries
        RawFiles    = @($rawFiles.ToArray())
    }
}

function Get-ModInventory {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$ModsDir,

        [object]$PenumbraState = $null,

        [object]$Logger = $null
    )

    $mods = New-Object System.Collections.Generic.List[object]
    $seenFolders = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::Ordinal)
    $warningCount = 0

    $dirInfo = New-Object System.IO.DirectoryInfo($ModsDir)
    $subDirs = $dirInfo.GetDirectories() | Sort-Object Name

    foreach ($subDir in $subDirs) {
        $folderName = $subDir.Name
        $seenFolders.Add($folderName) | Out-Null

        $metaPath = Join-Path $subDir.FullName 'meta.json'
        $name = ''
        $author = ''
        $version = ''
        $description = ''
        $website = ''
        $status = 'OK'
        $warning = ''

        if (-not [System.IO.File]::Exists($metaPath)) {
            $status = 'Warning'
            $warning = 'Missing meta.json'
            $warningCount++
            if ($null -ne $Logger) {
                $Logger.Log('WARN', "Mod '$folderName': $warning")
            }
        } else {
            try {
                $raw = Read-Utf8TextShared -LiteralPath $metaPath
                $parsed = ConvertFrom-JsonSafe -Json $raw
                if (-not ($parsed -is [System.Collections.IDictionary])) {
                    throw [System.FormatException]::new('meta.json root value is not a JSON object.')
                }

                $name = [string](Get-DictionaryValue -Dict $parsed -Key 'Name' -Default '')
                $author = [string](Get-DictionaryValue -Dict $parsed -Key 'Author' -Default '')
                $version = [string](Get-DictionaryValue -Dict $parsed -Key 'Version' -Default '')
                $description = [string](Get-DictionaryValue -Dict $parsed -Key 'Description' -Default '')
                $website = [string](Get-DictionaryValue -Dict $parsed -Key 'Website' -Default '')
            } catch [System.IO.IOException] {
                $status = 'Warning'
                $warning = "IO error reading meta.json: $($_.Exception.Message)"
                $warningCount++
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Mod '$folderName': $warning")
                }
            } catch [System.UnauthorizedAccessException] {
                $status = 'Warning'
                $warning = "Access denied reading meta.json: $($_.Exception.Message)"
                $warningCount++
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Mod '$folderName': $warning")
                }
            } catch {
                $status = 'Warning'
                $warning = "Malformed meta.json: $($_.Exception.Message)"
                $warningCount++
                if ($null -ne $Logger) {
                    $Logger.Log('WARN', "Mod '$folderName': $warning")
                }
            }
        }

        if ([string]::IsNullOrWhiteSpace($name)) {
            $name = $folderName
        }

        $colEntries = @()
        if ($null -ne $PenumbraState -and $null -ne $PenumbraState.ModEntries -and $PenumbraState.ModEntries.ContainsKey($folderName)) {
            $colEntries = @($PenumbraState.ModEntries[$folderName].ToArray() | Sort-Object Collection)
        }

        $mods.Add([pscustomobject]@{
            FolderName  = $folderName
            Name        = $name
            Author      = $author
            Version     = $version
            Description = $description
            Website     = $website
            Collections = @($colEntries)
            Status      = $status
            Warning     = $warning
        }) | Out-Null
    }

    $orphans = New-Object System.Collections.Generic.List[object]
    if ($null -ne $PenumbraState -and $null -ne $PenumbraState.ModEntries) {
        foreach ($key in ($PenumbraState.ModEntries.Keys | Sort-Object)) {
            if (-not $seenFolders.Contains($key)) {
                $orphans.Add([pscustomobject]@{
                    FolderName  = $key
                    Collections = @($PenumbraState.ModEntries[$key].ToArray() | Sort-Object Collection)
                }) | Out-Null
            }
        }
    }

    return [pscustomobject]@{
        Mods         = @($mods.ToArray())
        Orphans      = @($orphans.ToArray())
        TotalFolders = $mods.Count
        WarningCount = $warningCount
    }
}

function Get-FileSha256Shared {
    param([Parameter(Mandatory = $true)][string]$LiteralPath)

    $fs = $null
    $sha = $null
    try {
        $fs = New-Object System.IO.FileStream(
            $LiteralPath,
            [System.IO.FileMode]::Open,
            [System.IO.FileAccess]::Read,
            [System.IO.FileShare]::ReadWrite
        )
        $sha = [System.Security.Cryptography.SHA256]::Create()
        $hashBytes = $sha.ComputeHash($fs)
        return ([System.BitConverter]::ToString($hashBytes) -replace '-', '').ToLowerInvariant()
    } finally {
        if ($null -ne $sha) { $sha.Dispose() }
        if ($null -ne $fs) { $fs.Dispose() }
    }
}

function Find-LatestJustBackupArchive {
    [CmdletBinding()]
    param(
        [AllowEmptyString()][string]$JustBackupDir = '',
        [AllowEmptyString()][string]$XIVLauncherDir = '',
        [AllowEmptyString()][string]$OverrideFile = '',
        [int]$StaleDays = 14,
        [object]$Logger = $null
    )

    $result = [pscustomobject]@{
        Found         = $false
        Path          = $null
        FileName      = ''
        SizeBytes     = 0L
        LastWriteTime = $null
        AgeDays       = 0
        IsStale       = $false
        Sha256        = ''
        Warning       = ''
    }

    $chosenFile = $null

    if (-not [string]::IsNullOrWhiteSpace($OverrideFile)) {
        if ([System.IO.File]::Exists($OverrideFile)) {
            $chosenFile = New-Object System.IO.FileInfo($OverrideFile)
        } else {
            $msg = "Selected JustBackup override file was not found: '$OverrideFile'"
            $result.Warning = $msg
            if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
            return $result
        }
    } else {
        $searchDirs = New-Object System.Collections.Generic.List[string]
        if (-not [string]::IsNullOrWhiteSpace($JustBackupDir)) {
            $searchDirs.Add($JustBackupDir) | Out-Null
        }

        if (-not [string]::IsNullOrWhiteSpace($XIVLauncherDir)) {
            $jbConfigPath = Join-Path $XIVLauncherDir 'pluginConfigs\JustBackup.json'
            if ([System.IO.File]::Exists($jbConfigPath)) {
                try {
                    $jbCfgRaw = Read-Utf8TextShared -LiteralPath $jbConfigPath
                    $jbCfg = ConvertFrom-JsonSafe -Json $jbCfgRaw
                    if ($jbCfg -is [System.Collections.IDictionary]) {
                        foreach ($prop in @('BackupDirectory', 'BackupPath', 'OutputDirectory', 'Folder', 'Path')) {
                            $candidate = [string](Get-DictionaryValue -Dict $jbCfg -Key $prop -Default '')
                            if (-not [string]::IsNullOrWhiteSpace($candidate) -and -not $searchDirs.Contains($candidate)) {
                                $searchDirs.Add($candidate) | Out-Null
                            }
                        }
                    }
                } catch {
                    if ($null -ne $Logger) {
                        $Logger.Log('WARN', "Could not parse JustBackup.json at '$jbConfigPath': $($_.Exception.Message)")
                    }
                }
            }
        }

        $candidates = New-Object System.Collections.Generic.List[System.IO.FileInfo]
        foreach ($dir in $searchDirs) {
            if ([System.IO.Directory]::Exists($dir)) {
                try {
                    $di = New-Object System.IO.DirectoryInfo($dir)
                    foreach ($fi in $di.GetFiles('*', [System.IO.SearchOption]::TopDirectoryOnly)) {
                        $ext = $fi.Extension.ToLowerInvariant()
                        if ($ext -eq '.7z' -or $ext -eq '.zip') {
                            $candidates.Add($fi) | Out-Null
                        }
                    }
                } catch {
                    if ($null -ne $Logger) {
                        $Logger.Log('WARN', "Could not scan JustBackup folder '$dir': $($_.Exception.Message)")
                    }
                }
            }
        }

        if ($candidates.Count -eq 0) {
            $checked = ($searchDirs -join '; ')
            $msg = "No JustBackup archive (.7z/.zip) found in searched folder(s): $checked"
            $result.Warning = $msg
            if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
            return $result
        }

        $chosenFile = $candidates | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    }

    if ($chosenFile.Length -le 0) {
        $msg = "JustBackup archive '$($chosenFile.FullName)' is empty (0 bytes)."
        $result.Warning = $msg
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
        return $result
    }

    $sha256 = ''
    try {
        $sha256 = Get-FileSha256Shared -LiteralPath $chosenFile.FullName
    } catch {
        $msg = "Could not read/hash JustBackup archive '$($chosenFile.FullName)': $($_.Exception.Message)"
        $result.Warning = $msg
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
        return $result
    }

    $ageDays = [int][Math]::Floor(((Get-Date) - $chosenFile.LastWriteTime).TotalDays)
    if ($ageDays -lt 0) { $ageDays = 0 }
    $isStale = ($ageDays -gt $StaleDays)

    $result.Found = $true
    $result.Path = $chosenFile.FullName
    $result.FileName = $chosenFile.Name
    $result.SizeBytes = [long]$chosenFile.Length
    $result.LastWriteTime = $chosenFile.LastWriteTime
    $result.AgeDays = $ageDays
    $result.IsStale = $isStale
    $result.Sha256 = $sha256

    if ($isStale) {
        $msg = "Latest JustBackup archive '$($chosenFile.Name)' is $ageDays days old (threshold: $StaleDays days)."
        $result.Warning = $msg
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
    } elseif ($null -ne $Logger) {
        $Logger.Log('INFO', "Selected JustBackup archive: '$($chosenFile.FullName)' ($($chosenFile.Length) bytes, $ageDays day(s) old).")
    }

    return $result
}

function Invoke-PreflightChecks {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Config,

        [object]$JustBackupInfo = $null,

        [string[]]$RunningProcessNames = $null,

        [object]$Logger = $null
    )

    $warnings = New-Object System.Collections.Generic.List[string]
    $fatalReason = ''

    $anyEnabled = ([bool]$Config.IncludeMods -or [bool]$Config.IncludePenumbra -or [bool]$Config.IncludeJustBackup -or [bool]$Config.IncludeDalamud)
    if (-not $anyEnabled) {
        $fatalReason = 'No backup components are selected.'
        if ($null -ne $Logger) { $Logger.Log('ERROR', $fatalReason) }
        return [pscustomobject]@{
            CanProceed       = $false
            FatalReason      = $fatalReason
            RunningProcesses = @()
            Warnings         = @($warnings.ToArray())
            FreeSpaceBytes   = 0L
        }
    }

    if ([bool]$Config.IncludeMods -and -not [System.IO.Directory]::Exists([string]$Config.ModsDir)) {
        $msg = "Mods folder does not exist: '$($Config.ModsDir)'"
        $warnings.Add($msg) | Out-Null
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
    }

    if (([bool]$Config.IncludePenumbra -or [bool]$Config.IncludeDalamud) -and -not [System.IO.Directory]::Exists([string]$Config.XIVLauncherDir)) {
        $msg = "XIVLauncher folder does not exist: '$($Config.XIVLauncherDir)'"
        $warnings.Add($msg) | Out-Null
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
    }

    # Check output directory exists/can be created and is writable
    $outDir = [string]$Config.OutputDir
    if ([string]::IsNullOrWhiteSpace($outDir)) {
        $fatalReason = 'Output folder path is empty.'
        if ($null -ne $Logger) { $Logger.Log('ERROR', $fatalReason) }
        return [pscustomobject]@{
            CanProceed       = $false
            FatalReason      = $fatalReason
            RunningProcesses = @()
            Warnings         = @($warnings.ToArray())
            FreeSpaceBytes   = 0L
        }
    }

    try {
        if (-not [System.IO.Directory]::Exists($outDir)) {
            [System.IO.Directory]::CreateDirectory($outDir) | Out-Null
        }
        $probe = Join-Path $outDir (".xivbackup_write_test_" + [guid]::NewGuid().ToString('N'))
        [System.IO.File]::WriteAllText($probe, 'ok', $script:Utf8NoBom)
        [System.IO.File]::Delete($probe)
    } catch {
        $fatalReason = "Output folder '$outDir' is not writable: $($_.Exception.Message)"
        if ($null -ne $Logger) { $Logger.Log('ERROR', $fatalReason) }
        return [pscustomobject]@{
            CanProceed       = $false
            FatalReason      = $fatalReason
            RunningProcesses = @()
            Warnings         = @($warnings.ToArray())
            FreeSpaceBytes   = 0L
        }
    }

    # Free disk space check
    $freeBytes = 0L
    try {
        $rootPath = [System.IO.Path]::GetPathRoot([System.IO.Path]::GetFullPath($outDir))
        $driveInfo = New-Object System.IO.DriveInfo($rootPath)
        $freeBytes = [long]$driveInfo.AvailableFreeSpace
    } catch {
        $freeBytes = 0L
    }

    $requiredBytes = 52428800L # 50 MB baseline headroom
    if ($null -ne $JustBackupInfo -and $JustBackupInfo.Found) {
        $requiredBytes += [long]$JustBackupInfo.SizeBytes
    }
    if ($freeBytes -gt 0 -and $freeBytes -lt $requiredBytes) {
        $fatalReason = "Insufficient free disk space on output drive. Available: $freeBytes bytes, required: $requiredBytes bytes."
        if ($null -ne $Logger) { $Logger.Log('ERROR', $fatalReason) }
        return [pscustomobject]@{
            CanProceed       = $false
            FatalReason      = $fatalReason
            RunningProcesses = @()
            Warnings         = @($warnings.ToArray())
            FreeSpaceBytes   = $freeBytes
        }
    }

    # Detect running FFXIV / XIVLauncher (warning only, never blocks)
    $foundProcs = New-Object System.Collections.Generic.List[string]
    if ($null -ne $RunningProcessNames) {
        foreach ($p in $RunningProcessNames) {
            if ($p -in @('ffxiv_dx11', 'XIVLauncher')) {
                $foundProcs.Add($p) | Out-Null
            }
        }
    } else {
        foreach ($procName in @('ffxiv_dx11', 'XIVLauncher')) {
            try {
                $p = Get-Process -Name $procName -ErrorAction SilentlyContinue
                if ($null -ne $p) {
                    $foundProcs.Add($procName) | Out-Null
                }
            } catch {
                # Non-fatal if process query fails
            }
        }
    }

    if ($foundProcs.Count -gt 0) {
        $procList = ($foundProcs -join ', ')
        $msg = "Detected running process(es): $procList. Continuing backup, but live config files may be mid-write or temporarily locked."
        $warnings.Add($msg) | Out-Null
        if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
    }

    return [pscustomobject]@{
        CanProceed       = $true
        FatalReason      = ''
        RunningProcesses = @($foundProcs.ToArray())
        Warnings         = @($warnings.ToArray())
        FreeSpaceBytes   = $freeBytes
    }
}

function Format-CollectionSummary {
    param([array]$Collections)

    if ($null -eq $Collections -or $Collections.Count -eq 0) {
        return ''
    }
    $parts = New-Object System.Collections.Generic.List[string]
    foreach ($c in $Collections) {
        $state = $(if ($c.Enabled) { 'On' } else { 'Off' })
        $parts.Add("$($c.Collection) ($state, Prio $($c.Priority))") | Out-Null
    }
    return ($parts -join '; ')
}

function Format-ModsMarkdown {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Inventory,

        [Parameter(Mandatory = $true)]
        [string]$GeneratedAt,

        [bool]$IncludeOrphans = $true
    )

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('# FFXIV Mod Inventory')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("- **Generated:** $GeneratedAt")
    [void]$sb.AppendLine("- **Total mod folders:** $($Inventory.TotalFolders)")
    [void]$sb.AppendLine("- **Warnings:** $($Inventory.WarningCount)")
    if ($IncludeOrphans) {
        [void]$sb.AppendLine("- **Orphaned Penumbra entries:** $($Inventory.Orphans.Count)")
    } else {
        [void]$sb.AppendLine("- **Orphaned Penumbra entries:** $($Inventory.Orphans.Count) (excluded)")
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Name | Exact Folder | Author | Version | Website | Penumbra Collections | Status |')
    [void]$sb.AppendLine('| --- | --- | --- | --- | --- | --- | --- |')

    foreach ($mod in $Inventory.Mods) {
        $nameCell = Format-MarkdownCell -Value $mod.Name
        $folderCell = Format-MarkdownCell -Value $mod.FolderName
        $authorCell = Format-MarkdownCell -Value $mod.Author
        $verCell = Format-MarkdownCell -Value $mod.Version
        $webCell = Format-MarkdownCell -Value $mod.Website
        $colCell = Format-MarkdownCell -Value (Format-CollectionSummary -Collections $mod.Collections)
        $statusText = $mod.Status
        if (-not [string]::IsNullOrWhiteSpace($mod.Warning)) {
            $statusText = "$($mod.Status): $($mod.Warning)"
        }
        $statusCell = Format-MarkdownCell -Value $statusText
        [void]$sb.AppendLine("| $nameCell | $folderCell | $authorCell | $verCell | $webCell | $colCell | $statusCell |")
    }

    if ($IncludeOrphans -and $Inventory.Orphans.Count -gt 0) {
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('## Orphaned Penumbra Entries')
        [void]$sb.AppendLine('These folder names appear in Penumbra collection JSONs but were not found on disk:')
        [void]$sb.AppendLine('')
        [void]$sb.AppendLine('| Exact Folder | Penumbra Collections |')
        [void]$sb.AppendLine('| --- | --- |')
        foreach ($orphan in $Inventory.Orphans) {
            $folderCell = Format-MarkdownCell -Value $orphan.FolderName
            $colCell = Format-MarkdownCell -Value (Format-CollectionSummary -Collections $orphan.Collections)
            [void]$sb.AppendLine("| $folderCell | $colCell |")
        }
    }

    return $sb.ToString()
}

function Format-ModsJson {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [psobject]$Inventory,

        [Parameter(Mandatory = $true)]
        [string]$GeneratedAt,

        [bool]$IncludeOrphans = $true
    )

    $orphanList = @()
    if ($IncludeOrphans) {
        $orphanList = @($Inventory.Orphans)
    }

    $payload = [ordered]@{
        schemaVersion   = 1
        generatedAt     = $GeneratedAt
        totalFolders    = [int]$Inventory.TotalFolders
        warningCount    = [int]$Inventory.WarningCount
        orphansIncluded = [bool]$IncludeOrphans
        orphanCount     = [int]$Inventory.Orphans.Count
        mods            = @($Inventory.Mods)
        orphans         = @($orphanList)
    }

    return ($payload | ConvertTo-Json -Depth 8)
}

function Format-BackupReport {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Summary
    )

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('XivBackup Report')
    [void]$sb.AppendLine('================')
    [void]$sb.AppendLine("Generated: $($Summary.GeneratedAt)")
    if ($Summary.ContainsKey('DurationSeconds')) {
        [void]$sb.AppendLine("Duration (before final zip verification): $($Summary.DurationSeconds)s")
    }
    [void]$sb.AppendLine("Mods folder: $($Summary.ModsDir)")
    [void]$sb.AppendLine("XIVLauncher folder: $($Summary.XIVLauncherDir)")
    [void]$sb.AppendLine("Output archive: $($Summary.OutputZipName)")
    [void]$sb.AppendLine("Total mod folders scanned: $($Summary.TotalMods)")
    [void]$sb.AppendLine("Mod metadata warnings: $($Summary.ModWarnings)")
    [void]$sb.AppendLine("Orphaned Penumbra entries: $($Summary.OrphanCount)")
    [void]$sb.AppendLine("Penumbra files queued: $($Summary.PenumbraFileCount)")
    [void]$sb.AppendLine("Dalamud config included: $($Summary.DalamudIncluded)")
    [void]$sb.AppendLine('')

    if ($null -ne $Summary.JustBackupInfo -and $Summary.JustBackupInfo.Found) {
        $jb = $Summary.JustBackupInfo
        [void]$sb.AppendLine('JustBackup Archive:')
        [void]$sb.AppendLine("  File: $($jb.FileName)")
        [void]$sb.AppendLine("  Source: $($jb.Path)")
        [void]$sb.AppendLine("  Modified: $($jb.LastWriteTime)")
        [void]$sb.AppendLine("  Age (days): $($jb.AgeDays)")
        [void]$sb.AppendLine("  Size (bytes): $($jb.SizeBytes)")
        [void]$sb.AppendLine("  SHA-256: $($jb.Sha256)")
        if ($jb.FileName.ToLowerInvariant().EndsWith('.7z')) {
            [void]$sb.AppendLine('  Note: Internal .7z integrity was not verified by PowerShell 5.1/.NET 4.x.')
        }
    } else {
        [void]$sb.AppendLine('JustBackup Archive: Not included / not found')
    }

    [void]$sb.AppendLine('')
    [void]$sb.AppendLine("Warnings ($($Summary.Warnings.Count)):")
    if ($Summary.Warnings.Count -eq 0) {
        [void]$sb.AppendLine('  (none)')
    } else {
        foreach ($w in $Summary.Warnings) {
            [void]$sb.AppendLine("  - $w")
        }
    }

    [void]$sb.AppendLine('')
    $errList = $(if ($Summary.ContainsKey('Errors') -and $null -ne $Summary.Errors) { @($Summary.Errors) } else { @() })
    [void]$sb.AppendLine("Errors ($($errList.Count)):")
    if ($errList.Count -eq 0) {
        [void]$sb.AppendLine('  (none)')
    } else {
        foreach ($e in $errList) {
            [void]$sb.AppendLine("  - $e")
        }
    }

    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('Note: Post-write .zip payload verification results are recorded in the run log under logs\.')
    return $sb.ToString()
}

function Get-RestoreGuideMarkdown {
    [CmdletBinding()]
    param()

    return @'
# XivBackup Restore Guide

## 1. Restore FFXIV Game Settings & Plugin Configs (JustBackup)
If this archive includes a file under `justbackup/`, extract it first (usually with 7-Zip) and follow the official JustBackup guide:
https://github.com/NightmareXIV/JustBackup/blob/master/README.md#restoring-a-backup

- **Game config:** copy the backed-up game config folder contents into `Documents\My Games\FINAL FANTASY XIV - A Realm Reborn` and overwrite.
- **Plugin configs:** clear or back up `%appdata%\XIVLauncher\pluginConfigs`, then copy the backed-up `plugins` folder contents into `%appdata%\XIVLauncher\pluginConfigs`.

## 2. Restore Dalamud Config
1. Close FFXIV and XIVLauncher completely.
2. Copy `dalamud/dalamudConfig.json` into `%appdata%\XIVLauncher\dalamudConfig.json` and overwrite.

## 3. Restore Penumbra State
1. Close FFXIV and XIVLauncher completely.
2. Copy `penumbra/Penumbra.json` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra.json`.
3. Copy `penumbra/Penumbra/` into `%appdata%\XIVLauncher\pluginConfigs\Penumbra/`.

## 4. Re-download Mods (if rebuilding from scratch)
Open `manifest/mods.md` (or `manifest/mods.json`) to see each mod's real name, author, version, source link, and Penumbra collection/priority state.

**Important:** Penumbra links saved priorities and selected options to each mod's **exact folder name** in `C:\FFXIV Mods`. Restore or rename re-downloaded mod folders to match the `Exact Folder` column in `manifest/mods.md`.
'@
}

function Remove-TempFileSafe {
    param([string]$LiteralPath)
    if ([string]::IsNullOrEmpty($LiteralPath)) { return }
    try {
        if ([System.IO.File]::Exists($LiteralPath)) {
            [System.IO.File]::SetAttributes($LiteralPath, [System.IO.FileAttributes]::Normal)
            [System.IO.File]::Delete($LiteralPath)
        }
    } catch {
        # Never mask original fatal error during cleanup
    }
}

function New-VerifiedBackupZip {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [string]$OutputZipPath,

        [array]$TextEntries = @(),

        [array]$FileEntries = @(),

        [scriptblock]$ReportBuilder = $null,

        [bool]$RequirePayload = $false,

        [object]$Logger = $null
    )

    $tmpZipPath = $OutputZipPath + '.tmp'
    Remove-TempFileSafe -LiteralPath $tmpZipPath

    $outParent = [System.IO.Path]::GetDirectoryName($OutputZipPath)
    if (-not [string]::IsNullOrEmpty($outParent) -and -not [System.IO.Directory]::Exists($outParent)) {
        [System.IO.Directory]::CreateDirectory($outParent) | Out-Null
    }

    $zipStream = $null
    $archive = $null
    $verifyZip = $null
    $addedCount = 0
    $payloadAddedCount = 0
    $addedFileEntryNames = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::Ordinal)
    $committed = $false

    try {
        $zipStream = New-Object System.IO.FileStream(
            $tmpZipPath,
            [System.IO.FileMode]::CreateNew,
            [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None
        )
        $archive = New-Object System.IO.Compression.ZipArchive(
            $zipStream,
            [System.IO.Compression.ZipArchiveMode]::Create,
            $false,
            [System.Text.Encoding]::UTF8
        )

        foreach ($te in $TextEntries) {
            $entryName = ([string]$te.EntryName) -replace '\\', '/'
            $entry = $archive.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)
            $entryStream = $entry.Open()
            try {
                $bytes = $script:Utf8NoBom.GetBytes([string]$te.Content)
                $entryStream.Write($bytes, 0, $bytes.Length)
            } finally {
                $entryStream.Dispose()
            }
            $addedCount++
            if ($entryName -ne 'RESTORE.md' -and $entryName -ne 'manifest/backup-report.txt') {
                $payloadAddedCount++
            }
        }

        foreach ($fe in $FileEntries) {
            $entryName = ([string]$fe.EntryName) -replace '\\', '/'
            $srcPath = [string]$fe.SourcePath
            $compLevel = [System.IO.Compression.CompressionLevel]::Optimal
            if ($fe.Compression -eq 'NoCompression') {
                $compLevel = [System.IO.Compression.CompressionLevel]::NoCompression
            }
            $isRequired = [bool]($fe.Required -eq $true)

            $srcStream = $null
            try {
                $srcStream = New-Object System.IO.FileStream(
                    $srcPath,
                    [System.IO.FileMode]::Open,
                    [System.IO.FileAccess]::Read,
                    [System.IO.FileShare]::ReadWrite
                )
            } catch [System.IO.IOException] {
                $msg = "File is in use or unreadable (close FFXIV/XIVLauncher and retry): '$srcPath' - $($_.Exception.Message)"
                if ($isRequired) { throw $msg }
                if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
                continue
            } catch [System.UnauthorizedAccessException] {
                $msg = "Access denied reading '$srcPath' (close FFXIV/XIVLauncher or check permissions): $($_.Exception.Message)"
                if ($isRequired) { throw $msg }
                if ($null -ne $Logger) { $Logger.Log('WARN', $msg) }
                continue
            }

            try {
                $entry = $archive.CreateEntry($entryName, $compLevel)
                $entryStream = $entry.Open()
                try {
                    $srcStream.CopyTo($entryStream, 65536)
                } finally {
                    $entryStream.Dispose()
                }
                $addedCount++
                $payloadAddedCount++
                $addedFileEntryNames.Add($entryName) | Out-Null
            } finally {
                $srcStream.Dispose()
            }
        }

        if ($RequirePayload -and $payloadAddedCount -eq 0) {
            throw 'All backup payload files were skipped or failed to open; refusing to create an empty archive.'
        }

        if ($null -ne $ReportBuilder) {
            $reportContent = [string](& $ReportBuilder $addedFileEntryNames)
            $repEntry = $archive.CreateEntry('manifest/backup-report.txt', [System.IO.Compression.CompressionLevel]::Optimal)
            $repStream = $repEntry.Open()
            try {
                $repBytes = $script:Utf8NoBom.GetBytes($reportContent)
                $repStream.Write($repBytes, 0, $repBytes.Length)
            } finally {
                $repStream.Dispose()
            }
            $addedCount++
        }

        $archive.Dispose()
        $archive = $null
        $zipStream.Dispose()
        $zipStream = $null

        if ($addedCount -eq 0) {
            throw 'No entries were added to the backup archive.'
        }

        # Verify every entry payload by stream-reading it completely
        $verifyZip = [System.IO.Compression.ZipFile]::Open(
            $tmpZipPath,
            [System.IO.Compression.ZipArchiveMode]::Read,
            [System.Text.Encoding]::UTF8
        )
        $buffer = New-Object byte[] 65536
        $verifiedCount = 0
        try {
            foreach ($ve in $verifyZip.Entries) {
                $vs = $ve.Open()
                try {
                    while ($vs.Read($buffer, 0, $buffer.Length) -gt 0) { }
                } finally {
                    $vs.Dispose()
                }
                $verifiedCount++
            }
        } finally {
            $verifyZip.Dispose()
            $verifyZip = $null
        }

        if ($verifiedCount -ne $addedCount) {
            throw "Zip verification mismatch: expected $addedCount entries, verified $verifiedCount."
        }

        if ($null -ne $Logger) {
            $Logger.Log('INFO', "Verified backup archive integrity: $verifiedCount entry/entries read cleanly.")
        }

        if ([System.IO.File]::Exists($OutputZipPath)) {
            Remove-TempFileSafe -LiteralPath $OutputZipPath
        }
        [System.IO.File]::Move($tmpZipPath, $OutputZipPath)
        $committed = $true

        $finalInfo = New-Object System.IO.FileInfo($OutputZipPath)
        return [pscustomobject]@{
            Success      = $true
            ZipPath      = $OutputZipPath
            EntryCount   = $verifiedCount
            SizeBytes    = [long]$finalInfo.Length
            ErrorMessage = ''
        }
    } catch {
        $errMsg = $_.Exception.Message
        if ($null -ne $Logger) {
            $Logger.Log('ERROR', "Failed to build/verify zip archive '$OutputZipPath': $errMsg")
        }
        return [pscustomobject]@{
            Success      = $false
            ZipPath      = $null
            EntryCount   = 0
            SizeBytes    = 0L
            ErrorMessage = $errMsg
        }
    } finally {
        if ($null -ne $verifyZip) { try { $verifyZip.Dispose() } catch { } }
        if ($null -ne $archive) { try { $archive.Dispose() } catch { } }
        if ($null -ne $zipStream) { try { $zipStream.Dispose() } catch { } }
        if (-not $committed) {
            Remove-TempFileSafe -LiteralPath $tmpZipPath
        }
    }
}

function Invoke-XivBackup {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Config,

        [AllowEmptyString()]
        [string]$OverrideJustBackupFile = '',

        [string[]]$RunningProcessNames = $null,

        [scriptblock]$LogCallback = $null,

        [scriptblock]$ProgressCallback = $null
    )

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $logDir = [string]$Config.LogDir
    if ([string]::IsNullOrWhiteSpace($logDir)) {
        $baseDir = $PSScriptRoot
        if ([string]::IsNullOrEmpty($baseDir)) { $baseDir = (Get-Location).Path }
        $logDir = Join-Path $baseDir 'logs'
    }

    $logger = New-RunLogger -LogDirectory $logDir -Callback $LogCallback
    $logger.Log('INFO', 'Starting XivBackup run.')

    $reportProgress = {
        param([string]$Msg)
        if ($null -ne $ProgressCallback) {
            try { & $ProgressCallback $Msg } catch { }
        }
    }

    try {
        # Discover JustBackup early so preflight can check disk space against its size
        $justBackupInfo = $null
        if ([bool]$Config.IncludeJustBackup) {
            & $reportProgress 'Locating latest JustBackup archive...'
            $justBackupInfo = Find-LatestJustBackupArchive `
                -JustBackupDir ([string]$Config.JustBackupDir) `
                -XIVLauncherDir ([string]$Config.XIVLauncherDir) `
                -OverrideFile $OverrideJustBackupFile `
                -StaleDays 14 `
                -Logger $logger
        }

        & $reportProgress 'Running pre-flight checks...'
        $preflight = Invoke-PreflightChecks `
            -Config $Config `
            -JustBackupInfo $justBackupInfo `
            -RunningProcessNames $RunningProcessNames `
            -Logger $logger

        if (-not $preflight.CanProceed) {
            $sw.Stop()
            return [pscustomobject]@{
                Status          = 'Failed'
                ExitCode        = 2
                ZipPath         = $null
                LogPath         = $logger.LogPath
                WarningCount    = $logger.Warnings.Count
                ErrorCount      = $logger.Errors.Count
                SummaryMessage  = "Backup failed pre-flight checks: $($preflight.FatalReason)"
                DurationSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
                Stats           = @{}
            }
        }

        $generatedAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
        $stamp = (Get-Date).ToString('yyyy-MM-dd_HHmmss')
        $zipName = "FFXIV-Backup-$stamp.zip"
        $outputZipPath = Join-Path ([string]$Config.OutputDir) $zipName

        $textEntries = New-Object System.Collections.Generic.List[object]
        $fileEntries = New-Object System.Collections.Generic.List[object]

        # Penumbra state
        $penumbraState = $null
        if (([bool]$Config.IncludePenumbra -or [bool]$Config.IncludeMods) -and [System.IO.Directory]::Exists([string]$Config.XIVLauncherDir)) {
            & $reportProgress 'Reading Penumbra configuration and collections...'
            $penumbraState = Get-PenumbraState -XIVLauncherDir ([string]$Config.XIVLauncherDir) -Logger $logger
        }

        $penumbraFileCount = 0
        if ([bool]$Config.IncludePenumbra -and $null -ne $penumbraState -and $penumbraState.Available) {
            foreach ($rf in $penumbraState.RawFiles) {
                $fileEntries.Add(@{
                    EntryName   = "penumbra/$($rf.RelativePath)"
                    SourcePath  = $rf.SourcePath
                    Compression = 'Optimal'
                    Required    = $false
                }) | Out-Null
                $penumbraFileCount++
            }
        }

        # Mod inventory
        $inventory = $null
        $includeOrphans = $(if ($Config.ContainsKey('IncludeOrphans')) { [bool]$Config.IncludeOrphans } else { $false })
        if ([bool]$Config.IncludeMods -and [System.IO.Directory]::Exists([string]$Config.ModsDir)) {
            & $reportProgress 'Scanning mod folders and meta.json files...'
            $inventory = Get-ModInventory -ModsDir ([string]$Config.ModsDir) -PenumbraState $penumbraState -Logger $logger
            $textEntries.Add(@{
                EntryName = 'manifest/mods.md'
                Content   = (Format-ModsMarkdown -Inventory $inventory -GeneratedAt $generatedAt -IncludeOrphans $includeOrphans)
            }) | Out-Null
            $textEntries.Add(@{
                EntryName = 'manifest/mods.json'
                Content   = (Format-ModsJson -Inventory $inventory -GeneratedAt $generatedAt -IncludeOrphans $includeOrphans)
            }) | Out-Null
            $orphanNote = $(if ($includeOrphans) { 'included' } else { 'excluded' })
            $logger.Log('INFO', "Scanned $($inventory.TotalFolders) mod folder(s), $($inventory.WarningCount) warning(s), $($inventory.Orphans.Count) orphan(s) ($orphanNote).")
        }

        # Dalamud config
        $dalamudIncluded = $false
        if ([bool]$Config.IncludeDalamud -and [System.IO.Directory]::Exists([string]$Config.XIVLauncherDir)) {
            $dalamudPath = Join-Path ([string]$Config.XIVLauncherDir) 'dalamudConfig.json'
            if ([System.IO.File]::Exists($dalamudPath)) {
                $fileEntries.Add(@{
                    EntryName   = 'dalamud/dalamudConfig.json'
                    SourcePath  = $dalamudPath
                    Compression = 'Optimal'
                    Required    = $false
                }) | Out-Null
                $dalamudIncluded = $true
            } else {
                $logger.Log('WARN', "dalamudConfig.json not found at '$dalamudPath'.")
            }
        }

        # JustBackup archive
        $justBackupQueued = $false
        if ([bool]$Config.IncludeJustBackup -and $null -ne $justBackupInfo -and $justBackupInfo.Found) {
            $fileEntries.Add(@{
                EntryName   = "justbackup/$($justBackupInfo.FileName)"
                SourcePath  = $justBackupInfo.Path
                Compression = 'NoCompression'
                Required    = $false
            }) | Out-Null
            $justBackupQueued = $true
        }

        $hasAnyPayload = ($null -ne $inventory) -or ($penumbraFileCount -gt 0) -or $dalamudIncluded -or $justBackupQueued
        if (-not $hasAnyPayload) {
            $msg = 'No usable backup data was found across any selected component.'
            $logger.Log('ERROR', $msg)
            $sw.Stop()
            return [pscustomobject]@{
                Status          = 'Failed'
                ExitCode        = 2
                ZipPath         = $null
                LogPath         = $logger.LogPath
                WarningCount    = $logger.Warnings.Count
                ErrorCount      = $logger.Errors.Count
                SummaryMessage  = $msg
                DurationSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
                Stats           = @{}
            }
        }

        $summary = @{
            GeneratedAt       = $generatedAt
            DurationSeconds   = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
            ModsDir           = [string]$Config.ModsDir
            XIVLauncherDir    = [string]$Config.XIVLauncherDir
            OutputZipName     = $zipName
            TotalMods         = $(if ($null -ne $inventory) { $inventory.TotalFolders } else { 0 })
            ModWarnings       = $(if ($null -ne $inventory) { $inventory.WarningCount } else { 0 })
            OrphanCount       = $(if ($null -ne $inventory) { $inventory.Orphans.Count } else { 0 })
            PenumbraFileCount = $penumbraFileCount
            DalamudIncluded   = $dalamudIncluded
            JustBackupInfo    = $justBackupInfo
            Warnings          = @($logger.Warnings.ToArray())
            Errors            = @($logger.Errors.ToArray())
        }

        $textEntries.Add(@{
            EntryName = 'RESTORE.md'
            Content   = (Get-RestoreGuideMarkdown)
        }) | Out-Null

        $reportBuilder = {
            param($addedFileNames)
            $actualPenCount = 0
            $actualDalamud = $false
            $actualJb = $false
            foreach ($n in $addedFileNames) {
                if ($n.StartsWith('penumbra/')) { $actualPenCount++ }
                elseif ($n -eq 'dalamud/dalamudConfig.json') { $actualDalamud = $true }
                elseif ($n.StartsWith('justbackup/')) { $actualJb = $true }
            }
            $summary.DurationSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
            $summary.PenumbraFileCount = $actualPenCount
            $summary.DalamudIncluded = $actualDalamud
            if (-not $actualJb -and $null -ne $summary.JustBackupInfo) {
                $summary.JustBackupInfo = $null
            }
            $summary.Warnings = @($logger.Warnings.ToArray())
            $summary.Errors = @($logger.Errors.ToArray())
            return (Format-BackupReport -Summary $summary)
        }

        & $reportProgress "Creating and verifying $zipName..."
        $zipRes = New-VerifiedBackupZip `
            -OutputZipPath $outputZipPath `
            -TextEntries @($textEntries.ToArray()) `
            -FileEntries @($fileEntries.ToArray()) `
            -ReportBuilder $reportBuilder `
            -RequirePayload $true `
            -Logger $logger

        if (-not $zipRes.Success) {
            $sw.Stop()
            return [pscustomobject]@{
                Status          = 'Failed'
                ExitCode        = 2
                ZipPath         = $null
                LogPath         = $logger.LogPath
                WarningCount    = $logger.Warnings.Count
                ErrorCount      = $logger.Errors.Count
                SummaryMessage  = "Archive creation failed: $($zipRes.ErrorMessage)"
                DurationSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
                Stats           = $summary
            }
        }

        $sw.Stop()
        $dur = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
        $status = $(if ($logger.Warnings.Count -gt 0) { 'Warnings' } else { 'Success' })
        $exitCode = $(if ($logger.Warnings.Count -gt 0) { 1 } else { 0 })
        $sizeMb = [Math]::Round($zipRes.SizeBytes / 1MB, 2)
        $summaryMsg = "Created $zipName ($sizeMb MB, $($zipRes.EntryCount) entries) in ${dur}s with $($logger.Warnings.Count) warning(s)."
        $logger.Log('INFO', $summaryMsg)

        return [pscustomobject]@{
            Status          = $status
            ExitCode        = $exitCode
            ZipPath         = $zipRes.ZipPath
            LogPath         = $logger.LogPath
            WarningCount    = $logger.Warnings.Count
            ErrorCount      = $logger.Errors.Count
            SummaryMessage  = $summaryMsg
            DurationSeconds = $dur
            Stats           = $summary
        }
    } catch {
        $sw.Stop()
        $line = ''
        if ($_.InvocationInfo) {
            $line = " (line $($_.InvocationInfo.ScriptLineNumber))"
        }
        $msg = "Unexpected error${line}: $($_.Exception.Message)"
        $logger.Log('ERROR', $msg)
        return [pscustomobject]@{
            Status          = 'Failed'
            ExitCode        = 2
            ZipPath         = $null
            LogPath         = $logger.LogPath
            WarningCount    = $logger.Warnings.Count
            ErrorCount      = $logger.Errors.Count
            SummaryMessage  = $msg
            DurationSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
            Stats           = @{}
        }
    }
}
