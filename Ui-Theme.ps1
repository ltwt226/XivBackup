function ConvertTo-XivBackupColor {
    param([string]$Hex)
    return [System.Drawing.ColorTranslator]::FromHtml($Hex)
}

function Initialize-XivBackupButtonType {
    if ('XivBackup.ThemeButton' -as [type]) { return }
    Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System.Drawing;
using System.Windows.Forms;

namespace XivBackup {
    public class ThemeButton : Button {
        public Color DisabledBackColor { get; set; }
        public Color DisabledTextColor { get; set; }
        public Color DisabledBorderColor { get; set; }

        protected override void OnPaint(PaintEventArgs e) {
            if (Enabled) {
                base.OnPaint(e);
                return;
            }
            using (var background = new SolidBrush(DisabledBackColor))
            using (var border = new Pen(DisabledBorderColor)) {
                e.Graphics.FillRectangle(background, ClientRectangle);
                if (Width > 1 && Height > 1)
                    e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
                DisabledTextColor, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis);
        }
    }
}
'@
}

function Get-XivBackupPalette {
    param([string]$Theme = 'Light')

    if ($Theme -eq 'Dark') {
        $colors = @{
            Name = 'Dark'
            Background = '#070B10'
            Surface = '#101822'
            Input = '#0A1119'
            Ink = '#F2F6FC'
            Muted = '#BDCBD9'
            Border = '#566A82'
            Accent = '#43D5C5'
            PrimaryText = '#08211E'
            Hover = '#26384A'
            PrimaryHover = '#75E4D8'
            Header = '#0E1621'
            Stripe = '#43D5C5'
            HeaderText = '#FFFFFF'
            HeaderMuted = '#BDCBD9'
            HeaderButton = '#223247'
            DisabledBack = '#192432'
            DisabledText = '#B3C3D4'
            DisabledBorder = '#566A82'
            Log = '#05080D'
            LogText = '#E2EDF7'
            ReadyBack = '#1F3042'
            ReadyText = '#F2F6FC'
            SuccessBack = '#143729'
            SuccessText = '#A6F0BE'
            WarningBack = '#3B2E13'
            WarningText = '#FFE29A'
            FailedBack = '#402029'
            FailedText = '#FFC0C9'
            RunningBack = '#172F46'
            RunningText = '#B9E2FF'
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
            DisabledBack = '#EDF1F5'
            DisabledText = '#526578'
            DisabledBorder = '#C0CBD5'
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
    if ($null -ne $Button.PSObject.Properties['DisabledTextColor']) {
        $Button.DisabledBackColor = $Palette.DisabledBack
        $Button.DisabledTextColor = $Palette.DisabledText
        $Button.DisabledBorderColor = $Palette.DisabledBorder
        $Button.Invalidate()
    }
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
