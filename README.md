# getgovroam for Windows

getgovroam sets up govroam on a Windows computer: the user chooses their organisation and logs in,
and the app installs the Wi-Fi profile and the certificates. The organisations come from the discovery
at `https://getgovroam.nl/v3/discovery.json`.

Only wireless networks are configured; wired 802.1X is not supported.

The interface names its buttons, inputs and lists for screen readers and announces status texts when they change,
follows the high contrast colors of Windows and stays sharp on screens with different scaling.

The code is based on [geteduroam for Windows](https://github.com/geteduroam/windows-app) and still contains
the geteduroam app, which is not released from this repository. See [geteduroam](#geteduroam).

## Contents

* [Downloads](#downloads)
* [Supported authentication modes](#supported-authentication-modes)
* [Installation](#installation)
* [Managed deployment](#managed-deployment)
* [Command line](#command-line)
* [Troubleshooting](#troubleshooting)
* [Structure](#structure)
* [geteduroam](#geteduroam)
* [Building](#building)
* [Automated build and releases](#automated-build-and-releases)
* [Signing](#signing)
* [Dependencies](#dependencies)
* [License](#license)

## Downloads

Every [release](../../releases) has these files, here for version 4.2.7:

| File | What it is |
| --- | --- |
| `getgovroam-4.2.7.exe` | The app, for a user to start themselves |
| `getgovroam-4.2.7.msi` | Installer for all users of a computer, for managed deployment |
| `getgovroam-4.2.7.intunewin` | The same installer, packaged as a Windows app (Win32) for Intune |
| `getgovroam-4.2.7-admx.zip` | Administrative templates (ADMX) for Group Policy and Intune, in English and Dutch |
| `getgovroam-4.2.7-intune.zip` | Detection and remediation scripts for Intune Remediations, to monitor the network per user and to install the latest release |
| `getgovroam-4.2.7-SHA256SUMS.txt` | The SHA-256 checksum of every file of the release, to check a download: `Get-FileHash getgovroam-4.2.7.msi` in PowerShell has to give the same value |

The files above are for x64. The files for Windows on ARM have `-arm64` in their name: `getgovroam-4.2.7-arm64.exe`,
`getgovroam-4.2.7-arm64.msi` and `getgovroam-4.2.7-arm64.intunewin`. A computer with an ARM processor needs these:
the x64 app starts there, but tells the user it is the wrong version and does not configure the network.

Requirements:

* x64: Windows 10 or 11. The app uses .NET Framework 4.8, which is part of Windows.
* ARM64: Windows 11 on ARM, which has .NET Framework 4.8.1 (the first version that runs on ARM64).

## Supported authentication modes

The following EAP methods can be fully configured:

* PEAP-MSCHAPv2
* TLS
* TTLS-PAP
* TTLS-MSCHAP
* TTLS-MSCHAPv2
* TTLS-EAP-MSCHAPv2

The only exception is that on PEAP-MSCHAPv2, the OuterIdentity must have the same realm as the username.
This is a limitation set by Windows.

For all modes, you can also install Hotspot 2.0.

## Installation

There are two ways to install the app.

**By the user.** Started from any folder, the app installs itself, after a change to the system has been made,
to `%LOCALAPPDATA%\getgovroam`. It adds itself to the installed programs,
registers a scheduled task that renews the client certificate before it expires, and updates itself.
The task runs twice a day and at logon, and tries again when the server cannot be reached. When only the user can
solve it, because the stored login is refused, the user gets a notification and the start page of the app says so.
It looks for updates in the releases of this repository, unless the administrator chose another source or none
(the settings `UpdateSource` and `DisableAutoUpdate`, see [doc/Deployment.md](doc/Deployment.md)). A release is only
offered as an update when it is signed, and an update is only installed when it is downloaded over https and signed by the same publisher.

**By the administrator.** The `.msi` installs the app for all users in `%ProgramFiles%\getgovroam` and adds a start menu entry.
The app recognises this as a managed installation: it does not copy itself to the user profile and does not update itself.
See [Managed deployment](#managed-deployment).

**From the one to the other.** A user who installed the app themselves does not have to remove it before the `.msi` is deployed.
The first time the app in Program Files runs for that user, it takes over: the Wi-Fi profile, the certificates and the login stay,
the scheduled tasks and the `.eap-config` file type are pointed to Program Files, and the app in the profile is removed
with its start menu entry and its entry in the installed apps. From then on the app does not update itself for that user.
See [Users who installed the app themselves](doc/Deployment.md#users-who-installed-the-app-themselves).

In both cases every user logs in once in the app; there is no mode that configures the network without the user.

## Managed deployment

[doc/Deployment.md](doc/Deployment.md) describes how to offer the app on managed computers with Intune or Group Policy:
the package and its install and detection settings, the settings, single sign-on, network requirements, removal, troubleshooting
and monitoring with Intune.
In short:

* Deploy the `.msi` or the `.intunewin` of a release; the ARM64 package for computers with an ARM processor.
* Configure the app with registry values under `Software\Policies\getgovroam`, by hand or with the administrative templates in [policy](policy):

  | Setting | Meaning |
  | --- | --- |
  | `InstitutionId` | The organisation is chosen for the user |
  | `ProfileId` | The profile of the organisation, when it has more than one |
  | `EmbeddedLogin` | Log in in a window of the app (WebView2), with single sign-on for Microsoft Entra ID |
  | `AutoStart` | Show the app at logon to users that have no network configuration yet |
  | `DisableEapConfigFile` | The user cannot load an `.eap-config` file |
  | `HideRemoveOptions` | Hide the menu items that remove the profile, the root certificates and the app |
  | `HelpUrl` | The page that *Help* in the menu opens, for example your own helpdesk |
  | `DisableAutoUpdate` | Never check for or install updates |
  | `UpdateSource`, `UpdateUrl` | Where the app looks for updates: off, getgovroam.nl, the GitHub releases (default) or your own server. Only for the computer |
  | `VerboseLogging` | Write every step to the log file |

* With `AutoStart` on, the installed app shows itself at logon to users that have no network configuration yet.
  An installer built with the *autostart* option does that without the setting.
* The app shows one window per user: started again, it brings the window that is there to the front.
* With `InstitutionId` set the app goes to the login by itself and installs the certificates without a click per certificate.
* The private key of the client certificate is kept in the TPM when the computer has one, so it cannot be copied
  to another computer. Without a TPM it is kept by Windows on disk, as before.
* `getgovroam.exe /status` and the scripts in [intune](intune) report per user whether the network is configured and until when the certificate is valid.

The installer itself is described in [doc/MSICreator.md](doc/MSICreator.md).

## Command line

The app shows its window when started without arguments, and opens an `.eap-config` file given as its argument.
A single `.eap-config` file in the folder of the app is opened as well, unless that folder is the Downloads or Desktop folder.
The other options:

| Option | What it does |
| --- | --- |
| `/help`, `/?` | Shows the options |
| `/install` | Installs the app for the user. Add `/verbose` to show the result |
| `/uninstall` | Removes the app of the user. Add `/silent` to not ask or show anything |
| `/refresh` | Renews the client certificate when it is about to expire, `/refresh /force` renews it anyway. Used by the scheduled task. Exit code 0: renewed or nothing to do, 13: the user has to log in again, 20: the server could not be reached |
| `/cleanup` | Removes the Wi-Fi profile, client certificate and scheduled task of the user. `/cleanup /force` also removes the root certificate |
| `/autoconfigure` | Shows the app only when `InstitutionId` is set and the user has no network configuration yet. Used at logon |
| `/autostart` | The same, but only when the setting `AutoStart` is on. What the `.msi` runs at logon |
| `/diagnostics [file]` | Saves the diagnostics file, on the desktop when no file is given |
| `/status [file]` | Checks the network configuration of the user and tells the result with its exit code: 0 in order, 10 not configured, 11 expires soon, 12 expired, 13 log in again, 14 Wi-Fi profile missing. With a file the details are saved as JSON |

`EduRoam.CLI` is a separate command line interface (`eduroam-cli.exe`) with the commands `list`, `show`, `connect`,
`status`, `refresh`, `remove`, `install` and `uninstall`; `eduroam-cli -?` describes them.

## Troubleshooting

* **Diagnostics file.** *Save diagnostics for the helpdesk...* in the menu of the app, or `/diagnostics`, saves a `.zip`
  with the log files and the state of the Wi-Fi profiles, certificates and scheduled tasks. It has no passwords, private keys or tokens.
* **Log file.** One per day in `%LOCALAPPDATA%\getgovroam\getgovroam-<date>.log`, kept for two weeks. `VerboseLogging` adds the details.
* **Windows event log.** Warnings and errors are written to the Application log with source `getgovroam`,
  when the app is installed with the `.msi`.

See [chapter 8 of doc/Deployment.md](doc/Deployment.md#8-troubleshooting) for what is in the diagnostics file and for common causes.

## Structure

| Folder | Contents |
| --- | --- |
| `Govroam.App` | The getgovroam app: branding (`Brand.cs`), styling and logos |
| `Eduroam.App` | The same for the geteduroam app |
| `Roam.App` | Startup code and project settings shared by the apps |
| `App.Library` | The WPF user interface and its look (`Styling`), self-installation, updates, policy settings, logging, diagnostics and the status report |
| `App.Settings` | The settings that differ per app, the names of the policy settings (`PolicyNames.cs`) and the command line options (`AppCommandLine.cs`) |
| `App.MsiCreator` | Creates the `.msi` for managed deployment, see [doc/MSICreator.md](doc/MSICreator.md) |
| `EduRoam.CLI` | The command line interface |
| `EduRoam.Connect` | The logic that talks to the discovery and the login, and that parses the profiles and configures them in Windows |
| `EduRoam.Localization` | The texts of the apps in all languages |
| `policy` | The administrative templates (`.admx`, and `.adml` in `en-US` and `nl-NL`) of both apps |
| `intune` | The detection and remediation scripts for Intune Remediations: to monitor the network per user, and to install the latest release |
| `build` | The scripts that sign (`Sign.ps1`), that create the installer (`New-Installer.ps1`) and the Intune package (`New-IntunePackage.ps1`), and that take screenshots of the app (`Get-Screenshots.ps1`) |
| `test` | The unit tests (`EduRoam.Connect.Tests`) and `.eap-config` files to test with, see [test/Readme.md](test/Readme.md) |
| `doc` | The documentation and the program flow |
| `.github` | The workflows of the automated build and of CodeQL, and the settings of Dependabot |

A new policy setting needs `App.Settings/PolicyNames.cs`, `App.Library/Utility/Policy.cs`, both `.admx` files, all `.adml` files
and [doc/Deployment.md](doc/Deployment.md). A unit test fails when the templates and the names in the code differ.

The look of the interface is set in `App.Library/Styling` (colors, buttons, controls); the colors of an app are in its own `Styling\Styling.xaml`.

## geteduroam

This repository started as a copy of geteduroam for Windows, and geteduroam is still built from the same code:
only the branding in `Eduroam.App` differs (name, logos, and the discovery at `https://discovery.eduroam.app/v3/discovery.json`).
It is kept so changes can be exchanged with the original project.

The automated build compiles geteduroam with the rest of the solution, but only packages, tests and releases getgovroam.
Everything in this document also holds for a geteduroam you build yourself, with `geteduroam` in place of `getgovroam`
in file names, folders and registry keys. Keep what exists per app (installer template, policy template) in step for both apps.

## Building

### Prerequisites

* Visual Studio 2022 or later, or the [.NET SDK](https://dotnet.microsoft.com/download) (10 or later)
* To create the installer: Windows (WiX only runs there)

### Build

The apps and the command line interface are built for two frameworks:

* `net48`: .NET Framework 4.8, which is part of Windows. One self-contained executable; this is the version that is distributed.
* `net10.0-windows10.0.18362.0`: modern .NET, which needs the .NET Desktop Runtime on the computer or a self-contained publish.

```
dotnet build EduroamApp.sln -c Release -p:Platform=x64
```

creates `Govroam.App\bin\x64\Release\net48\getgovroam.exe` (and likewise `Eduroam.App\bin\x64\Release\net48\geteduroam.exe`).
This executable can be run independently from the rest of the solution.

For Windows on ARM, build with `-p:Platform=ARM64`; the executables are then in `bin\ARM64\Release\net48`.

For modern .NET as one file without a runtime on the computer:

```
dotnet publish Govroam.App -c Release -f net10.0-windows10.0.18362.0 -r win-x64 --self-contained -p:PublishSingleFile=true
```

Use `-r win-arm64` for Windows on ARM.

### Tests

```
dotnet test test/EduRoam.Connect.Tests
```

The tests of code that uses Windows itself are skipped on other systems.

### Installer and Intune package

After building the solution, on Windows:

```
build\New-Installer.ps1 -App getgovroam -Exe Govroam.App\bin\x64\Release\net48\getgovroam.exe -Output artifacts
build\New-IntunePackage.ps1 -Msi artifacts\getgovroam.msi -Output artifacts
```

Add `-AutoStart` for an installer that starts the app at logon, and `-Platform arm64` with the ARM64 executable
for Windows on ARM. See [doc/MSICreator.md](doc/MSICreator.md).

### Version

The version of the applications is set in one place: `Directory.Build.props`. A release takes its version from its tag instead, see below.

## Automated build and releases

Every push to a branch is built on Windows by GitHub Actions ([.github/workflows/build.yml](.github/workflows/build.yml)):

1. The solution is built for x64 and for ARM64 and the unit tests are run.
2. The app is checked: it writes its diagnostics file, reports its status (also through the scripts for Intune),
   and each executable has the right platform.
3. The installers, their Intune packages, the policy templates and the scripts for Intune are created.
   Everything is attached to the run as the artifact `windows-app`.
   For a release, screenshots of the app are attached as the artifact `screenshots`.
4. The ARM64 installers are installed on a Windows on ARM machine of GitHub, where the app is started
   and uninstalled again (job `test-arm64`).
5. The x64 installer is installed over the latest published release, which it has to replace when it is newer and
   must refuse to replace when it is older. What it leaves on the computer is checked, the app is started with and
   without the settings for the start at logon, a second start has to end by itself, an installation by the user has to be
   taken over by the installed app, and it is uninstalled (job `test-x64`).

The unit tests also check that the administrative templates offer exactly the settings the app reads, in both languages.
Two other workflows keep the repository healthy: CodeQL looks for security problems in the code and the workflows
(results under *Security* > *Code scanning*), and Dependabot proposes updates of the NuGet packages and the actions once a week.

Start the workflow manually with the option *autostart* for installers that start the app at logon.

**Releasing.** Publish a release on GitHub with the version as its tag, with or without a `v` in front (`4.2.7` or `v4.2.7`).
The same build then runs for that tag and adds the files listed under [Downloads](#downloads) to the release,
when the tests of the installers succeed.

* The packages get the version of the tag, whatever the version in `Directory.Build.props` is.
* The files of a release have that version in their name. The files of the artifact of a normal build do not (`getgovroam.msi`, `getgovroam-arm64.msi`).
* Inside an `.intunewin` the installer keeps its name without the version (`getgovroam.msi`), so the install command
  in Intune stays the same for every release.
* `getgovroam-<version>-SHA256SUMS.txt` has the checksums of all files of the release.
* A release whose apps are signed also gets `getgovroam-update-amd64.json` and `getgovroam-update-arm64.json`, without
  the version in their name. Apps that the user installed read these from the latest release to find their update.
  An unsigned release does not get them: the apps would refuse the update, so it is not offered.
  The oldest version that is still supported is `MINIMAL_SUPPORTED_VERSION` at the top of the workflow.

## Signing

Code signing is built into the automated build, and is off until a certificate is available.
The build signs the executables and the installers when these repository secrets are set:

* `SIGNING_CERTIFICATE`: the code signing certificate with its private key (`.pfx`), base64 encoded
* `SIGNING_CERTIFICATE_PASSWORD`: the password of the `.pfx`

Without them the build is the same, but nothing is signed. Note that Windows SmartScreen warns the user about an unsigned app,
and that the app only updates itself to a version that is signed by the same publisher.

`build\Sign.ps1` can be used on your own computer with the same two values as environment variables.
A certificate on a hardware token or in a cloud HSM cannot be exported to a `.pfx`: sign by hand as described below,
or replace `build\Sign.ps1` by the tool of your signing service.

### By hand

* Install the **Windows SDK Signing Tools for Desktop Apps** feature of the [Windows SDK](https://developer.microsoft.com/en-us/windows/downloads/windows-sdk/);
  the other features are not needed.
* Find `signtool.exe` in `C:\Program Files (x86)\Windows Kits\10\bin\<version>\x64`.
* Sign the executable, create the installer from the signed executable, and sign the installer:

```
signtool.exe sign /tr http://timestamp.digicert.com /td sha256 /fd sha256 /a getgovroam.exe
```

The timestamp keeps the signature valid after the code signing certificate has expired.
For more information, [check this guide from DigiCert](https://www.digicert.com/kb/code-signing/signcode-signtool-command-line.htm).

## Dependencies

The dependencies are NuGet packages and are restored by the build.

* CommunityToolkit.WinUI.Notifications (https://github.com/CommunityToolkit/WindowsCommunityToolkit) ~ MIT
* Costura (https://github.com/Fody/Costura) ~ [LICENSE](Licenses/Costura_LICENSE.md)
* Fody (https://github.com/Fody/Fody) ~ [LICENSE](Licenses/Fody_LICENSE.md)
* DuoVia.FuzzyStrings by Tyler Jensen (https://www.nuget.org/packages/DuoVia.FuzzyStrings) ~ Apache-2.0
* ManagedNativeWifi by emoacht (https://github.com/emoacht/ManagedNativeWifi) ~ [LICENSE](Licenses/ManagedNativeWifi_LICENSE.md)
* Microsoft.Extensions (Configuration, DependencyInjection, Logging, Options), System.Collections.Immutable, System.Management and System.Security.Cryptography.ProtectedData (https://github.com/dotnet/runtime) ~ MIT
* Newtonsoft.Json by JamesNK (https://github.com/JamesNK/Newtonsoft.Json) ~ [LICENSE](Licenses/Newtonsoft.Json_LICENSE.md)
* NLog.Extensions.Logging (https://github.com/NLog/NLog.Extensions.Logging) ~ BSD-2-Clause
* Semver (https://github.com/WalkerCodeRanger/semver) ~ MIT
* System.CommandLine (https://github.com/dotnet/command-line-api) ~ MIT
* TaskScheduler by David Hall (https://github.com/dahall/taskscheduler) ~ MIT
* WebView2 (https://www.nuget.org/packages/Microsoft.Web.WebView2) ~ BSD-style LICENSE
* WixSharp (https://github.com/oleg-shilo/wixsharp) ~ MIT, with the WiX Toolset 3 (https://wixtoolset.org) ~ MS-RL; only used to create the installer
* xunit (https://github.com/xunit/xunit) ~ Apache-2.0; only used by the tests

## License

This project is licensed under the BSD 3-Clause License - see the [LICENSE.md](LICENSE.md) file for details.
