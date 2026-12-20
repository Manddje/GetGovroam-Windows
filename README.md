# eduroam app for Windows

This application helps set up eduroam on end-users' computers by automatically fetching and installing the required certificates.

## Structure

* **Eduroam.App**:           The "geteduroam" app: branding (`Brand.cs`), styling and logos.
* **Govroam.App**:           The "getgovroam" app: branding (`Brand.cs`), styling and logos.
* **Roam.App**:              Startup code and project settings shared by both apps.
* **App.Library**:           The WPF graphical user interface
* **App.Settings**:          The settings that differ per app
* **App.MsiCreator**:        Creates an `.msi` for managed deployment, see [doc/MSICreator.md](doc/MSICreator.md)
* **EduRoam.CLI**:           The "eduroam" command line interface
* **EduRoam.Connect**:       The logic interfacing with the discovery api, and the logic to parse and configure the various profiles into windows.
* **EduRoam.Localization**:  The localization resources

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

Started from any folder, the app installs itself, after a change to the system has been made, to `%LOCALAPPDATA%\geteduroam`.
It adds itself to the installed programs and registers a task with the task scheduler that renews the client certificate before it expires.

For managed computers the app can be installed for all users with an `.msi`, and configured through the registry.
See [doc/Deployment.md](doc/Deployment.md).

Only wireless networks are configured; wired 802.1X is not supported.


## Getting started

### Prerequisites

 * Visual Studio 2022 or later, or the [.NET SDK](https://dotnet.microsoft.com/download) (10 or later)
 * To build the installer: Windows (WiX only runs there)

### Building

The apps and the command line interface are built for two frameworks:

 * `net48`: .NET Framework 4.8, which is part of Windows. One self-contained executable; this is the version that is distributed.
 * `net10.0-windows10.0.18362.0`: modern .NET, which needs the .NET Desktop Runtime on the computer or a self-contained publish.

```
dotnet build EduroamApp.sln -c Release -p:Platform=x64
```

creates `Govroam.App\bin\x64\Release\net48\getgovroam.exe` (and likewise `geteduroam.exe`).
This executable can be run independently from the rest of the solution.

For Windows on ARM, build with `-p:Platform=ARM64`; the executables are then in `bin\ARM64\Release\net48`.
A computer with an ARM processor needs this build: the x64 build starts there, but tells the user
it is the wrong version and does not configure the network. The ARM64 build needs Windows 11 on ARM,
which has .NET Framework 4.8.1 (the first version that runs on ARM64).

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

### Version

The version of the applications is set in one place: `Directory.Build.props`.

### Automated build

Every push is built on Windows by GitHub Actions (`.github/workflows/build.yml`): the solution is built,
the tests are run and the installers, their Intune packages (`.intunewin`) and the policy templates
(`-admx.zip`, see [Deployment](doc/Deployment.md)) are created. They are attached to the run
as the artifact `windows-app`. Start the workflow manually with the option *autostart* for installers
that start the app at logon.

When a release is published on GitHub, the same build runs for the tag of the release and adds the applications,
the installers, the Intune packages and the policy templates to the release. The packages get the version
of the tag, with or without a `v` in front (`4.2.7` or `v4.2.7`), whatever the version in `Directory.Build.props` is.
The files of a release have that version in their name as well: `getgovroam-4.2.7.msi`, `getgovroam-4.2.7-arm64.msi`.
Inside an `.intunewin` the installer keeps its name without the version (`getgovroam.msi`), so the install command
in Intune stays the same for every release.

The build signs the executables and installers when these repository secrets are set:

 * `SIGNING_CERTIFICATE`: the code signing certificate with its private key (`.pfx`), base64 encoded
 * `SIGNING_CERTIFICATE_PASSWORD`: the password of the `.pfx`

Without them the build is not signed. A certificate on a hardware token or in a cloud HSM cannot be
exported to a `.pfx`; sign by hand as described below, or replace `build\Sign.ps1` by the tool of your signing service.
The same scripts can be used on your own computer: `build\Sign.ps1` and `build\New-Installer.ps1`.

Everything is built for x64 and for ARM64. The files for ARM64 have `-arm64` in their name
(`getgovroam-arm64.exe`, `getgovroam-arm64.msi`, `getgovroam-arm64.intunewin`), the files for x64 have no addition.
The ARM64 packages are installed and the applications are started on a Windows on ARM machine of GitHub (job `test-arm64`);
a release only gets its packages when that succeeds.


## Signing

When you have a hardware token, you can sign the application

 * Download and install the [Microsoft Windows SDK 10](https://developer.microsoft.com/en-us/windows/downloads/windows-10-sdk)
   * You need to install the **Windows SDK Signing Tools for Desktop Apps** feature, you can disable all the other features
 * Go to **C:\Program Files (x86)\Windows Kits\10\bin** and find the latest **10.x** version, at the time of writing it's **10.0.18362.0**
 * Inside the **10.x** folder, there's a folder **x64** and in there is a file **signtool.exe**

(actually, just go to **C:\Program Files(x86)** and search for **signtool.exe** and use the one that's in an **x64** directory)

Sign by running in the directory containing geteduroam.exe/getgovroam.exe:

	"C:\Program Files (x86)\Windows Kits\10\bin\10.x\x64\signtool.exe" sign /tr http://timestamp.digicert.com /td sha256 /fd sha256 /a geteduroam.exe

You can drag files to the command window to write their whole paths.

The timestamp is needed so that the signature remains valid even when the code signing certificate expires

For more information, [check this guide from Digicert](https://www.digicert.com/kb/code-signing/signcode-signtool-command-line.htm)

## Dependencies

These dependencies are managed with `NuGet`, native to Visual Studio. The exception being ManagedNativeWifi which has been cloned and patched.

* Costura (https://github.com/Fody/Costura) ~ [LICENSE](Licenses/Costura_LICENSE.md)
* Fody (https://github.com/Fody/Fody) ~ [LICENSE](Licenses/Fody_LICENSE.md)
* DuoVia.FuzzyString by Tyler Jensen (https://www.nuget.org/packages/System.Collections.Immutable/) ~ Apache-2.0
* Geolocation by Schott Schluer (https://github.com/scottschluer/geolocation) ~ [LICENSE](https://www.nuget.org/packages/Geolocation/1.2.1/license)
* ManagedNativeWifi by emoacht (https://github.com/emoacht/ManagedNativeWifi) ~ [LICENSE](Licenses/ManagedNativeWifi_LICENSE.md)
* Newtonsoft.Json by JamesNK (https://github.com/JamesNK/Newtonsoft.Json) ~ [LICENSE](Licenses/Newtonsoft.Json_LICENSE.md)
* SingleInstanceApp by Taylor Jonl (https://github.com/taylorjonl/SingleInstanceApp) 
* System.Collections.Immutable (https://www.nuget.org/packages/System.Collections.Immutable/) ~ MIT LICENSE
* System.CommandLine (https://github.com/dotnet/command-line-api) ~ MIT LICENSE
* System.Runtime.InteropServices (https://dot.net/) ~ [LICENSE](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm)
* WebView2 (https://www.nuget.org/packages/Microsoft.Web.WebView2) ~ BSD-style LICENSE
* TaskScheduler by David Hall (https://github.com/dahall/taskscheduler) ~ MIT LICENSE
 
## License

This project is licensed under the BSD 3-Clause License - see the [LICENSE.md](LICENSE.md) file for details.
