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
        Write-Output "Theme OK: $theme"
    }
} finally {
    if ($null -ne $form) { $form.Dispose() }
}
