$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
. (Join-Path $root 'Ui-Theme.ps1')
$source = [System.IO.File]::ReadAllText((Join-Path $root 'XivBackup-UI.ps1'))
$start = $source.IndexOf('# Build Form')
$end = $source.IndexOf('function Set-StatusBanner {', $start)
if ($start -lt 0 -or $end -lt 0) { throw 'Could not locate the UI layout.' }

$initialCfg = @{
    ModsDir = 'C:\Mods'
    XIVLauncherDir = 'C:\XIVLauncher'
    JustBackupDir = 'C:\JustBackup'
    OutputDir = 'C:\Output'
    IncludeMods = $true
    IncludePenumbra = $true
    IncludeJustBackup = $true
    IncludeDalamud = $true
}

function Update-TestLayout {
    param([System.Windows.Forms.Control]$Control)
    $Control.PerformLayout()
    foreach ($child in $Control.Controls) { Update-TestLayout $child }
}

function Get-TestLuminance {
    param([System.Drawing.Color]$Color)
    $channels = foreach ($component in @($Color.R, $Color.G, $Color.B)) {
        $value = $component / 255.0
        if ($value -le 0.04045) { $value / 12.92 }
        else { [Math]::Pow((($value + 0.055) / 1.055), 2.4) }
    }
    return (0.2126 * $channels[0] + 0.7152 * $channels[1] + 0.0722 * $channels[2])
}

function Assert-TestContrast {
    param([System.Drawing.Color]$Foreground, [System.Drawing.Color]$Background, [string]$Pair)
    $first = Get-TestLuminance $Foreground
    $second = Get-TestLuminance $Background
    $ratio = ([Math]::Max($first, $second) + 0.05) / ([Math]::Min($first, $second) + 0.05)
    if ($ratio -lt 4.5) { throw "Insufficient text contrast for $Pair." }
}

function Assert-DisabledButtonRendering {
    param([System.Windows.Forms.Button]$Button)
    $bitmap = New-Object System.Drawing.Bitmap($Button.Width, $Button.Height)
    try {
        $Button.DrawToBitmap($bitmap, (New-Object System.Drawing.Rectangle(0, 0, $Button.Width, $Button.Height)))
        $background = $Button.DisabledBackColor.ToArgb()
        if ($bitmap.GetPixel(3, 3).ToArgb() -ne $background) { throw 'Disabled button background was not painted.' }
        $textPixels = 0
        for ($x = 5; $x -lt ($Button.Width - 5); $x++) {
            for ($y = 5; $y -lt ($Button.Height - 5); $y++) {
                if ($bitmap.GetPixel($x, $y).ToArgb() -eq $Button.DisabledTextColor.ToArgb()) { $textPixels++ }
            }
        }
        if ($textPixels -eq 0) { throw 'Disabled button text was not painted.' }
    } finally {
        $bitmap.Dispose()
    }
}

try {
    . ([scriptblock]::Create($source.Substring($start, $end - $start)))
    $previousPathWidth = 0
    foreach ($size in @(@(860, 760), @(1100, 820), @(800, 700))) {
        $form.ClientSize = New-Object System.Drawing.Size($size[0], $size[1])
        Update-TestLayout $form
        if ($header.Width -ne $layout.ClientSize.Width) {
            throw "Header does not fill the layout at $($size[0]) pixels."
        }
        $expectedWidth = $layout.ClientSize.Width - $paths.Panel.Margin.Horizontal
        if ([Math]::Abs($paths.Panel.Width - $expectedWidth) -gt 2) {
            throw "Locations panel does not fill the available width at $($size[0]) pixels."
        }
        if ($tbMods.Width -le 0 -or $tbMods.Right -gt $paths.Body.ClientSize.Width) {
            throw "Path field is outside its container at $($size[0]) pixels."
        }
        if ($size[0] -eq 1100 -and $tbMods.Width -le $previousPathWidth) {
            throw 'Path field did not expand with the window.'
        }
        $previousPathWidth = $tbMods.Width
        Write-Output "Layout OK: $($size[0]) x $($size[1])"
    }

    foreach ($theme in @('Light', 'Dark', 'Light')) {
        $palette = Get-XivBackupPalette $theme
        Set-XivBackupTheme $script:ThemeControls $palette 'Warnings'
        if ($form.BackColor.ToArgb() -ne $palette.Background.ToArgb() -or
            $tbMods.BackColor.ToArgb() -ne $palette.Input.ToArgb() -or
            $paths.Panel.BackColor.ToArgb() -ne $palette.Surface.ToArgb() -or
            $tbLog.BackColor.ToArgb() -ne $palette.Log.ToArgb() -or
            $lblStatus.BackColor.ToArgb() -ne $palette.WarningBack.ToArgb()) {
            throw "Theme colors were not applied correctly for $theme."
        }
        $expectedButton = if ($theme -eq 'Dark') { 'Light mode' } else { 'Dark mode' }
        if ($btnTheme.Text -ne $expectedButton) { throw "Incorrect theme toggle label for $theme." }
        Assert-TestContrast $btnOpenLog.DisabledTextColor $btnOpenLog.DisabledBackColor "Disabled button ($theme)"
        if ($btnOpenLog.Enabled) { throw 'Open Log should start disabled.' }
        Assert-DisabledButtonRendering $btnOpenLog
        Write-Output "Theme OK: $theme"
    }
    $dark = Get-XivBackupPalette 'Dark'
    foreach ($pair in @(
        @('Ink', 'Surface'), @('Muted', 'Surface'), @('Ink', 'Input'),
        @('HeaderText', 'Header'), @('HeaderMuted', 'Header'),
        @('PrimaryText', 'Accent'), @('LogText', 'Log'), @('DisabledText', 'DisabledBack'),
        @('ReadyText', 'ReadyBack'), @('SuccessText', 'SuccessBack'),
        @('WarningText', 'WarningBack'), @('FailedText', 'FailedBack'),
        @('RunningText', 'RunningBack')
    )) {
        Assert-TestContrast $dark[$pair[0]] $dark[$pair[1]] ($pair -join '/')
    }
    Write-Output 'Dark theme text contrast OK'
} finally {
    if ($null -ne $form) { $form.Dispose() }
}
