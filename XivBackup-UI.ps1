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

if (-not (Test-Path -LiteralPath $corePath)) {
    [System.Windows.Forms.MessageBox]::Show(
        "Could not find Backup-Core.ps1 at:`n$corePath",
        'XivBackup - Startup Error',
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error
    ) | Out-Null
    try { $script:InstanceMutex.ReleaseMutex() } catch { }
    $script:InstanceMutex.Dispose()
    exit 2
}

. $corePath
$initialCfg = Load-XivBackupConfig -LiteralPath $configPath

# Background run state
$script:BackupRunning = $false
$script:ActivePowerShell = $null
$script:AsyncResult = $null
$script:LogQueue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$script:ProgressQueue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$script:LastLogPath = ''
$script:LastZipPath = ''

# Build Form
$form = New-Object System.Windows.Forms.Form
$form.Text = 'XivBackup'
$form.ClientSize = New-Object System.Drawing.Size(860, 760)
$form.MinimumSize = New-Object System.Drawing.Size(820, 740)
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::Font
$form.Font = New-Object System.Drawing.Font('Segoe UI', 9)
$form.BackColor = [System.Drawing.Color]::FromArgb(242, 245, 248)

$script:Ink = [System.Drawing.Color]::FromArgb(28, 43, 61)
$script:Muted = [System.Drawing.Color]::FromArgb(78, 96, 114)
$script:Accent = [System.Drawing.Color]::FromArgb(0, 111, 121)
$script:Border = [System.Drawing.Color]::FromArgb(209, 219, 228)
$script:HeadingFont = New-Object System.Drawing.Font('Segoe UI Semibold', 12)

function New-SectionPanel {
    param([int]$Y, [int]$Height, [string]$Title)
    $panel = New-Object System.Windows.Forms.Panel
    $panel.Location = New-Object System.Drawing.Point(24, $Y)
    $panel.Size = New-Object System.Drawing.Size(812, $Height)
    $panel.BackColor = [System.Drawing.Color]::White
    $panel.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
    $panel.Add_Paint({
        param($sender, $e)
        $pen = New-Object System.Drawing.Pen($script:Border)
        try { $e.Graphics.DrawRectangle($pen, 0, 0, ($sender.ClientSize.Width - 1), ($sender.ClientSize.Height - 1)) } finally { $pen.Dispose() }
    })
    $heading = New-Object System.Windows.Forms.Label
    $heading.Text = $Title
    $heading.Font = $script:HeadingFont
    $heading.ForeColor = $script:Ink
    $heading.Location = New-Object System.Drawing.Point(16, 10)
    $heading.Size = New-Object System.Drawing.Size(360, 28)
    $panel.Controls.Add($heading)
    $form.Controls.Add($panel)
    return $panel
}

$header = New-Object System.Windows.Forms.Panel
$header.BackColor = $script:Ink
$header.Location = New-Object System.Drawing.Point(0, 0)
$header.Size = New-Object System.Drawing.Size(860, 96)
$header.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($header)
$stripe = New-Object System.Windows.Forms.Panel
$stripe.BackColor = [System.Drawing.Color]::FromArgb(44, 197, 190)
$stripe.Location = New-Object System.Drawing.Point(0, 0)
$stripe.Size = New-Object System.Drawing.Size(6, 96)
$header.Controls.Add($stripe)
$titleLabel = New-Object System.Windows.Forms.Label
$titleLabel.Text = 'XivBackup'
$titleLabel.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 23)
$titleLabel.ForeColor = [System.Drawing.Color]::White
$titleLabel.Location = New-Object System.Drawing.Point(24, 10)
$titleLabel.Size = New-Object System.Drawing.Size(400, 44)
$header.Controls.Add($titleLabel)
$subtitle = New-Object System.Windows.Forms.Label
$subtitle.Text = 'Final Fantasy XIV backup workspace'
$subtitle.ForeColor = [System.Drawing.Color]::FromArgb(185, 204, 218)
$subtitle.Location = New-Object System.Drawing.Point(27, 55)
$subtitle.Size = New-Object System.Drawing.Size(480, 24)
$header.Controls.Add($subtitle)

$pathsPanel = New-SectionPanel -Y 112 -Height 228 -Title 'Backup locations'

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

function New-PathRow {
    param(
        [System.Windows.Forms.Control]$Parent,
        [int]$Y,
        [string]$LabelText,
        [string]$InitialValue,
        [string]$BrowseMode = 'Folder',
        [string]$FileFilter = 'Backup archives (*.7z;*.zip)|*.7z;*.zip|All files (*.*)|*.*'
    )

    $lbl = New-Object System.Windows.Forms.Label
    $lbl.Text = $LabelText
    $lbl.Location = New-Object System.Drawing.Point(16, ($Y + 4))
    $lbl.Size = New-Object System.Drawing.Size(156, 23)
    $lbl.ForeColor = $script:Muted
    $Parent.Controls.Add($lbl)

    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Text = $InitialValue
    $tb.Location = New-Object System.Drawing.Point(180, $Y)
    $tb.Size = New-Object System.Drawing.Size(526, 26)
    $tb.ForeColor = $script:Ink
    $tb.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
    $Parent.Controls.Add($tb)

    $btn = New-Object System.Windows.Forms.Button
    $btn.Text = 'Browse'
    $btn.Location = New-Object System.Drawing.Point(716, ($Y - 1))
    $btn.Size = New-Object System.Drawing.Size(80, 27)
    Set-BackupButtonStyle -Button $btn
    $btn.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Right
    $btn.Tag = @{ TextBox = $tb; Mode = $BrowseMode; Filter = $FileFilter }
    $btn.Add_Click({
        param($sender, $e)
        $meta = $sender.Tag
        if ($meta.Mode -eq 'File') {
            $dlg = New-Object System.Windows.Forms.OpenFileDialog
            $dlg.Filter = $meta.Filter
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
    $Parent.Controls.Add($btn)

    return $tb
}

$tbMods = New-PathRow -Parent $pathsPanel -Y 46 -LabelText 'Mods folder' -InitialValue ([string]$initialCfg.ModsDir)
$tbXiv = New-PathRow -Parent $pathsPanel -Y 80 -LabelText 'XIVLauncher folder' -InitialValue ([string]$initialCfg.XIVLauncherDir)
$tbJbDir = New-PathRow -Parent $pathsPanel -Y 114 -LabelText 'JustBackup folder' -InitialValue ([string]$initialCfg.JustBackupDir)
$tbJbOverride = New-PathRow -Parent $pathsPanel -Y 148 -LabelText 'Archive override (once)' -InitialValue '' -BrowseMode 'File'
$tbOut = New-PathRow -Parent $pathsPanel -Y 182 -LabelText 'Output folder' -InitialValue ([string]$initialCfg.OutputDir)

$tip = New-Object System.Windows.Forms.ToolTip
$tip.SetToolTip($tbJbOverride, 'Optional one-off archive file override. Leave blank to auto-pick the newest archive from JustBackup Folder (not saved between runs).')

# Options group
$grp = New-SectionPanel -Y 354 -Height 128 -Title 'Backup contents'

$chkMods = New-Object System.Windows.Forms.CheckBox
$chkMods.Text = 'Mod manifest (mods.md + mods.json)'
$chkMods.Checked = [bool]$initialCfg.IncludeMods
$chkMods.Location = New-Object System.Drawing.Point(16, 42)
$chkMods.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkMods)

$chkPenumbra = New-Object System.Windows.Forms.CheckBox
$chkPenumbra.Text = 'Penumbra state (collections & config)'
$chkPenumbra.Checked = [bool]$initialCfg.IncludePenumbra
$chkPenumbra.Location = New-Object System.Drawing.Point(16, 68)
$chkPenumbra.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkPenumbra)

$chkOrphans = New-Object System.Windows.Forms.CheckBox
$chkOrphans.Text = 'Orphaned Penumbra entries (uninstalled mods)'
$chkOrphans.Checked = $(if ($initialCfg.ContainsKey('IncludeOrphans')) { [bool]$initialCfg.IncludeOrphans } else { $false })
$chkOrphans.Enabled = $chkMods.Checked
$chkOrphans.Location = New-Object System.Drawing.Point(32, 94)
$chkOrphans.Size = New-Object System.Drawing.Size(320, 22)
$grp.Controls.Add($chkOrphans)

$chkMods.Add_CheckedChanged({
    $chkOrphans.Enabled = $chkMods.Checked
})

$chkJb = New-Object System.Windows.Forms.CheckBox
$chkJb.Text = 'Latest JustBackup archive'
$chkJb.Checked = [bool]$initialCfg.IncludeJustBackup
$chkJb.Location = New-Object System.Drawing.Point(420, 42)
$chkJb.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkJb)

$chkDalamud = New-Object System.Windows.Forms.CheckBox
$chkDalamud.Text = 'Dalamud config (dalamudConfig.json)'
$chkDalamud.Checked = [bool]$initialCfg.IncludeDalamud
$chkDalamud.Location = New-Object System.Drawing.Point(420, 68)
$chkDalamud.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkDalamud)

# Action buttons
$btnRun = New-Object System.Windows.Forms.Button
$btnRun.Text = 'Create Backup'
$btnRun.Location = New-Object System.Drawing.Point(24, 498)
$btnRun.Size = New-Object System.Drawing.Size(156, 38)
$btnRun.Font = New-Object System.Drawing.Font('Segoe UI Semibold', 10)
Set-BackupButtonStyle -Button $btnRun -Primary $true
$form.Controls.Add($btnRun)

$btnOpenOut = New-Object System.Windows.Forms.Button
$btnOpenOut.Text = 'Open Output'
$btnOpenOut.Location = New-Object System.Drawing.Point(192, 498)
$btnOpenOut.Size = New-Object System.Drawing.Size(112, 38)
Set-BackupButtonStyle -Button $btnOpenOut
$form.Controls.Add($btnOpenOut)

$btnOpenLog = New-Object System.Windows.Forms.Button
$btnOpenLog.Text = 'Open Log'
$btnOpenLog.Location = New-Object System.Drawing.Point(316, 498)
$btnOpenLog.Size = New-Object System.Drawing.Size(100, 38)
Set-BackupButtonStyle -Button $btnOpenLog
$btnOpenLog.Enabled = $false
$form.Controls.Add($btnOpenLog)

$progress = New-Object System.Windows.Forms.ProgressBar
$progress.Location = New-Object System.Drawing.Point(440, 510)
$progress.Size = New-Object System.Drawing.Size(396, 14)
$progress.Style = [System.Windows.Forms.ProgressBarStyle]::Continuous
$progress.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($progress)

# Status banner
$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = 'Ready.'
$lblStatus.Location = New-Object System.Drawing.Point(24, 550)
$lblStatus.Size = New-Object System.Drawing.Size(812, 38)
$lblStatus.Padding = New-Object System.Windows.Forms.Padding(12, 0, 12, 0)
$lblStatus.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
$lblStatus.BackColor = [System.Drawing.Color]::FromArgb(225, 233, 239)
$lblStatus.ForeColor = $script:Ink
$lblStatus.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($lblStatus)

# Live log textbox
$logHeading = New-Object System.Windows.Forms.Label
$logHeading.Text = 'Activity log'
$logHeading.Font = $script:HeadingFont
$logHeading.ForeColor = $script:Ink
$logHeading.Location = New-Object System.Drawing.Point(24, 598)
$logHeading.Size = New-Object System.Drawing.Size(220, 28)
$form.Controls.Add($logHeading)

$tbLog = New-Object System.Windows.Forms.TextBox
$tbLog.Multiline = $true
$tbLog.ReadOnly = $true
$tbLog.ScrollBars = [System.Windows.Forms.ScrollBars]::Vertical
$tbLog.Location = New-Object System.Drawing.Point(24, 632)
$tbLog.Size = New-Object System.Drawing.Size(812, 104)
$tbLog.Font = New-Object System.Drawing.Font('Consolas', 8.5)
$tbLog.BackColor = $script:Ink
$tbLog.ForeColor = [System.Drawing.Color]::FromArgb(220, 232, 241)
$tbLog.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$tbLog.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Bottom -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($tbLog)

function Set-StatusBanner {
    param([string]$Kind, [string]$Text)
    $lblStatus.Text = $Text
    switch ($Kind) {
        'Success' {
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(220, 245, 224)
            $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(24, 92, 38)
        }
        'Warnings' {
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(255, 243, 205)
            $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(133, 100, 4)
        }
        'Failed' {
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(248, 215, 218)
            $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(114, 28, 36)
        }
        'Running' {
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(217, 237, 247)
            $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(20, 83, 128)
        }
        default {
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(225, 233, 239)
            $lblStatus.ForeColor = $script:Ink
        }
    }
}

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
