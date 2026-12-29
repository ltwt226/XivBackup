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
        Save-XivBackupConfig -Config $cfg -LiteralPath $cfgPath

        $loaded = Load-XivBackupConfig -LiteralPath $cfgPath
        Assert-Equal $loaded.ModsDir 'D:\MyMods'
        Assert-Equal $loaded.JustBackupDir 'D:\Backups'
        Assert-Equal $loaded.IncludePenumbra $false
        Assert-False ($loaded.ContainsKey('OverrideJustBackupFile')) 'Should not persist OverrideJustBackupFile.'
    }

    Test-Case 'Load-XivBackupConfig falls back to defaults when config.json is malformed' {
        $badPath = Join-Path $tempRoot 'bad-config.json'
        Write-Utf8NoBom -LiteralPath $badPath -Content '{ not valid json'
        $loaded = Load-XivBackupConfig -LiteralPath $badPath
        Assert-Equal $loaded.ModsDir 'C:\FFXIV Mods'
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
