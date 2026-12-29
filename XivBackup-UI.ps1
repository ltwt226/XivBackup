Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

[System.Windows.Forms.Application]::EnableVisualStyles()

# Single-instance guard
$script:CreatedNewMutex = $false
$script:InstanceMutex = New-Object System.Threading.Mutex($true, 'Local\XivBackup_SingleInstance_Mutex', [ref]$script:CreatedNewMutex)
if (-not $script:CreatedNewMutex) {
    [System.Windows.Forms.MessageBox]::Show(
        'XivBackup is already running.',
        'XivBackup',
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Information
    ) | Out-Null
    $script:InstanceMutex.Dispose()
    exit 0
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$corePath = Join-Path $scriptDir 'Backup-Core.ps1'
$configPath = Join-Path $scriptDir 'config.json'
$themePath = Join-Path $scriptDir 'Ui-Theme.ps1'

if (-not (Test-Path -LiteralPath $corePath) -or -not (Test-Path -LiteralPath $themePath)) {
    [System.Windows.Forms.MessageBox]::Show(
        "Could not find Backup-Core.ps1 or Ui-Theme.ps1 in:`n$scriptDir",
        'XivBackup - Startup Error',
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error
    ) | Out-Null
    try { $script:InstanceMutex.ReleaseMutex() } catch { }
    $script:InstanceMutex.Dispose()
    exit 2
}

. $corePath
. $themePath
$initialCfg = Load-XivBackupConfig -LiteralPath $configPath
$script:CurrentTheme = Resolve-XivBackupTheme $initialCfg.Theme
$script:StatusKind = 'Ready'
$script:Palette = Get-XivBackupPalette $script:CurrentTheme

# Background run state
$script:BackupRunning = $false
$script:ActivePowerShell = $null
$script:AsyncResult = $null
$script:LogQueue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$script:ProgressQueue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$script:LastLogPath = ''
$script:LastZipPath = ''

# Build Form
Initialize-XivBackupButtonType
$form = New-Object System.Windows.Forms.Form
$form.Text = 'XivBackup'
$form.ClientSize = New-Object System.Drawing.Size(860, 760)
$form.MinimumSize = New-Object System.Drawing.Size(800, 700)
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::Font
$form.Font = New-Object System.Drawing.Font('Segoe UI', 9)
$form.BackColor = [System.Drawing.Color]::FromArgb(242, 245, 248)

$script:Ink = [System.Drawing.Color]::FromArgb(28, 43, 61)
$script:Muted = [System.Drawing.Color]::FromArgb(78, 96, 114)
$script:Accent = [System.Drawing.Color]::FromArgb(0, 111, 121)
$script:Border = [System.Drawing.Color]::FromArgb(209, 219, 228)
$script:HeadingFont = New-Object System.Drawing.Font('Segoe UI Semibold', 12)

function New-LayoutTable {
    param([int]$Columns, [int]$Rows)
    $table = New-Object System.Windows.Forms.TableLayoutPanel
    $table.ColumnCount = $Columns
    $table.RowCount = $Rows
    $table.GrowStyle = [System.Windows.Forms.TableLayoutPanelGrowStyle]::FixedSize
    $table.Dock = [System.Windows.Forms.DockStyle]::Fill
    $table.Margin = New-Object System.Windows.Forms.Padding(0)
    $table.Padding = New-Object System.Windows.Forms.Padding(0)
    return $table
}

function Add-LayoutRow {
    param($Table, [System.Windows.Forms.SizeType]$Type, [float]$Height)
    [void]$Table.RowStyles.Add((New-Object System.Windows.Forms.RowStyle($Type, $Height)))
}

function Add-LayoutColumn {
    param($Table, [System.Windows.Forms.SizeType]$Type, [float]$Width)
    [void]$Table.ColumnStyles.Add((New-Object System.Windows.Forms.ColumnStyle($Type, $Width)))
}

function New-SectionPanel {
    param([string]$Title, [int]$Columns, [int]$Rows)
    $section = New-LayoutTable -Columns 1 -Rows 2
    $section.BackColor = [System.Drawing.Color]::White
    $section.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
    $section.Padding = New-Object System.Windows.Forms.Padding(16, 8, 16, 10)
    Add-LayoutColumn $section ([System.Windows.Forms.SizeType]::Percent) 100
    Add-LayoutRow $section ([System.Windows.Forms.SizeType]::Absolute) 32
    Add-LayoutRow $section ([System.Windows.Forms.SizeType]::Percent) 100

    $heading = New-Object System.Windows.Forms.Label
    $heading.Text = $Title
    $heading.Font = $script:HeadingFont
    $heading.ForeColor = $script:Ink
    $heading.Dock = [System.Windows.Forms.DockStyle]::Fill
    $heading.Margin = New-Object System.Windows.Forms.Padding(0)
    $heading.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
    [void]$section.Controls.Add($heading, 0, 0)

    $body = New-LayoutTable -Columns $Columns -Rows $Rows
    [void]$section.Controls.Add($body, 0, 1)
    return @{ Panel = $section; Body = $body }
}

function Set-BackupButtonStyle {
    param([System.Windows.Forms.Button]$Button, [bool]$Primary = $false)
    $Button.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
    $Button.Cursor = [System.Windows.Forms.Cursors]::Hand
    if ($Primary) {
        $Button.BackColor = $script:Accent
        $Button.ForeColor = [System.Drawing.Color]::White
        $Button.FlatAppearance.BorderSize = 0
        $Button.FlatAppearance.MouseOverBackColor = [System.Drawing.Color]::FromArgb(0, 91, 100)
    } else {
        $Button.BackColor = [System.Drawing.Color]::White
        $Button.ForeColor = $script:Ink
        $Button.FlatAppearance.BorderColor = $script:Border
        $Button.FlatAppearance.MouseOverBackColor = [System.Drawing.Color]::FromArgb(226, 238, 241)
    }
}

# The table handles resizing and repainting for every section.
$layout = New-LayoutTable -Columns 1 -Rows 6
Add-LayoutColumn $layout ([System.Windows.Forms.SizeType]::Percent) 100
foreach ($height in @(86, 252, 146, 58, 48)) {
    Add-LayoutRow $layout ([System.Windows.Forms.SizeType]::Absolute) $height
}
Add-LayoutRow $layout ([System.Windows.Forms.SizeType]::Percent) 100
[void]$form.Controls.Add($layout)

$header = New-Object System.Windows.Forms.Panel
$header.BackColor = $script:Ink
$header.Dock = [System.Windows.Forms.DockStyle]::Fill
$header.Margin = New-Object System.Windows.Forms.Padding(0)
[void]$layout.Controls.Add($header, 0, 0)
$stripe = New-Object System.Windows.Forms.Panel
$stripe.BackColor = [System.Drawing.Color]::FromArgb(44, 197, 190)
$stripe.Dock = [System.Windows.Forms.DockStyle]::Left
$stripe.Width = 6
[void]$header.Controls.Add($stripe)
$titleLabel = New-Object System.Windows.Forms.Label
$titleLabel.Text = 'XivBackup'
$titleLabel.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 23)
$titleLabel.ForeColor = [System.Drawing.Color]::White
$titleLabel.Location = New-Object System.Drawing.Point(24, 5)
$titleLabel.Size = New-Object System.Drawing.Size(400, 44)
[void]$header.Controls.Add($titleLabel)
$subtitle = New-Object System.Windows.Forms.Label
$subtitle.Text = 'Final Fantasy XIV backup workspace'
$subtitle.ForeColor = [System.Drawing.Color]::FromArgb(185, 204, 218)
$subtitle.Location = New-Object System.Drawing.Point(27, 52)
$subtitle.Size = New-Object System.Drawing.Size(480, 24)
[void]$header.Controls.Add($subtitle)

$themeArea = New-Object System.Windows.Forms.Panel
$themeArea.Dock = [System.Windows.Forms.DockStyle]::Right
$themeArea.Width = 156
$themeArea.Padding = New-Object System.Windows.Forms.Padding(0, 22, 24, 22)
[void]$header.Controls.Add($themeArea)
$btnTheme = New-Object XivBackup.ThemeButton
$btnTheme.Dock = [System.Windows.Forms.DockStyle]::Fill
$btnTheme.Margin = New-Object System.Windows.Forms.Padding(0)
$btnTheme.TabIndex = 0
Set-BackupButtonStyle -Button $btnTheme
[void]$themeArea.Controls.Add($btnTheme)

$paths = New-SectionPanel -Title 'Backup locations' -Columns 3 -Rows 5
$paths.Panel.Margin = New-Object System.Windows.Forms.Padding(24, 12, 24, 0)
[void]$layout.Controls.Add($paths.Panel, 0, 1)
Add-LayoutColumn $paths.Body ([System.Windows.Forms.SizeType]::Absolute) 164
Add-LayoutColumn $paths.Body ([System.Windows.Forms.SizeType]::Percent) 100
Add-LayoutColumn $paths.Body ([System.Windows.Forms.SizeType]::Absolute) 84
for ($i = 0; $i -lt 5; $i++) {
    Add-LayoutRow $paths.Body ([System.Windows.Forms.SizeType]::Percent) 20
}

function New-PathRow {
    param(
        [int]$Row,
        [string]$LabelText,
        [string]$InitialValue,
        [string]$BrowseMode = 'Folder'
    )
    $lbl = New-Object System.Windows.Forms.Label
    $lbl.Text = $LabelText
    $lbl.ForeColor = $script:Muted
    $lbl.Dock = [System.Windows.Forms.DockStyle]::Fill
    $lbl.Margin = New-Object System.Windows.Forms.Padding(0)
    $lbl.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
    [void]$paths.Body.Controls.Add($lbl, 0, $Row)

    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Text = $InitialValue
    $tb.ForeColor = $script:Ink
    $tb.Anchor = [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
    $tb.Margin = New-Object System.Windows.Forms.Padding(0, 3, 10, 3)
    [void]$paths.Body.Controls.Add($tb, 1, $Row)

    $btn = New-Object XivBackup.ThemeButton
    $btn.Text = 'Browse'
    $btn.Dock = [System.Windows.Forms.DockStyle]::Fill
    $btn.Margin = New-Object System.Windows.Forms.Padding(0, 3, 0, 3)
    Set-BackupButtonStyle -Button $btn
    $btn.Tag = @{ TextBox = $tb; Mode = $BrowseMode }
    $btn.Add_Click({
        param($sender, $e)
        $meta = $sender.Tag
        if ($meta.Mode -eq 'File') {
            $dlg = New-Object System.Windows.Forms.OpenFileDialog
            $dlg.Filter = 'Backup archives (*.7z;*.zip)|*.7z;*.zip|All files (*.*)|*.*'
            $dlg.CheckFileExists = $true
            if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
                $meta.TextBox.Text = $dlg.FileName
            }
            $dlg.Dispose()
        } else {
            $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
            $dlg.SelectedPath = $meta.TextBox.Text
            if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
                $meta.TextBox.Text = $dlg.SelectedPath
            }
            $dlg.Dispose()
        }
    })
    [void]$paths.Body.Controls.Add($btn, 2, $Row)
    return $tb
}

$tbMods = New-PathRow -Row 0 -LabelText 'Mods folder' -InitialValue ([string]$initialCfg.ModsDir)
$tbXiv = New-PathRow -Row 1 -LabelText 'XIVLauncher folder' -InitialValue ([string]$initialCfg.XIVLauncherDir)
$tbJbDir = New-PathRow -Row 2 -LabelText 'JustBackup folder' -InitialValue ([string]$initialCfg.JustBackupDir)
$tbJbOverride = New-PathRow -Row 3 -LabelText 'Archive override (once)' -InitialValue '' -BrowseMode 'File'
$tbOut = New-PathRow -Row 4 -LabelText 'Output folder' -InitialValue ([string]$initialCfg.OutputDir)
$tip = New-Object System.Windows.Forms.ToolTip
$tip.SetToolTip($tbJbOverride, 'Optional one-off archive file override. Leave blank to auto-pick the newest archive from JustBackup Folder (not saved between runs).')

$options = New-SectionPanel -Title 'Backup contents' -Columns 2 -Rows 3
$options.Panel.Margin = New-Object System.Windows.Forms.Padding(24, 12, 24, 0)
[void]$layout.Controls.Add($options.Panel, 0, 2)
Add-LayoutColumn $options.Body ([System.Windows.Forms.SizeType]::Percent) 55
Add-LayoutColumn $options.Body ([System.Windows.Forms.SizeType]::Percent) 45
for ($i = 0; $i -lt 3; $i++) {
    Add-LayoutRow $options.Body ([System.Windows.Forms.SizeType]::Percent) 33.333
}

function New-IncludeCheckBox {
    param([string]$Text, [bool]$Checked, [int]$Column, [int]$Row, [int]$Indent = 0)
    $check = New-Object System.Windows.Forms.CheckBox
    $check.Text = $Text
    $check.Checked = $Checked
    $check.Dock = [System.Windows.Forms.DockStyle]::Fill
    $check.Margin = New-Object System.Windows.Forms.Padding($Indent, 0, 0, 0)
    [void]$options.Body.Controls.Add($check, $Column, $Row)
    return $check
}

$chkMods = New-IncludeCheckBox 'Mod manifest (mods.md + mods.json)' ([bool]$initialCfg.IncludeMods) 0 0
$chkPenumbra = New-IncludeCheckBox 'Penumbra state (collections & config)' ([bool]$initialCfg.IncludePenumbra) 0 1
$includeOrphans = $false
if ($initialCfg.ContainsKey('IncludeOrphans')) { $includeOrphans = [bool]$initialCfg.IncludeOrphans }
$chkOrphans = New-IncludeCheckBox 'Orphaned Penumbra entries (uninstalled mods)' $includeOrphans 0 2 16
$chkOrphans.Enabled = $chkMods.Checked
$chkMods.Add_CheckedChanged({ $chkOrphans.Enabled = $chkMods.Checked })
$chkJb = New-IncludeCheckBox 'Latest JustBackup archive' ([bool]$initialCfg.IncludeJustBackup) 1 0
$chkDalamud = New-IncludeCheckBox 'Dalamud config (dalamudConfig.json)' ([bool]$initialCfg.IncludeDalamud) 1 1

$actions = New-LayoutTable -Columns 4 -Rows 1
$actions.Margin = New-Object System.Windows.Forms.Padding(24, 10, 24, 0)
[void]$layout.Controls.Add($actions, 0, 3)
foreach ($width in @(156, 112, 100)) {
    Add-LayoutColumn $actions ([System.Windows.Forms.SizeType]::Absolute) $width
}
Add-LayoutColumn $actions ([System.Windows.Forms.SizeType]::Percent) 100
Add-LayoutRow $actions ([System.Windows.Forms.SizeType]::Percent) 100

$btnRun = New-Object XivBackup.ThemeButton
$btnRun.Text = 'Create Backup'
$btnRun.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 10)
Set-BackupButtonStyle -Button $btnRun -Primary $true
$btnOpenOut = New-Object XivBackup.ThemeButton
$btnOpenOut.Text = 'Open Output'
Set-BackupButtonStyle -Button $btnOpenOut
$btnOpenLog = New-Object XivBackup.ThemeButton
$btnOpenLog.Text = 'Open Log'
$btnOpenLog.Enabled = $false
Set-BackupButtonStyle -Button $btnOpenLog
foreach ($button in @($btnRun, $btnOpenOut, $btnOpenLog)) {
    $button.Dock = [System.Windows.Forms.DockStyle]::Fill
    $button.Margin = New-Object System.Windows.Forms.Padding(0, 0, 10, 0)
}
[void]$actions.Controls.Add($btnRun, 0, 0)
[void]$actions.Controls.Add($btnOpenOut, 1, 0)
[void]$actions.Controls.Add($btnOpenLog, 2, 0)
$progress = New-Object System.Windows.Forms.ProgressBar
$progress.Style = [System.Windows.Forms.ProgressBarStyle]::Continuous
$progress.Height = 14
$progress.Anchor = [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$progress.Margin = New-Object System.Windows.Forms.Padding(12, 0, 0, 0)
[void]$actions.Controls.Add($progress, 3, 0)

$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = 'Ready.'
$lblStatus.Dock = [System.Windows.Forms.DockStyle]::Fill
$lblStatus.Margin = New-Object System.Windows.Forms.Padding(24, 8, 24, 0)
$lblStatus.Padding = New-Object System.Windows.Forms.Padding(12, 0, 12, 0)
$lblStatus.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
$lblStatus.BackColor = [System.Drawing.Color]::FromArgb(225, 233, 239)
$lblStatus.ForeColor = $script:Ink
[void]$layout.Controls.Add($lblStatus, 0, 4)

$activity = New-LayoutTable -Columns 1 -Rows 2
$activity.Margin = New-Object System.Windows.Forms.Padding(24, 8, 24, 20)
Add-LayoutColumn $activity ([System.Windows.Forms.SizeType]::Percent) 100
Add-LayoutRow $activity ([System.Windows.Forms.SizeType]::Absolute) 32
Add-LayoutRow $activity ([System.Windows.Forms.SizeType]::Percent) 100
[void]$layout.Controls.Add($activity, 0, 5)
$logHeading = New-Object System.Windows.Forms.Label
$logHeading.Text = 'Activity log'
$logHeading.Font = $script:HeadingFont
$logHeading.ForeColor = $script:Ink
$logHeading.Dock = [System.Windows.Forms.DockStyle]::Fill
$logHeading.Margin = New-Object System.Windows.Forms.Padding(0)
$logHeading.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
[void]$activity.Controls.Add($logHeading, 0, 0)
$tbLog = New-Object System.Windows.Forms.TextBox
$tbLog.Multiline = $true
$tbLog.ReadOnly = $true
$tbLog.ScrollBars = [System.Windows.Forms.ScrollBars]::Vertical
$tbLog.Dock = [System.Windows.Forms.DockStyle]::Fill
$tbLog.Margin = New-Object System.Windows.Forms.Padding(0)
$tbLog.Font = New-Object System.Drawing.Font('Consolas', 9)
$tbLog.BackColor = $script:Ink
$tbLog.ForeColor = [System.Drawing.Color]::FromArgb(220, 232, 241)
$tbLog.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
[void]$activity.Controls.Add($tbLog, 0, 1)

$script:ThemeControls = @{
    Form = $form
    Header = $header
    Stripe = $stripe
    Title = $titleLabel
    Subtitle = $subtitle
    Paths = $paths
    Options = $options
    Primary = $btnRun
    ThemeButton = $btnTheme
    Log = $tbLog
    Status = $lblStatus
}

function Set-StatusBanner {
    param([string]$Kind, [string]$Text)
    $script:StatusKind = $Kind
    $lblStatus.Text = $Text
    Set-XivBackupStatusColors $lblStatus $script:Palette $Kind
}

Set-XivBackupTheme $script:ThemeControls $script:Palette $script:StatusKind
$form.Add_Shown({ Set-XivBackupTitleBar $form $script:CurrentTheme })
$btnTheme.Add_Click({
    $script:CurrentTheme = $(if ($script:CurrentTheme -eq 'Dark') { 'Light' } else { 'Dark' })
    $script:Palette = Get-XivBackupPalette $script:CurrentTheme
    Set-XivBackupTheme $script:ThemeControls $script:Palette $script:StatusKind
    $initialCfg.Theme = $script:CurrentTheme
    try {
        # Preserve the last saved backup settings when only the theme changes.
        $savedCfg = Load-XivBackupConfig -LiteralPath $configPath
        $savedCfg.Theme = $script:CurrentTheme
        Save-XivBackupConfig -Config $savedCfg -LiteralPath $configPath
    } catch {
        $tbLog.AppendText("[WARN] Could not save theme preference: $($_.Exception.Message)" + [Environment]::NewLine)
    }
})

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 120
$timer.Add_Tick({
    $line = $null
    $sb = New-Object System.Text.StringBuilder
    while ($script:LogQueue.TryDequeue([ref]$line)) {
        [void]$sb.AppendLine($line)
    }
    if ($sb.Length -gt 0) {
        $tbLog.AppendText($sb.ToString())
    }

    $progMsg = $null
    $lastProg = $null
    while ($script:ProgressQueue.TryDequeue([ref]$progMsg)) {
        $lastProg = $progMsg
    }
    if ($null -ne $lastProg -and $script:BackupRunning) {
        Set-StatusBanner -Kind 'Running' -Text $lastProg
    }

    if ($script:BackupRunning -and $null -ne $script:AsyncResult -and $script:AsyncResult.IsCompleted) {
        $timer.Stop()
        $res = $null
        $invokeError = ''
        try {
            $output = $script:ActivePowerShell.EndInvoke($script:AsyncResult)
            if ($output -and $output.Count -gt 0) {
                $res = $output[$output.Count - 1]
            }
            if ($script:ActivePowerShell.Streams.Error.Count -gt 0) {
                $invokeError = ($script:ActivePowerShell.Streams.Error | ForEach-Object { $_.ToString() }) -join '; '
            }
        } catch {
            $invokeError = $_.Exception.Message
        } finally {
            try { $script:ActivePowerShell.Dispose() } catch { }
            $script:ActivePowerShell = $null
            $script:AsyncResult = $null
            $script:BackupRunning = $false
        }

        $progress.Style = [System.Windows.Forms.ProgressBarStyle]::Continuous
        $progress.Value = $(if ($null -ne $res -and $res.Status -ne 'Failed') { 100 } else { 0 })
        $btnRun.Enabled = $true

        if ($null -ne $res) {
            $script:LastLogPath = [string]$res.LogPath
            $script:LastZipPath = [string]$res.ZipPath
            $btnOpenLog.Enabled = (-not [string]::IsNullOrEmpty($script:LastLogPath) -and [System.IO.File]::Exists($script:LastLogPath))

            if ($res.Status -eq 'Success') {
                Set-StatusBanner -Kind 'Success' -Text ("Success: " + $res.SummaryMessage)
            } elseif ($res.Status -eq 'Warnings') {
                Set-StatusBanner -Kind 'Warnings' -Text ("Completed with warnings: " + $res.SummaryMessage)
            } else {
                Set-StatusBanner -Kind 'Failed' -Text ("Failed: " + $res.SummaryMessage)
            }
        } else {
            $errText = $(if ([string]::IsNullOrEmpty($invokeError)) { 'Backup ended unexpectedly with no result.' } else { $invokeError })
            Set-StatusBanner -Kind 'Failed' -Text ("Failed: " + $errText)
            $tbLog.AppendText("[ERROR] $errText" + [Environment]::NewLine)
        }
    }
})

$btnOpenOut.Add_Click({
    $target = $tbOut.Text.Trim()
    if ([string]::IsNullOrEmpty($target)) { return }
    if (-not [System.IO.Directory]::Exists($target)) {
        try { [System.IO.Directory]::CreateDirectory($target) | Out-Null } catch { }
    }
    if (-not [string]::IsNullOrEmpty($script:LastZipPath) -and [System.IO.File]::Exists($script:LastZipPath)) {
        Start-Process explorer.exe -ArgumentList "/select,`"$script:LastZipPath`""
    } elseif ([System.IO.Directory]::Exists($target)) {
        Start-Process explorer.exe -ArgumentList "`"$target`""
    }
})

$btnOpenLog.Add_Click({
    if (-not [string]::IsNullOrEmpty($script:LastLogPath) -and [System.IO.File]::Exists($script:LastLogPath)) {
        Start-Process notepad.exe -ArgumentList "`"$script:LastLogPath`""
    }
})

$btnRun.Add_Click({
    if ($script:BackupRunning) { return }

    $cfg = @{
        ModsDir           = $tbMods.Text.Trim()
        XIVLauncherDir    = $tbXiv.Text.Trim()
        JustBackupDir     = $tbJbDir.Text.Trim()
        OutputDir         = $tbOut.Text.Trim()
        LogDir            = $(if (-not [string]::IsNullOrWhiteSpace([string]$initialCfg.LogDir)) { [string]$initialCfg.LogDir } else { Join-Path $scriptDir 'logs' })
        Theme             = $script:CurrentTheme
        IncludeMods       = [bool]$chkMods.Checked
        IncludePenumbra   = [bool]$chkPenumbra.Checked
        IncludeOrphans    = [bool]$chkOrphans.Checked
        IncludeJustBackup = [bool]$chkJb.Checked
        IncludeDalamud    = [bool]$chkDalamud.Checked
    }

    try {
        Save-XivBackupConfig -Config $cfg -LiteralPath $configPath
    } catch {
        $tbLog.AppendText("[WARN] Could not save config.json: $($_.Exception.Message)" + [Environment]::NewLine)
    }

    $overrideFile = $tbJbOverride.Text.Trim()
    $tbLog.Clear()
    $script:LastZipPath = ''
    $script:LastLogPath = ''
    $btnOpenLog.Enabled = $false
    $btnRun.Enabled = $false
    $progress.Style = [System.Windows.Forms.ProgressBarStyle]::Marquee
    Set-StatusBanner -Kind 'Running' -Text 'Starting backup...'

    # Drain any stale messages
    $junk = $null
    while ($script:LogQueue.TryDequeue([ref]$junk)) { }
    while ($script:ProgressQueue.TryDequeue([ref]$junk)) { }

    $ps = [powershell]::Create()
    $ps.AddScript({
        param($CoreScriptPath, $RunConfig, $OverridePath, $LogQ, $ProgQ)
        . $CoreScriptPath
        $logCb = { param($line) $LogQ.Enqueue([string]$line) }
        $progCb = { param($msg) $ProgQ.Enqueue([string]$msg) }
        Invoke-XivBackup -Config $RunConfig -OverrideJustBackupFile $OverridePath -LogCallback $logCb -ProgressCallback $progCb
    }) | Out-Null
    $ps.AddArgument($corePath) | Out-Null
    $ps.AddArgument($cfg) | Out-Null
    $ps.AddArgument($overrideFile) | Out-Null
    $ps.AddArgument($script:LogQueue) | Out-Null
    $ps.AddArgument($script:ProgressQueue) | Out-Null

    $script:ActivePowerShell = $ps
    $script:BackupRunning = $true
    $script:AsyncResult = $ps.BeginInvoke()
    $timer.Start()
})

$form.Add_FormClosing({
    param($sender, $e)
    if ($script:BackupRunning) {
        $ans = [System.Windows.Forms.MessageBox]::Show(
            'A backup is currently running. Closing now will stop it and leave no partial final zip. Close anyway?',
            'XivBackup - Backup in Progress',
            [System.Windows.Forms.MessageBoxButtons]::YesNo,
            [System.Windows.Forms.MessageBoxIcon]::Warning
        )
        if ($ans -ne [System.Windows.Forms.DialogResult]::Yes) {
            $e.Cancel = $true
            return
        }
        $timer.Stop()
        try {
            if ($null -ne $script:ActivePowerShell) {
                $script:ActivePowerShell.BeginStop($null, $null) | Out-Null
                $script:ActivePowerShell.Dispose()
            }
        } catch { }
        $script:BackupRunning = $false
    }
})

try {
    [void]$form.ShowDialog()
} finally {
    $timer.Dispose()
    $form.Dispose()
    if ($null -ne $script:InstanceMutex) {
        try { $script:InstanceMutex.ReleaseMutex() } catch { }
        $script:InstanceMutex.Dispose()
    }
}
