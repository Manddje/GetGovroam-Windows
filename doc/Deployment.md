# Managed deployment (Intune, Group Policy)

This describes how to offer geteduroam or getgovroam to the users of managed Windows computers.
The examples use getgovroam; for geteduroam replace `getgovroam` by `geteduroam`.

## 1. Build and package

1. Build the app in Release for x64 (see the [README](../README.md)) and sign `getgovroam.exe`.
2. Create the installer with the [MSI Creator](MSICreator.md) and sign the `.msi`.
3. Wrap the `.msi` as a Win32 app (`.intunewin`) for Intune.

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
| `DisableAutoUpdate` | DWORD | `1` = never check for or install updates. On when set in any of the keys. Not needed for an installation in Program Files. |

The ids are in the discovery file (`https://getgovroam.nl/v3/discovery.json` for getgovroam):
`id` of the entry of your organisation, and `id` of one of its `profiles`.
When the id is not found (anymore) the user gets the normal search screen.

Example, to be run in system context:

```
reg add HKLM\Software\Policies\getgovroam /v InstitutionId /t REG_SZ /d "<id of the organisation>" /f
```

## 3. What the user does

Every user starts the app once and logs in. The app then, for that user:

* installs the Wi-Fi profile and the certificates;
* registers a scheduled task that renews the client certificate (it runs twice a day and only
  does something when the certificate is about to expire).

There is no mode that configures the network without the user.

Deploy the root certificate of your RADIUS server with an Intune certificate profile beforehand;
the user then does not get the Windows warning about installing a root certificate.

## 4. Network requirements

* `https://getgovroam.nl` (discovery) and the login page of your identity provider. Only `https` is accepted.
* The login uses a listener on the loopback address of the computer (`[::1]`, or `127.0.0.1`
  when IPv6 loopback is not available). The browser must be able to reach it.

## 5. Removing

The package removes the application only. The Wi-Fi profile, client certificate and scheduled
task belong to the user and are removed per user, before the package is uninstalled:

```
"%ProgramFiles%\getgovroam\getgovroam.exe" /cleanup
```

Run it in the context of the user (for example an Intune script that runs with the logged-on
credentials). Add `/force` to also remove the root certificate the app installed.

## 6. Troubleshooting

The app writes a log per day in `%LOCALAPPDATA%\getgovroam\getgovroam-<date>.log`; two weeks are kept.
Refused updates, refused (non-https) addresses and failed logins or certificate renewals are in it.
