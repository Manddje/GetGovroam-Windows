# MSI Creator

`App.MsiCreator` packages an already built (and signed) executable into an `.msi`
that installs the application for all users.

```
App.MsiCreator.exe create -t <installer.json> -e <executable> [-p <platform>] [-a]
```

| Option | Description |
| --- | --- |
| `-t`, `--template` | Installer template, see `App.MsiCreator\Templates` (geteduroam, getgovroam) |
| `-e`, `--exe` | The executable to package, for example `getgovroam.exe` |
| `-a`, `--autostart` | Start the app at logon with `/autoconfigure`: it shows itself when an organisation is set by policy and the user has no network configuration yet. Without this option the package runs `/autostart` at logon, which does the same only when the administrator turned on the setting `AutoStart` |
| `-p`, `--platform` | `x64` (default), `arm64` or `x86`; must match the Windows the package is meant for |

From the root of the repository, after building the solution, the script does the same and finds the WiX tools itself:

```
build\New-Installer.ps1 -App getgovroam -Exe Govroam.App\bin\x64\Release\net48\getgovroam.exe -Output artifacts [-AutoStart]
```

For Windows on ARM, give the executable that is built for ARM64 and add `-Platform arm64`; the package is then `getgovroam-arm64.msi`.

Example:

```
App.MsiCreator.exe create -t Templates\getgovroam\getgovroam-installer.json -e C:\Temp\getgovroam.exe
```

## What the package does

* Installs the executable in `%ProgramFiles%\<programFolder>`, the native Program Files folder.
  The application recognises this location as a managed installation: it will not copy itself
  to the user profile and will not update itself.
* Adds a start menu entry for all users.
* Replaces an older version when a package with a higher version number is installed.
  The version is taken from the executable.

Sign the executable before packaging it, and sign the resulting `.msi` afterwards.

## Deployment (Intune, GPO, ...)

* Install: `msiexec /i getgovroam.msi /qn` (system context)
* Uninstall: `msiexec /x getgovroam.msi /qn`
* Detection: `%ProgramFiles%\getgovroam\getgovroam.exe` exists, with at least the expected file version

See [Deployment.md](Deployment.md) for the registry settings, what the user does, and how to clean up before uninstalling.
