# Managed deployment (Intune, Group Policy)

This describes how to offer getgovroam to the users of managed Windows computers.
The same holds for a geteduroam you build yourself from this code, with `geteduroam` in place of `getgovroam`;
the automated build and the releases only have getgovroam.

## 1. Build and package

1. Build the app in Release for x64 (see the [README](../README.md)) and sign `getgovroam.exe`.
2. Create the installer with the [MSI Creator](MSICreator.md) and sign the `.msi`.
3. Wrap the `.msi` as a Win32 app (`.intunewin`) for Intune: `build\New-IntunePackage.ps1 -Msi getgovroam.msi -Output .`

The automated build does all three and delivers `getgovroam.intunewin`, see the [README](../README.md).

Computers with an ARM processor (Windows 11 on ARM) need their own package: `getgovroam-arm64.msi` and
`getgovroam-arm64.intunewin`, which the automated build delivers as well. Use that file name in the commands below.
The x64 package also installs on these computers, but the app then only tells the user it is the wrong version.
In Intune, add the two packages as two apps and give each a requirement rule (*Requirements* > *Operating system architecture*:
x64 for the one, ARM64 for the other), so one group of devices can be assigned to both.
The packages have the same product, settings and detection rule; never install both on one computer.

| Setting | Value |
| --- | --- |
| Install command | `msiexec /i getgovroam.msi /qn` |
| Uninstall command | `msiexec /x getgovroam.msi /qn` |
| Install behaviour | System |
| Detection | File `%ProgramFiles%\getgovroam\getgovroam.exe` exists, version at least the deployed version |

An installation in Program Files is recognised as a managed installation: the app does not copy
itself to the user profile, does not add its own start menu entry and does not update itself.
Deploy a package with a higher version number to update; it replaces the installed version.

### Users who installed the app themselves

A user may have installed the app before you deploy it: it is then in `%LOCALAPPDATA%\getgovroam`, with its own
start menu entry, entry in the installed apps and scheduled tasks, and it updates itself. Nothing has to be removed
beforehand. Once the package is installed, the installation in Program Files takes over for that user:

* The network configuration of the user stays as it is: the Wi-Fi profile, the certificates and the login are not
  touched, and the user does not have to log in again.
* The scheduled tasks that renew the certificate and warn about its expiry are registered again, to start the app in Program Files.
* The app in the profile, its start menu entry and its entry in the installed apps are removed; `.eap-config` files
  open with the app in Program Files. The log files in `%LOCALAPPDATA%\getgovroam` stay.
* From then on the app does not update itself for that user anymore: you update it by deploying a package.

This happens per user, the first time the app runs for that user after the package is installed: at the next logon
(the package starts the app at logon), when the user starts the app, when a scheduled task runs or when the
Intune scripts of chapter 7 run. A copy in the profile that has this behaviour too (versions after 4.2.6) hands over by itself: started
by the user or by its scheduled task, it starts the app in Program Files instead. An older copy keeps working until the next logon;
until then the user can see two start menu entries.

The app in Program Files takes over whatever its version is, also when the user had a newer one. Keep the deployed
package up to date to avoid setting users back. The transition is written to the log file of the user.

## 2. Settings

Settings are registry values. They are read from these keys, the first one that has the value wins:

1. `HKEY_LOCAL_MACHINE\Software\Policies\getgovroam`
2. `HKEY_LOCAL_MACHINE\Software\getgovroam`
3. `HKEY_CURRENT_USER\Software\Policies\getgovroam`
4. `HKEY_CURRENT_USER\Software\getgovroam`

| Value | Type | Meaning |
| --- | --- | --- |
| `InstitutionId` | String | Id of your organisation in the discovery. The user does not have to search for the organisation; the app goes straight to the profile or the login. |
| `ProfileId` | String | Id of the profile to use. Only needed when the organisation has more than one profile; without it the user chooses. |
| `EmbeddedLogin` | DWORD | `1` = show the login page in a window of the app instead of in the web browser, see [Single sign-on](#3-single-sign-on). |
| `AutoStart` | DWORD | `1` = show the app at logon to a user who has no network configuration yet. Needs `InstitutionId` and the installation with the `.msi`, see [Single sign-on](#3-single-sign-on). |
| `DisableEapConfigFile` | DWORD | `1` = the user cannot configure a network from an `.eap-config` file: the menu item is hidden, and a file opened with the app or lying next to the app is ignored. |
| `HideRemoveOptions` | DWORD | `1` = the menu does not show *Remove profile*, *Remove root certificates* and *Uninstall*. The options for administrators, like `/cleanup` and `/uninstall`, keep working. |
| `HelpUrl` | String | The `http(s)` address that *Help* in the menu opens, for example the page of your own helpdesk, instead of the help of getgovroam. |
| `DisableAutoUpdate` | DWORD | `1` = never check for or install updates. On when set in any of the keys. Not needed for an installation in Program Files. |
| `UpdateSource` | String | Where the app looks for updates: `off`, `website` (getgovroam.nl), `github` (the releases of the app on GitHub, the default) or `custom`. Only read from `HKEY_LOCAL_MACHINE`, see [Updates](#updates). |
| `UpdateUrl` | String | The `https` address of your own update server, for `UpdateSource` = `custom`. Only read from `HKEY_LOCAL_MACHINE`. |
| `VerboseLogging` | DWORD | `1` = write every step to the log file, see [Troubleshooting](#8-troubleshooting). On when set in any of the keys. |

The ids are in the discovery file (`https://getgovroam.nl/v3/discovery.json` for getgovroam):
`id` of the entry of your organisation, and `id` of one of its `profiles`.
When the id is not found (anymore) the user gets the normal search screen.

Example, to be run in system context:

```
reg add HKLM\Software\Policies\getgovroam /v InstitutionId /t REG_SZ /d "<id of the organisation>" /f
```

### Updates

An installation in Program Files never updates itself: deploy a package with a higher version.
An app that a user installed themselves (in `%LOCALAPPDATA%\getgovroam`) looks for a newer version when it is started
and offers it to the user. `UpdateSource` chooses where it looks:

| `UpdateSource` | The app reads |
| --- | --- |
| not set, or `github` | `https://github.com/Manddje/getgovroam-windows/releases/latest/download/getgovroam-update-amd64.json` (or `arm64`). The file is only part of a release whose apps are signed, so an unsigned release is never offered |
| `website` | `https://getgovroam.nl/windows/amd64/update.json` (or `arm64`) |
| `custom` | `<UpdateUrl>/windows/amd64/update.json` (or `arm64`) on your own server, in the same format: `currentVersion`, `minimalSupportedVersion` and an `https` `downloadUrl` in an object named `http://letswifi.app/update#v1` |
| `off` | Nothing, like `DisableAutoUpdate` |

* The two settings are only read from `HKEY_LOCAL_MACHINE` (`Software\Policies\getgovroam`, then `Software\getgovroam`).
  A user, or software running as the user, can write to the keys of the user and must not be able to point the app to another server.
* A value that cannot be used (an unknown source, an address that is not `https`) turns updates off; the reason is in the log
  and in `report.txt` of the diagnostics, on the line "Updates".
* Whatever the source: the update is downloaded over `https`, must have a valid signature and, when the running app is signed,
  the same publisher. An unsigned app has no publisher to compare with and accepts any validly signed update from its source.

```
reg add HKLM\Software\Policies\getgovroam /v UpdateSource /t REG_SZ /d off /f
```

### Administrative templates (ADMX)

The settings are also available as an administrative template, so they can be set in the Group Policy
editor and in Intune instead of as loose registry values. The templates are in the folder [policy](../policy)
and in `getgovroam-admx.zip`, which the automated build makes and adds to a release:

```
getgovroam.admx
en-US\getgovroam.adml
nl-NL\getgovroam.adml
```

The template writes to `Software\Policies\getgovroam`, of the computer (`HKEY_LOCAL_MACHINE`) or of the user
(`HKEY_CURRENT_USER`); every setting is available for both, except "Update source", which is only there for the computer.
Prefer the computer: it takes precedence.

**Group Policy (Active Directory).** Copy the contents of the zip to the Central Store of the domain,
`\\<domain>\SYSVOL\<domain>\Policies\PolicyDefinitions` (or to `C:\Windows\PolicyDefinitions` of one computer,
for local policy). The settings are then in the Group Policy editor under
*Computer Configuration* or *User Configuration* > *Policies* > *Administrative Templates* > *getgovroam*.

**Intune.**

1. *Devices* > *Manage devices* > *Configuration* > tab *Import ADMX* > *Import*.
   Upload `getgovroam.admx` and `en-US\getgovroam.adml`. Intune only takes the English language file.
   The template does not depend on other templates (like `Windows.admx`).
2. When the import has the status *Available*: *Create* > *New policy* > platform *Windows 10 and later*,
   profile type *Templates* > *Imported Administrative templates*.
3. Set the settings under *Computer Configuration* > *getgovroam* and assign the policy to a group of devices.

To change to a newer version of the template in Intune, remove the policies that use it and the import, and import the new one.

## 3. Single sign-on

With `EmbeddedLogin` the login page is shown in a window of the app (WebView2). That window offers
the Windows account of the user to the login page. When your identity provider is Microsoft Entra ID
and the computer is Entra joined (or hybrid joined), the user is logged in without entering credentials.
With another identity provider the user logs in as usual, in the window.

* The WebView2 runtime is needed. It is part of Windows 11 and of current Windows 10 installations.
  Without it the app uses the web browser, as it does without this setting.
* The window shows the name of the server the user is on in its title, and only opens `https` pages.
* The server may ask the user to approve the request; that remains one click.

To have the app start by itself, turn on the setting `AutoStart`.
At logon the app then shows itself when `InstitutionId` is set and the user has no network configuration yet,
and does nothing otherwise. Together with `EmbeddedLogin` a new user gets the app at the first logon, is logged in,
and is connected without pressing a button in the app (see [What the user does](#4-what-the-user-does)).

The `.msi` makes this possible: it has Windows run `"C:\Program Files\getgovroam\getgovroam.exe" /autostart`
at every logon (a value in `HKLM\Software\Microsoft\Windows\CurrentVersion\Run`), which ends right away unless
`AutoStart` is on. A package that is built with `--autostart` (see [MSI Creator](MSICreator.md)) runs `/autoconfigure`
instead, which does not look at the setting: use that when you cannot deploy settings.

The app shows one window per user. When it is started while it is running, for example at logon and again
by the user, the window that is there comes to the front.

## 4. What the user does

Every user starts the app once (or it is started for them, see above) and logs in. The app then, for that user:

* installs the Wi-Fi profile and the certificates;
* registers a scheduled task that renews the client certificate (it runs twice a day and at logon, and only
  does something when the certificate is about to expire).

There is no mode that configures the network without the user.

**The private key is kept in the TPM** when the computer has one. The key of the client certificate then cannot
be read or copied: the login to the network only works from this computer, also for someone who got hold of the
files or the Windows account of the user. Nothing has to be set for this, and the certificate stays the certificate
of the user, in the certificate store of the user.

* Without a TPM, or when the TPM does not take the key or does not sign with it the way a server accepts (the app
  tries that once before it uses the key), the key is kept by Windows on disk, protected with the Windows account,
  as in older versions. The network works either way.
* The server makes the key and sends it with the certificate, over https. The key is moved into the TPM when the
  certificate is installed, and no copy is kept outside it.
* A user who was configured by an older version gets the key in the TPM with the next renewal of the certificate,
  or right away with `getgovroam.exe /refresh /force`.
* Where the key is kept is in the log file, in the diagnostics file and in `keyProtection` of `/status`
  (`tpm` or `software`), see [Monitoring with Intune](#7-monitoring-with-intune).

**With `InstitutionId` set the app does not wait for the user where there is nothing to choose:**

* A user without a network configuration who starts the app goes straight to the login, instead of to the start page
  with its button. When the app was started at logon (`/autoconfigure`) this only happens with `EmbeddedLogin`:
  a web browser that opens by itself at logon is not what a user expects, so then the start page waits for the user.
* The certificates of your organisation are installed without a click per certificate. Windows itself still asks the user
  to confirm a root certificate that is new to the computer.
* What remains is what only the user can do: log in when single sign-on does not do that, an approval page of the server,
  and that confirmation of Windows.

Deploy the root certificate of your RADIUS server with an Intune certificate profile beforehand;
the user then does not get the Windows warning about installing a root certificate.

### Renewal of the certificate

The scheduled task renews the certificate in the last third of its lifetime, without the user.

* When the server cannot be reached, the app tries again after 30 seconds, 2 minutes and 5 minutes, and otherwise
  at the next run: twice a day, at logon, and as soon as possible after a run that was missed.
* When the server refuses the stored login (it is revoked or expired), or the organisation has a new root certificate,
  only the user can solve it. The user gets a notification right away, at most once a day, and the start page of the app
  says that logging in again is needed. The app does not ask the server again more than once a day.
* Ten days before the end the user gets a daily notification anyway, as before.

An installation that was configured by an earlier version gets the trigger at logon the first time its task runs.

## 5. Network requirements

* `https://getgovroam.nl` (discovery) and the login page of your identity provider. Only `https` is accepted.
* The login uses a listener on the loopback address of the computer (`[::1]`, or `127.0.0.1`
  when IPv6 loopback is not available). The browser must be able to reach it. Not used with `EmbeddedLogin`.

## 6. Removing

The package removes the application only. The Wi-Fi profile, client certificate and scheduled
task belong to the user and are removed per user, before the package is uninstalled:

```
"%ProgramFiles%\getgovroam\getgovroam.exe" /cleanup
```

Run it in the context of the user (for example an Intune script that runs with the logged-on
credentials). Add `/force` to also remove the root certificate the app installed.

## 7. Monitoring with Intune

`getgovroam.exe /status` tells the state of the network of the current user with its exit code.
Run it in the context of the user; in system context it describes the system account.

| Exit code | Status | Meaning |
| --- | --- | --- |
| 0 | `Ok` | The network is configured and nothing needs attention |
| 10 | `NotConfigured` | The user has not configured the network (yet) |
| 11 | `ExpiresSoon` | The certificate expires within ten days and is not renewed yet |
| 12 | `Expired` | The certificate is expired |
| 13 | `NeedsLogin` | The certificate cannot be renewed until the user logs in again |
| 14 | `WifiProfileMissing` | The Wi-Fi profile is not in Windows anymore |
| 1 | | The status could not be determined, or the app is a version without `/status` |

When more than one applies, the one that stops the network first is reported, in the order 10, 12, 14, 13, 11.
With a file name the details are saved as JSON:

```
"%ProgramFiles%\getgovroam\getgovroam.exe" /status "%TEMP%\getgovroam-status.json"
```

```json
{
  "application": "getgovroam",
  "version": "4.2.7",
  "computer": "PC-0123",
  "user": "CONTOSO\\jansen",
  "checkedAt": "2026-12-20T12:00:00+01:00",
  "status": "NeedsLogin",
  "exitCode": 13,
  "description": "The certificate cannot be renewed until the user logs in again",
  "configured": true,
  "organisation": "Gemeente Voorbeeld",
  "organisationId": "example.nl",
  "profileId": "12",
  "certificateValidFrom": "2026-06-25T10:00:00+02:00",
  "certificateValidUntil": "2027-01-05T10:00:00+01:00",
  "daysLeft": 15,
  "wifiProfileInstalled": true,
  "keyProtection": "tpm",
  "renewal": {
    "automatic": true,
    "needsLogin": true,
    "lastAttempt": "2026-12-20T09:01:12+01:00",
    "lastSuccess": null,
    "lastResult": "AccessDenied",
    "failures": 3
  },
  "managedInstallation": true
}
```

`wifiProfileInstalled` is `null` when Windows cannot tell, for example on a computer without a Wi-Fi adapter.
`keyProtection` tells where the private key of the client certificate is kept: `tpm` when it cannot leave the computer,
`software` when Windows keeps it on disk.
The file has the name of the user and the computer, and no passwords, keys or tokens.

### Remediations

The folder [intune](../intune), and `getgovroam-intune.zip` of a release, have two scripts for
*Devices* > *Scripts and remediations* > *Remediations* in Intune:

| Script | What it does |
| --- | --- |
| `Detect-NetworkStatus.ps1` | Runs `/status` and writes one line, for example `NeedsLogin (13): The certificate cannot be renewed until the user logs in again \| Gemeente Voorbeeld \| certificate until 2027-01-05 (15 days)`. Exit code 0 when the status is `Ok` or the app is not installed, otherwise 1 |
| `Repair-NetworkStatus.ps1` | Renews the certificate when it expires soon, is expired or the Wi-Fi profile is missing. When only the user can solve it (not configured, expired, log in again) it starts the app for the user |

1. Create a remediation with the detection script, and the remediation script when you want Intune to act and not only report.
2. *Run this script using the logged-on credentials*: **Yes**. *Run script in 64-bit PowerShell*: **Yes**.
3. Assign it to a group and choose a schedule, for example daily.

The line of the detection script is in the column *Pre-remediation detection output* of the device status of the remediation
(add the column with *Columns*), per device and user, and can be exported.

* To only report users who have a problem, and not users who never configured the network, add `'NotConfigured'`
  to `$acceptable` at the top of the detection script.
* To never show the app to the user from the remediation, set `$showApp` to `$false` at the top of the remediation script.
* Both scripts find the app in Program Files and in the profile of the user.

The exit code of `/refresh` can be used in your own scripts: 0 when the certificate is renewed or there was nothing to do,
13 when the user has to log in again, 20 when the server could not be reached.

### Installing the latest release with Intune

The folder [intune](../intune), and `getgovroam-intune.zip` of a release, have two more scripts for a second remediation.
It installs the latest release from GitHub, so you do not have to deploy a new package for every version:

| Script | What it does |
| --- | --- |
| `Detect-AppVersion.ps1` | Compares the app in Program Files with the latest release on GitHub and writes one line, for example `getgovroam 4.2.9 is installed, the latest release is 4.3.0`. Exit code 1 when the app is older or not installed, otherwise 0 |
| `Install-LatestVersion.ps1` | Downloads the `.msi` of the latest release for the processor of the computer (x64 or ARM64), checks it against the checksums of the release and installs it without showing anything |

1. Create a remediation with both scripts.
2. *Run this script using the logged-on credentials*: **No**, installing needs the system account. *Run script in 64-bit PowerShell*: **Yes**.
3. Assign it to a group with a schedule, or run it for one device: open the device in Intune and choose *Run remediation* in the menu (**...**).

* The computer needs to reach `https://github.com` and the server GitHub sends downloads to (`objects.githubusercontent.com` or `release-assets.githubusercontent.com`).
  Without internet the detection script reports that and ends with exit code 0.
* To only update computers that have the app, and not install it on the others, set `$installWhenMissing` to `$false`
  at the top of the detection script.
* A `.msi` with a signature that is not valid is never installed. Set `$requireSignature` to `$true` at the top of
  the remediation script to also refuse a `.msi` that is not signed.
* The log of the installer is in `C:\Windows\Temp\getgovroam-install.log`.
* When the app is also deployed as a Win32 app with a detection rule on the version, a newer version satisfies that rule.
* `Install-LatestVersion.ps1` can also be run by hand, in a PowerShell that is started as administrator.

## 8. Troubleshooting

### Diagnostics file

The quickest way to see what is wrong for a user is the diagnostics file. The user chooses
**Save diagnostics for the helpdesk...** in the menu of the app (the button at the top left of the window).
The file `getgovroam-diagnostics-<date>-<time>.zip` is saved on the desktop and shown in Explorer.

Without the user at the keyboard, run this in the context of the user (for example an Intune script that runs
with the logged-on credentials):

```
"%ProgramFiles%\getgovroam\getgovroam.exe" /diagnostics "C:\Temp\getgovroam-diagnostics.zip"
```

With a file name nothing is shown. Without one the file goes to the desktop and Explorer opens.
Run in system context the file describes the system account, which has no Wi-Fi configuration of its own.

| In the file | What it tells |
| --- | --- |
| `report.txt` | Version, Windows version, where the app looks for updates, the settings of the administrator and where they are set, the organisation and profile of the user and until when the certificate is valid, how the last renewals went and the status of [Monitoring with Intune](#7-monitoring-with-intune), the Wi-Fi adapters, the profiles the app installed and whether they are still in Windows and in range, all other Wi-Fi profiles, the certificates the app installed and whether they are still there, the scheduled tasks and their last result |
| `wlan-events.txt` | What Windows itself logged about Wi-Fi in the last 24 hours (`Microsoft-Windows-WLAN-AutoConfig/Operational`). When the network refuses the login, the reason is here |
| `profiles\*.xml` | The Wi-Fi profiles the app installed, as Windows has them |
| `logs\*.log` | The log files of the app |

The file has no passwords, private keys or tokens. It does have the name of the user and the computer, the user name
for the network, and the names of the Wi-Fi networks the computer knows and connected to in the last day.

### Log file

The app writes a log per day in `%LOCALAPPDATA%\getgovroam\getgovroam-<date>.log`; two weeks are kept.
The log is per user: what runs in system context writes in the profile of the system account.

Every run starts with a line with the version, the arguments and the settings of the administrator.
The installation of the certificates and the Wi-Fi profiles, connecting, refused updates, refused (non-https)
addresses and failed logins or certificate renewals are in it, with the error code of Windows when Windows refuses something.

Set `VerboseLogging` to `1` (see [Settings](#2-settings); "Log every step" in the administrative template) to also log the details, such as the Wi-Fi profile that is
handed to Windows and certificates that were already installed. It takes effect the next time the app starts.
Credentials are never logged.

```
reg add HKLM\Software\Policies\getgovroam /v VerboseLogging /t REG_DWORD /d 1 /f
```

### Windows event log

Warnings and errors are also written to the **Application** log of Windows with source `getgovroam`, so they can be
read remotely or collected by your monitoring. The event id is `2000` for a warning and `3000` for an error.

```
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'getgovroam' } -MaxEvents 50
```

The source is registered by the `.msi`. An installation without the `.msi` does not write to the event log, unless
an administrator registers the source once: `New-EventLog -LogName Application -Source getgovroam`.

### Common causes

| What you see | Where to look |
| --- | --- |
| The app does not go to the organisation by itself | `report.txt`, settings of the administrator: is `InstitutionId` there, and in which key |
| The profile is installed but there is no connection | `report.txt`: is the network in range and are the credentials installed. `wlan-events.txt`: the reason of the refusal. Another profile for the same network in "All Wi-Fi profiles" can get in the way |
| It worked and stopped | `report.txt`: is the certificate expired, what was the last attempt to renew it ("THE USER HAS TO LOG IN AGAIN" when the server refused), are the scheduled tasks there and what was their last result (0 is in order, 0xD the user has to log in again, 0x14 the server could not be reached). The log: "Refreshing the profile failed" |
| The app does not offer an update | `report.txt`, the line "Updates": the source and why. A release that is not signed is not offered |
| Windows refuses the profile | The log: "Windows refused the Wi-Fi profile" with the error code |
| No Wi-Fi profile is installed at all | The log: no usable Wi-Fi adapter, or the WLAN AutoConfig service is not running |
