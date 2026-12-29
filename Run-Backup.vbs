Option Explicit

Dim shell, files, scriptDir, powershell, command, exitCode, errorText
Set shell = CreateObject("WScript.Shell")
Set files = CreateObject("Scripting.FileSystemObject")
scriptDir = files.GetParentFolderName(WScript.ScriptFullName)
powershell = shell.ExpandEnvironmentStrings("%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe")
command = Chr(34) & powershell & Chr(34) & " -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File " & Chr(34) & files.BuildPath(scriptDir, "XivBackup-UI.ps1") & Chr(34)

' Wait for the UI so startup failures can be reported without a console window.
On Error Resume Next
exitCode = shell.Run(command, 0, True)
errorText = Err.Description
If Err.Number <> 0 Then
    MsgBox "Could not launch XivBackup." & vbCrLf & errorText, vbExclamation, "XivBackup"
    WScript.Quit 1
End If
On Error GoTo 0
If exitCode <> 0 Then
    MsgBox "XivBackup exited with code " & exitCode & ". Check that the project files are in the same folder.", vbExclamation, "XivBackup"
End If
WScript.Quit exitCode
