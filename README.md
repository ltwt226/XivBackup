# XivBackup

XivBackup is a Windows desktop app for backing up your **FINAL FANTASY XIV** mod inventory, Penumbra state, Dalamud settings and latest JustBackup archive. It creates a verified ZIP without copying the mod files themselves.

## Get started

### If you already have XivBackup.exe

1. Install the [.NET 10 Windows Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is not already installed. Choose the **x64** version for the published x64 app.
2. Put `XivBackup.exe` in a folder where you can write files, then double-click it.
3. Review the folders in **Backup locations**. Use **Browse** to change any that do not match your setup.
4. Choose what to include in **Backup contents**, then click **Create Backup**.
5. When the run finishes, click **Open Output** to find the ZIP. Use **Open Log** for details or warnings.

### If you downloaded the source code

1. On GitHub, choose **Code → Download ZIP**, then extract the ZIP. If you already cloned the repository, use that folder instead.
2. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The SDK includes what you need to build and run the app.
3. Open the extracted or cloned repository folder in File Explorer. Type `cmd` into the address bar and press Enter to open Command Prompt in that folder.
4. Run this command and wait for it to finish.

   ```text
   dotnet publish src/XivBackup.App -c Release -p:PublishProfile=WinX64
   ```

5. In File Explorer, open `src\XivBackup.App\bin\Release\net10.0-windows\win-x64\publish` and double-click `XivBackup.exe`. Review the locations and create a backup as described above.

The app is published for 64-bit Windows. If Command Prompt does not recognize `dotnet`, install the SDK and open a new Command Prompt.

| Light mode | Dark mode |
| --- | --- |
| ![XivBackup light workspace](docs/images/workspace-light.png) | ![XivBackup dark workspace](docs/images/workspace-dark.png) |

## Using the app

- **Mods folder** points to your Penumbra mod folder. **XIVLauncher folder** contains your launcher and plugin settings.
- **JustBackup folder** is where the app looks for the newest `.zip` or `.7z`. Use **Archive override (once)** to choose a different archive for one run.
- **Output folder** is where the finished ZIP is saved. The default is an `out` folder beside the executable.
- **Orphaned entries** adds uninstalled mods still referenced by Penumbra to the manifest. It is off by default.
- **Dark mode** and **Light mode** switch the theme and remember your choice.

The ZIP includes `RESTORE.md` with restore instructions and `manifest/backup-report.txt` with the run summary. A warning means the backup was created with something to review. A failed or canceled run leaves no partial ZIP.

## Settings location

Settings and logs are stored beside the executable by default. To use another writable folder, open Command Prompt in the folder containing `XivBackup.exe` and run

```text
XivBackup.exe --data-dir "%USERPROFILE%\Documents\XivBackup"
```

The app keeps explicit paths in an existing `config.json`. The one-time archive override is never saved.
