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
        IncludeMods       = $true
        IncludePenumbra   = $true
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

    return $cfg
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
        IncludeMods       = [bool]$Config.IncludeMods
        IncludePenumbra   = [bool]$Config.IncludePenumbra
        IncludeJustBackup = [bool]$Config.IncludeJustBackup
        IncludeDalamud    = [bool]$Config.IncludeDalamud
    }

    $json = $toSave | ConvertTo-Json -Depth 4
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
        try {
            $allFiles = $stateDirInfo.GetFiles('*', [System.IO.SearchOption]::AllDirectories)
            foreach ($fi in $allFiles) {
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
                $Logger.Log('WARN', "Could not enumerate all files under '$stateDir': $($_.Exception.Message)")
            }
        }

        $collectionsDir = Join-Path $stateDir 'collections'
        if ([System.IO.Directory]::Exists($collectionsDir)) {
            $colDirInfo = New-Object System.IO.DirectoryInfo($collectionsDir)
            $colFiles = $colDirInfo.GetFiles('*.json', [System.IO.SearchOption]::TopDirectoryOnly)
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
