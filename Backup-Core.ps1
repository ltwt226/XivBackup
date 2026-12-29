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
