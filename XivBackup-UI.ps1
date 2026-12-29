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
$form.Size = New-Object System.Drawing.Size(760, 620)
$form.MinimumSize = New-Object System.Drawing.Size(680, 560)
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::Font
$form.Font = New-Object System.Drawing.Font('Segoe UI', 9)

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
    $lbl.Size = New-Object System.Drawing.Size(150, 22)
    $Parent.Controls.Add($lbl)

    $tb = New-Object System.Windows.Forms.TextBox
    $tb.Text = $InitialValue
    $tb.Location = New-Object System.Drawing.Point(172, $Y)
    $tb.Size = New-Object System.Drawing.Size(470, 24)
    $tb.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
    $Parent.Controls.Add($tb)

    $btn = New-Object System.Windows.Forms.Button
    $btn.Text = 'Browse...'
    $btn.Location = New-Object System.Drawing.Point(650, ($Y - 1))
    $btn.Size = New-Object System.Drawing.Size(78, 25)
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

$tbMods = New-PathRow -Parent $form -Y 16 -LabelText 'Mods Folder:' -InitialValue ([string]$initialCfg.ModsDir)
$tbXiv = New-PathRow -Parent $form -Y 48 -LabelText 'XIVLauncher Dir:' -InitialValue ([string]$initialCfg.XIVLauncherDir)
$tbJbDir = New-PathRow -Parent $form -Y 80 -LabelText 'JustBackup Folder:' -InitialValue ([string]$initialCfg.JustBackupDir)
$tbJbOverride = New-PathRow -Parent $form -Y 112 -LabelText 'Override Archive (once):' -InitialValue '' -BrowseMode 'File'
$tbOut = New-PathRow -Parent $form -Y 144 -LabelText 'Output Folder:' -InitialValue ([string]$initialCfg.OutputDir)

$tip = New-Object System.Windows.Forms.ToolTip
$tip.SetToolTip($tbJbOverride, 'Optional one-off archive file override. Leave blank to auto-pick the newest archive from JustBackup Folder (not saved between runs).')

# Options group
$grp = New-Object System.Windows.Forms.GroupBox
$grp.Text = 'Include in Backup'
$grp.Location = New-Object System.Drawing.Point(16, 180)
$grp.Size = New-Object System.Drawing.Size(712, 98)
$grp.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($grp)

$chkMods = New-Object System.Windows.Forms.CheckBox
$chkMods.Text = 'Mod manifest (mods.md + mods.json)'
$chkMods.Checked = [bool]$initialCfg.IncludeMods
$chkMods.Location = New-Object System.Drawing.Point(16, 22)
$chkMods.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkMods)

$chkPenumbra = New-Object System.Windows.Forms.CheckBox
$chkPenumbra.Text = 'Penumbra state (collections & config)'
$chkPenumbra.Checked = [bool]$initialCfg.IncludePenumbra
$chkPenumbra.Location = New-Object System.Drawing.Point(16, 46)
$chkPenumbra.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkPenumbra)

$chkOrphans = New-Object System.Windows.Forms.CheckBox
$chkOrphans.Text = 'Orphaned Penumbra entries (uninstalled mods)'
$chkOrphans.Checked = $(if ($initialCfg.ContainsKey('IncludeOrphans')) { [bool]$initialCfg.IncludeOrphans } else { $false })
$chkOrphans.Enabled = $chkMods.Checked
$chkOrphans.Location = New-Object System.Drawing.Point(16, 70)
$chkOrphans.Size = New-Object System.Drawing.Size(320, 22)
$grp.Controls.Add($chkOrphans)

$chkMods.Add_CheckedChanged({
    $chkOrphans.Enabled = $chkMods.Checked
})

$chkJb = New-Object System.Windows.Forms.CheckBox
$chkJb.Text = 'Latest JustBackup archive'
$chkJb.Checked = [bool]$initialCfg.IncludeJustBackup
$chkJb.Location = New-Object System.Drawing.Point(360, 22)
$chkJb.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkJb)

$chkDalamud = New-Object System.Windows.Forms.CheckBox
$chkDalamud.Text = 'Dalamud config (dalamudConfig.json)'
$chkDalamud.Checked = [bool]$initialCfg.IncludeDalamud
$chkDalamud.Location = New-Object System.Drawing.Point(360, 46)
$chkDalamud.Size = New-Object System.Drawing.Size(300, 22)
$grp.Controls.Add($chkDalamud)

# Action buttons
$btnRun = New-Object System.Windows.Forms.Button
$btnRun.Text = 'Create Backup'
$btnRun.Location = New-Object System.Drawing.Point(16, 290)
$btnRun.Size = New-Object System.Drawing.Size(160, 34)
$btnRun.Font = New-Object System.Drawing.Font('Segoe UI', 9.5, [System.Drawing.FontStyle]::Bold)
$form.Controls.Add($btnRun)

$btnOpenOut = New-Object System.Windows.Forms.Button
$btnOpenOut.Text = 'Open Output'
$btnOpenOut.Location = New-Object System.Drawing.Point(188, 290)
$btnOpenOut.Size = New-Object System.Drawing.Size(118, 34)
$form.Controls.Add($btnOpenOut)

$btnOpenLog = New-Object System.Windows.Forms.Button
$btnOpenLog.Text = 'Open Log'
$btnOpenLog.Location = New-Object System.Drawing.Point(316, 290)
$btnOpenLog.Size = New-Object System.Drawing.Size(108, 34)
$btnOpenLog.Enabled = $false
$form.Controls.Add($btnOpenLog)

$progress = New-Object System.Windows.Forms.ProgressBar
$progress.Location = New-Object System.Drawing.Point(436, 296)
$progress.Size = New-Object System.Drawing.Size(292, 22)
$progress.Style = [System.Windows.Forms.ProgressBarStyle]::Continuous
$progress.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($progress)

# Status banner
$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = 'Ready.'
$lblStatus.Location = New-Object System.Drawing.Point(16, 334)
$lblStatus.Size = New-Object System.Drawing.Size(712, 46)
$lblStatus.Padding = New-Object System.Windows.Forms.Padding(8, 6, 8, 6)
$lblStatus.BackColor = [System.Drawing.Color]::FromArgb(240, 240, 240)
$lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(40, 40, 40)
$lblStatus.Anchor = [System.Windows.Forms.AnchorStyles]::Top -bor [System.Windows.Forms.AnchorStyles]::Left -bor [System.Windows.Forms.AnchorStyles]::Right
$form.Controls.Add($lblStatus)

# Live log textbox
$tbLog = New-Object System.Windows.Forms.TextBox
$tbLog.Multiline = $true
$tbLog.ReadOnly = $true
$tbLog.ScrollBars = [System.Windows.Forms.ScrollBars]::Vertical
$tbLog.Location = New-Object System.Drawing.Point(16, 388)
$tbLog.Size = New-Object System.Drawing.Size(712, 178)
$tbLog.Font = New-Object System.Drawing.Font('Consolas', 8.5)
$tbLog.BackColor = [System.Drawing.Color]::White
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
            $lblStatus.BackColor = [System.Drawing.Color]::FromArgb(240, 240, 240)
            $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(40, 40, 40)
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
