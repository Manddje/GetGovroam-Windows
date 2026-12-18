# MSI Creator

`App.MsiCreator` packages an already built (and signed) executable into an `.msi`
that installs the application for all users.

```
App.MsiCreator.exe create -t <installer.json> -e <executable> [-p <platform>]
```

| Option | Description |
| --- | --- |
| `-t`, `--template` | Installer template, see `App.MsiCreator\Templates` (geteduroam, getgovroam) |
| `-e`, `--exe` | The executable to package, for example `getgovroam.exe` |
| `-p`, `--platform` | `x64` (default), `arm64` or `x86`; must match the Windows the package is meant for |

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

The package only installs the application. Each user still starts it once to configure the network.
Uninstalling the package does not remove the Wi-Fi profile, certificates or scheduled tasks
of the users; they can remove those from the menu of the application before it is uninstalled.
