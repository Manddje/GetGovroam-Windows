# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

### Added
* A user who installed the app themselves moves to the installation for all users once the `.msi` is deployed: the network configuration stays, the scheduled tasks and the file type are handed over, and the app, start menu entry and installed-apps entry in the profile are removed. See doc/Deployment.md
* Managed deployment: the `.msi` installs for all users in Program Files, adds a start menu entry and replaces older versions. See doc/Deployment.md
* Registry settings `InstitutionId` and `ProfileId` to preselect the organisation, next to `DisableAutoUpdate`
* Single sign-on: with the registry setting `EmbeddedLogin` the login is shown in a window of the app (WebView2) that logs in with the Windows account
* `/autoconfigure` and the `--autostart` option of the MSI creator start the app at logon for users that are not configured yet
* `/cleanup` removes the Wi-Fi profile, certificates and scheduled task of the user
* The apps and the CLI can also be built for .NET 10
* Troubleshooting: the menu item "Save diagnostics for the helpdesk" and `/diagnostics` save a .zip with the log files and the state of the Wi-Fi profiles, certificates and scheduled tasks, without secrets. See doc/Deployment.md
* The installation of the certificates and Wi-Fi profiles is written to the log file, and every run starts with the version and the settings
* Registry setting `VerboseLogging` to log every step
* Warnings and errors are written to the Windows event log when the app is installed with the `.msi`
* Scripts for an Intune remediation that installs the latest release from GitHub (`Detect-AppVersion.ps1`, `Install-LatestVersion.ps1`). See doc/Deployment.md
* The automated build also creates the apps, installers and Intune packages for Windows on ARM (`-arm64`), and tests them on Windows on ARM

* Automated build (GitHub Actions) with unit tests, installers and optional signing
* The packages are added to a release when it is published on GitHub, with the version of its tag in the applications and in the file names
* The automated build only packages and releases getgovroam; geteduroam is still compiled
* Administrative templates (ADMX, English and Dutch) for the settings, for Group Policy and Intune, in the folder policy
* Registry settings `UpdateSource` and `UpdateUrl` (and the setting "Update source" in the administrative templates) choose where the app looks for updates: off, the website, the releases on GitHub or your own server. They are only read from `HKEY_LOCAL_MACHINE`
* A signed release on GitHub describes itself as an update (`getgovroam-update-amd64.json`, `-arm64.json`)
* `/status [file]` tells with its exit code whether the network of the user is configured, the certificate is valid and the renewal works, and saves the details as JSON. With a detection and a remediation script for Intune Remediations in the folder intune, also in a release as `getgovroam-intune.zip`. See doc/Deployment.md
* The user is told right away, at most once a day, when the certificate cannot be renewed without logging in again; the start page says so too
* The version is set in one place, Directory.Build.props
* Accessibility: buttons with only an icon, inputs, lists and logos have a name for screen readers, status texts and notifications are announced when they change, the app follows the high contrast colors of Windows, and it stays sharp on screens with different scaling (per-monitor DPI awareness)
* Registry settings (also in the administrative templates) `AutoStart`, `DisableEapConfigFile`, `HideRemoveOptions` and `HelpUrl`: show the app at logon, do not allow configuration files, hide the menu items that remove the configuration, and open the help page of your own helpdesk
* `/autostart`, which the `.msi` runs at logon: shows the app like `/autoconfigure`, but only when the setting `AutoStart` is on. Starting at logon no longer needs a package of its own
* The automated build installs the x64 installer over the latest published release, checks what it leaves on the computer and how the app starts (job `test-x64`); unit tests for the command line and for the administrative templates against the settings the app reads
* A release gets a file with the SHA-256 checksums of its files
* The private key of the client certificate is kept in the TPM when the computer has one that takes the key and signs correctly with it; otherwise it is kept by Windows on disk as before. `/status` (`keyProtection`), the diagnostics file and the log tell where the key is. A user that is already configured gets the key in the TPM with the next renewal
* CodeQL code scanning and Dependabot updates for the NuGet packages and the GitHub Actions
* While the user logs in in the webbrowser, the app offers to open the browser again and to copy the login address. A browser that cannot be started no longer ends the login (geteduroam issue 89, after pull request 91)
* Screen readers: the button of each root certificate names its certificate, the certificate page has a title, the buttons to select another profile tell which one is selected, and the keyboard focus moves to the next step on the profile and certificate pages (after geteduroam pull request 104 by alexmroach)

### Changed
* Reading the client certificate no longer leaves a copy of its private key behind in Windows each time; only the certificate that is installed keeps its key. A key in the TPM is removed with its certificate
* The app shows one window per user: started while it is running, it brings the window that is there to the front instead of opening a second one
* The message that the app is uninstalled is shown by the app itself, no longer by `mshta` with VBScript, which is often blocked on managed computers and is being removed from Windows
* getgovroam looks for updates in the releases of this repository on GitHub instead of on getgovroam.nl, and only a signed release is offered. An installation in Program Files does not ask for updates at all
* The renewal of the certificate tries again after 30 seconds, 2 and 5 minutes when the server cannot be reached, also runs at logon, and tells a refusal of the server (the user has to log in again) from a server that cannot be reached. A server that sends no new refresh token no longer makes the app forget the current one
* With the organisation set by the administrator (`InstitutionId`) the app goes to the login by itself for a user without a network configuration, and installs the certificates without a click per certificate
* The commands `/refresh`, `/status`, `/diagnostics`, `/cleanup` and `/certificate-notify` end with exit code 0 when they did what was asked, instead of always 1. `/refresh` ends with 13 when the user has to log in again and 20 when the server could not be reached
* A contemporary look for the interface: rounded buttons, inputs and lists with hover, pressed and focus states, labels above the inputs, a menu and scroll bars in the same style. The colors are set per app in its `Styling.xaml`
* The automated build saves screenshots of the app (artifact `screenshots`), to review a change of the interface
* An update is only installed when it is downloaded over https and signed by the same publisher
* Only https is accepted for profiles, tokens and login pages
* The refresh token is stored encrypted (DPAPI); existing tokens are converted
* The login waits at most 15 minutes, ignores requests that do not belong to it and falls back to 127.0.0.1 when IPv6 loopback is not available
* Failed logins and updates are shown to the user; errors are written to the log file
* The certificate is checked twice instead of six times a day
* Eduroam.App and Govroam.App share their startup code; all projects use the SDK project format
* Updated NuGet packages (Microsoft.Extensions 10, System.CommandLine 2.0, CommunityToolkit notifications)

### Fixed
* Typing errors in an English message and in comments (after geteduroam pull request 44)
* A failed connection is no longer always reported as "out of range": when the network is in range, the app says that connecting did not succeed and how to try again. The message names the network instead of the app, and the app waits up to 30 seconds for the connection when the network is in range (geteduroam issues 97 and 102)
* An expired account is shown as expired, not as valid for a negative number of minutes; the remaining time is no longer too low for accounts that expire within two days (geteduroam issue 32)
* An `.eap-config` file next to the app is only opened at startup when it is the only one in that folder and the folder is not the Downloads or Desktop folder, and never when the setting `DisableEapConfigFile` is on (geteduroam issue 96)
* Crash when a user installs the app in a Windows profile in which no app was installed for the user before
* Crash when the login is refused or cancelled in the browser
* Crash in the certificate notification when no expiry date is known
* File association and uninstall command with a space in the path

### Removed
* The 3.x projects WpfApp and EduroamConfigure

## 4.0.0

geteduroam 4.0.0 & getgovroam 4.0.0

### Changed
* Upgrade to .NET 6.0
* Refactored WPF from using code-behind to MVVM.
* Refactored configuration/connection logic

### Removed 
* Geo-location logic

## [geteduroam 3.2.10](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.10)

### Fixed
* NullPointerException when OuterIdentity is not set

### Changed
* Updated ManagedNativeWifi, is now a NuGet package
* Updated NuGet packages
* Updated target to Visual Studio 2022
* Removed code for running in the background; this was never needed


## [geteduroam 3.2.9](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.9)

### Fixed
* Fix Back button not working after opening an .eap-config file manually
* Drop realm from OuterIdentity for PEAP-MSCHAPv2, as Windows adds the realm itself

#### Changed
* Handle discovery "seq" as string, not integer; this prevents a crash when seq cannot be parsed as integer
* Prevent disabling CA checking; this was not possible but now the code path is also removed
* Handle more network errors when loading the discovery file
* Remove nonsensical TTLS-EAP-PEAP-MSCHAPv2 method; there doesn't seem to be a server that supports this
* Send `Connection: Close` header when retrieving the discovery


## [geteduroam 3.2.8](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.8)

### Fixed

* Fix some devices failing with ErrorCode 1206


## [geteduroam 3.2.7](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.7)

**This version is production ready, but not yet released as a signed executable.**

You can continue to use geteduroam 3.2.6 for now; this version consists mainly of fixes under the hood.

### Fixed

* Prevent a hard crash when no Wi-Fi adapter is available

### Changed

* Refactors for simpler authentication flows


## [geteduroam 3.2.6](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.6)

### Fixed

* A bug where the outer ID was not set for PEAP (but only TTLS)


## [geteduroam 3.2.5.1](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.5.1)

### Changed

* User interface improvements
* Consistently use services from eduroam.app (not from the geteduroam.app)

### Fixed

* Prevent crash when pressing No on a certificate prompt

### Removed

* Unused images


## [geteduroam 3.2.5](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.5)

### User interface

* Hide advanced UI elements
* Focus on important UI elements
* Support SVG logos
* Allow uninstalling from within the UI

### Wi-Fi and eduroam settings

* Remove authentication method filter for HS20
* (Windows supports the same methods for SSIDs and HS20)
* Configure Wi-Fi network as non-hidden
* Identify institution by id field instead of cat_idp field

### Stability

* Prevent random crash obtaining the version number
* Geolocation and discovery download can be done in parallel
* Retry discovery download if failed earlier
* Fix a bug where the geo web API was used more than once
* Prevent calling geo web API if the local geo API has a result

### Code climate

* Replace WebClient with the newer HttpClient
* Use single HttpClient instance for resource reuse
* Groundwork for better logging in a later release
* Groundwork for using WifiManager as external dependency
* Code cleanup, prevent some edge-case bugs
* Code cleanup, fix warnings

### Known bugs

* Cannot write a log file
* Cannot configure a network for all users


## [geteduroam 3.2.4](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.4)

* Shorten the time between creating a Wi-Fi profile and adding user data to it, lowering the chance for a "enter your password" prompt from Windows.
* Prevent error code 57893 by refusing to configure TTLS-EAP-MSCHAPv2 for HS20 profiles. The profile can be made without problems, but adding user credentials to it causes the error code. TTLS-MSCHAPv2 seems to work fine, so we keep that on for now.
* Add User Agent to the HTTP client so we can keep better statistics.


## [geteduroam 3.2.3](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.3)

This is a bugfix release, where problems with Passpoint are ignored if SSID configuration succeeds.
We have made this change because it appears that some hardware does not support Passpoint, but the error returned by the Windows API seems to not be consistent across hardware.

Because of this, we cannot be sure if a problem configuring Passpoint is due to lacking hardware support, or due to a problem with the profile. The assumption is therefore that, as long as at least one SSID was configured, the problem is lacking hardware support.

* Ignore all HS20 errors if SSID configured


## [geteduroam 3.2.2](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.2)

* Show better error messages
* Use correct HTTP method for pseudo-credential
* Ignore Hotspot 2.0 errors if SSID configuration succeeded
* Fail on certificate errors during connection, do not prompt user


## [geteduroam 3.2.1](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.1)

* Prevent crashes when attempting to refresh a non-CAT profile
* Update username suggestions to support eap-config files with empty realm requirement (coming soon to CAT)


## [geteduroam 3.2.0](https://github.com/geteduroam/windows-app/releases/tag/geteduroam-3.2.0)

* During installation, do not copy NTFS attributes, so the installed .exe file has no [Zone.Identifier](https://docs.microsoft.com/en-us/openspecs/windows_protocols/ms-fscc/6e3f7352-d11c-4d76-8c39-2516a9df36e8) stream.
* Show confirmation after uninstall
* Set geteduroam on top over browser window after completing OAuth challenge
* Disable use of tray icon
* Prevent crash when no network connection is available
* Prevent uninstall failure when no profiles are installed
* Install geteduroam into Windows when a change is made to the system (so the uninstaller can roll it back)
* Improved GUI
	* Seamless header
	* Larger fonts
	* Sharp edges (disable anti-aliasing for square components)
	* Disabled buttons are lighter
	* Resizeable window (only vertical for now)
	* Better focus flow (use tab button)
	* Pressing ESC or the physical back button (only some keyboards) will take you to the previous screen
	* When searching an institute, the first match is automatically marked so you can press Enter to use it
	* Pressing up/down in institute search will move the marker in the listbox
	* Disable Next button on institute search when no institute is selected
	* Rightclick on contact details to copy them
	* Switch focus between username/password fields with arrow keys
	* Pressing enter in the username field will focus the password field
* Many cleanups


## [geteduroam 3.1.2](https://github.com/geteduroam/windows-app/releases/tag/v3.1.2)

* Rename 'refresh' to 'refresh now'
* Disable 'refresh now' button while refreshing
* Cleanup client certificates on refresh


## [geteduroam 3.1.1](https://github.com/geteduroam/windows-app/releases/tag/v3.1.1)

* OAuth cancelling no longer crashes the application
* Refresh button on Installed Profile page for OAuth refresh

### Known issues

* Refresh button not disabled while refreshing on InstalledProfile page


## [geteduroam 3.1.0](https://github.com/geteduroam/windows-app/releases/tag/v3.1.0.0)

### Changes

* Page showing currently configured profile
* UI improvements
* Force users to remove root CAs when uninstalling the application
* plenty of bug fixes

### Issues

* Missing UI for uninstalling root CA inside the application
* Cancelled OAuth session causes crash
* No button to refresh OAuth token


## [geteduroam 3.0.1](https://github.com/geteduroam/windows-app/releases/tag/V3RC2)

Second release candidate with the Wpf GUI and installation

### Notable changes

* More understandable institution browser
* Improved navigation
* Support non-svg logos
* CLI interface

### Known issues

* Does not update certificate yet
* Still no overview of the currently installed profile (if it exists)


## [geteduroam 3.0.0](https://github.com/geteduroam/windows-app/releases/tag/V3RC1)

First release candidate with the Wpf GUI and installation

### Notable changes

* geteduroam can install itself in AppData with the /install flag
* geteduroam can remove all changes it made with the /uninstall flag
* Use the new Wpf GUI framework
* Stores refresh_token in registry to update certificate later
* Many bugfixes

### Known issues

* Application shows tray icon on first start, should only show when installed
* Clicking the tray icon before the UI shows may crash the application
* Uninstall silently fails if tray icon still is running
* Does not update certificate yet
* No longer compatible with the old PoC lets-wifi implementation (will not fix, works with the newer letswifi-ca implementation
