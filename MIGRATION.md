# Migration from mRemoteNG to Huherko Remote

Version 1.78.3 changes the name of the application. This page lists what kept its name, what moved, and how to go back.
Users find the steps in the [upgrade guide](mRemoteNGDocumentation/upgrade_from_mremoteng.rst).

## Names that stay

| Name | Where it is used | What a change would break |
|-|-|-|
| `mRemoteNG.exe`, `mRemoteNG.dll`, `mRemoteNG.dll.config` | Assembly name | Plugins, scripts, satellite assemblies, firewall and application control rules, the folder name of `user.config` |
| Namespaces `mRemoteNG.*`, plugin files `mRp.*` | Code, plugin interface, sections of `user.config`, window names in `pnlLayout.xml` | Plugins, saved options, saved panel layouts |
| `%APPDATA%\mRemoteNG Connection Manager` | Connections, credentials, external tools, layout, themes, known SSH hosts | All data of the user |
| `%LOCALAPPDATA%\mRemoteNG Connection Manager` | Log, older data | Log collection |
| `mRemoteNG.settings` | Options of the portable version | Options of the portable version |
| `confCons.xml`, namespace `http://mremoteng.org`, format 3.x | Connections file | Exchange with mRemoteNG |
| Database tables and schema version, database name | SQL Server, MySQL | Shared databases |
| Default encryption key and DPAPI entropy | Stored passwords | Every stored password |
| `HKLM\SOFTWARE\mRemoteNG`, `HKCU\SOFTWARE\mRemote*Interface` | Policies, install folder, settings of password vaults | Policies and vault settings |
| `mRemoteNG_SingleInstanceMutex` | Single instance option | Protection against two programs with the same connections file |
| Application name in SQL Server connections, syslog identity, User-Agent of Passwordstate requests | Servers | Filters and rules on servers |
| Icon name `mRemoteNG` | `Icon` attribute of connections | Icons of connections |
| MSI UpgradeCode | Installer | The upgrade: both programs would be installed side by side |

## What moves

.NET puts the company name of the application into the path of `user.config`:

| | Path |
|-|-|
| mRemoteNG since 2025 | `%LOCALAPPDATA%\Profi-KOM_Ltd\mRemoteNG_Url_<hash>\<version>\user.config` |
| mRemoteNG 1.77 before that | `%LOCALAPPDATA%\mRemoteNG\mRemoteNG_Url_<hash>\<version>\user.config` |
| Huherko Remote | `%LOCALAPPDATA%\Huherko\mRemoteNG_Url_<hash>\<version>\user.config` |

Three options that roam (Quick Connect protocol and the keys for changing tabs) are under the same path in `%APPDATA%`.

`SettingsFolderMigrator` copies the newest earlier file into the new folder on the first start. Then the normal upgrade of
settings takes the values over. It copies nothing if Huherko Remote already has options, and never changes or deletes the
old files. The hash stands for the installation folder, so a file from another folder is used if there is none from the same.
The import from mRemoteNG 1.76 works as before.

Shortcuts and the text files of the installer have new names. The upgrade removes the old ones.

## Going back

1. Uninstall Huherko Remote. No user data is deleted.
2. Install mRemoteNG. It finds the connections and the options it had before the upgrade.
3. If that version cannot open the format of the connections file, use the copy `confCons.xml.v<format>.bak` beside it.

## Known limits

- An MSI package of mRemoteNG with a higher version replaces Huherko Remote if someone installs it by hand or with a tool such
  as winget, because the UpgradeCode is the same. The connections stay.
- Both programs use the same connections file. Do not run them at the same time.
- Options changed in Huherko Remote do not get back into mRemoteNG.
