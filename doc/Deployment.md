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
| `DisableAutoUpdate` | DWORD | `1` = never check for or install updates. On when set in any of the keys. Not needed for an installation in Program Files. |
| `VerboseLogging` | DWORD | `1` = write every step to the log file, see [Troubleshooting](#7-troubleshooting). On when set in any of the keys. |

The ids are in the discovery file (`https://getgovroam.nl/v3/discovery.json` for getgovroam):
`id` of the entry of your organisation, and `id` of one of its `profiles`.
When the id is not found (anymore) the user gets the normal search screen.

Example, to be run in system context:

```
reg add HKLM\Software\Policies\getgovroam /v InstitutionId /t REG_SZ /d "<id of the organisation>" /f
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
(`HKEY_CURRENT_USER`); every setting is available for both. Prefer the computer: it takes precedence.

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

To have the app start by itself, build the package with `--autostart` (see [MSI Creator](MSICreator.md)).
At logon the app then shows itself when `InstitutionId` is set and the user has no network configuration yet,
and does nothing otherwise. Together with `EmbeddedLogin` a new user gets the app at the first logon,
is logged in, and only has to confirm the installation of the network.
The same can be done without the package option with a value in
`HKLM\Software\Microsoft\Windows\CurrentVersion\Run`: `"C:\Program Files\getgovroam\getgovroam.exe" /autoconfigure`.

## 4. What the user does

Every user starts the app once (or it is started for them, see above) and logs in. The app then, for that user:

* installs the Wi-Fi profile and the certificates;
* registers a scheduled task that renews the client certificate (it runs twice a day and only
  does something when the certificate is about to expire).

There is no mode that configures the network without the user.

Deploy the root certificate of your RADIUS server with an Intune certificate profile beforehand;
the user then does not get the Windows warning about installing a root certificate.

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

## 7. Troubleshooting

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
| `report.txt` | Version, Windows version, the settings of the administrator and where they are set, the organisation and profile of the user and until when the certificate is valid, the Wi-Fi adapters, the profiles the app installed and whether they are still in Windows and in range, all other Wi-Fi profiles, the certificates the app installed and whether they are still there, the scheduled tasks and their last result |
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
| It worked and stopped | `report.txt`: is the certificate expired, are the scheduled tasks there and what was their last result. The log: "Refreshing the profile failed" |
| Windows refuses the profile | The log: "Windows refused the Wi-Fi profile" with the error code |
| No Wi-Fi profile is installed at all | The log: no usable Wi-Fi adapter, or the WLAN AutoConfig service is not running |
