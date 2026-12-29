function ConvertTo-XivBackupColor {
    param([string]$Hex)
    return [System.Drawing.ColorTranslator]::FromHtml($Hex)
}

function Get-XivBackupPalette {
    param([string]$Theme = 'Light')

    if ($Theme -eq 'Dark') {
        $colors = @{
            Name = 'Dark'
            Background = '#151E2A'
            Surface = '#202C3B'
            Input = '#182331'
            Ink = '#E4EDF5'
            Muted = '#B2C2D1'
            Border = '#405267'
            Accent = '#36C4BB'
            PrimaryText = '#10242A'
            Hover = '#304457'
            PrimaryHover = '#62D7D0'
            Header = '#192638'
            Stripe = '#36C4BB'
            HeaderText = '#FFFFFF'
            HeaderMuted = '#B9CCDA'
            HeaderButton = '#304457'
            Log = '#101923'
            LogText = '#DCE8F1'
            ReadyBack = '#293A4B'
            ReadyText = '#E4EDF5'
            SuccessBack = '#193C30'
            SuccessText = '#A9E8BE'
            WarningBack = '#45381D'
            WarningText = '#FFE09A'
            FailedBack = '#48272E'
            FailedText = '#FFBDC5'
            RunningBack = '#1D374B'
            RunningText = '#B5DFFF'
        }
    } else {
        $colors = @{
            Name = 'Light'
            Background = '#F2F5F8'
            Surface = '#FFFFFF'
            Input = '#FFFFFF'
            Ink = '#1C2B3D'
            Muted = '#4E6072'
            Border = '#D1DBE4'
            Accent = '#006F79'
            PrimaryText = '#FFFFFF'
            Hover = '#E2EEF1'
            PrimaryHover = '#005B64'
            Header = '#1C2B3D'
            Stripe = '#2CC5BE'
            HeaderText = '#FFFFFF'
            HeaderMuted = '#B9CCDA'
            HeaderButton = '#304457'
            Log = '#1C2B3D'
            LogText = '#DCE8F1'
            ReadyBack = '#E1E9EF'
            ReadyText = '#1C2B3D'
            SuccessBack = '#DCF5E0'
            SuccessText = '#185C26'
            WarningBack = '#FFF3CD'
            WarningText = '#856404'
            FailedBack = '#F8D7DA'
            FailedText = '#721C24'
            RunningBack = '#D9EDF7'
            RunningText = '#145380'
        }
    }

    foreach ($key in @($colors.Keys)) {
        if ($key -ne 'Name') { $colors[$key] = ConvertTo-XivBackupColor $colors[$key] }
    }
    return $colors
}

function Set-XivBackupButtonColors {
    param([System.Windows.Forms.Button]$Button, $Palette, [bool]$Primary = $false)
    $Button.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
    $Button.Cursor = [System.Windows.Forms.Cursors]::Hand
    if ($Primary) {
        $Button.BackColor = $Palette.Accent
        $Button.ForeColor = $Palette.PrimaryText
        $Button.FlatAppearance.BorderSize = 0
        $Button.FlatAppearance.MouseOverBackColor = $Palette.PrimaryHover
    } else {
        $Button.BackColor = $Palette.Surface
        $Button.ForeColor = $Palette.Ink
        $Button.FlatAppearance.BorderSize = 1
        $Button.FlatAppearance.BorderColor = $Palette.Border
        $Button.FlatAppearance.MouseOverBackColor = $Palette.Hover
    }
}

function Set-XivBackupControlColors {
    param([System.Windows.Forms.Control]$Control, $Palette)
    if ($Control -is [System.Windows.Forms.Button]) {
        Set-XivBackupButtonColors $Control $Palette
    } elseif ($Control -is [System.Windows.Forms.TextBox]) {
        $Control.BackColor = $Palette.Input
        $Control.ForeColor = $Palette.Ink
    } elseif ($Control -is [System.Windows.Forms.CheckBox]) {
        $Control.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
        $Control.BackColor = $Palette.Surface
        $Control.ForeColor = $Palette.Ink
        $Control.FlatAppearance.BorderColor = $Palette.Border
        $Control.FlatAppearance.CheckedBackColor = $Palette.Accent
    } elseif ($Control -is [System.Windows.Forms.ProgressBar]) {
        $Control.BackColor = $Palette.Input
        $Control.ForeColor = $Palette.Accent
    } elseif ($Control -is [System.Windows.Forms.Label]) {
        $Control.ForeColor = $Palette.Ink
    } elseif ($Control -is [System.Windows.Forms.Panel] -or $Control -is [System.Windows.Forms.Form]) {
        $Control.BackColor = $Palette.Background
    }
    foreach ($child in $Control.Controls) { Set-XivBackupControlColors $child $Palette }
}

function Set-XivBackupStatusColors {
    param([System.Windows.Forms.Label]$Label, $Palette, [string]$Kind)
    $prefix = switch ($Kind) {
        'Success' { 'Success' }
        'Warnings' { 'Warning' }
        'Failed' { 'Failed' }
        'Running' { 'Running' }
        default { 'Ready' }
    }
    $Label.BackColor = $Palette[($prefix + 'Back')]
    $Label.ForeColor = $Palette[($prefix + 'Text')]
}

function Set-XivBackupTitleBar {
    param([System.Windows.Forms.Form]$Form, [string]$Theme)
    if (-not $Form.IsHandleCreated) { return }
    try {
        if (-not ('XivBackup.NativeTheme' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace XivBackup {
    public static class NativeTheme {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attribute, ref int value, int size);
    }
}
'@
        }
        $dark = if ($Theme -eq 'Dark') { 1 } else { 0 }
        $result = [XivBackup.NativeTheme]::DwmSetWindowAttribute($Form.Handle, 20, [ref]$dark, 4)
        if ($result -ne 0) {
            # Older Windows builds use attribute 19.
            [void][XivBackup.NativeTheme]::DwmSetWindowAttribute($Form.Handle, 19, [ref]$dark, 4)
        }
    } catch {
        # Windows versions without dark title bar support keep the system frame.
    }
}

function Set-XivBackupTheme {
    param($Controls, $Palette, [string]$StatusKind = 'Ready')
    Set-XivBackupControlColors $Controls.Form $Palette
    foreach ($section in @($Controls.Paths, $Controls.Options)) {
        $section.Panel.BackColor = $Palette.Surface
        $section.Body.BackColor = $Palette.Surface
    }
    for ($row = 0; $row -lt 5; $row++) {
        $Controls.Paths.Body.GetControlFromPosition(0, $row).ForeColor = $Palette.Muted
    }
    $Controls.Header.BackColor = $Palette.Header
    $Controls.Stripe.BackColor = $Palette.Stripe
    $Controls.Title.ForeColor = $Palette.HeaderText
    $Controls.Subtitle.ForeColor = $Palette.HeaderMuted
    $Controls.ThemeButton.Parent.BackColor = $Palette.Header
    $Controls.ThemeButton.BackColor = $Palette.HeaderButton
    $Controls.ThemeButton.ForeColor = $Palette.HeaderText
    $Controls.ThemeButton.FlatAppearance.BorderColor = $Palette.Border
    $Controls.ThemeButton.FlatAppearance.MouseOverBackColor = $Palette.Hover
    $Controls.ThemeButton.Text = $(if ($Palette.Name -eq 'Dark') { 'Light mode' } else { 'Dark mode' })
    $Controls.ThemeButton.AccessibleName = $Controls.ThemeButton.Text
    Set-XivBackupButtonColors $Controls.Primary $Palette $true
    $Controls.Log.BackColor = $Palette.Log
    $Controls.Log.ForeColor = $Palette.LogText
    Set-XivBackupStatusColors $Controls.Status $Palette $StatusKind
    Set-XivBackupTitleBar $Controls.Form $Palette.Name
}
