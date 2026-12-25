# From mRemoteNG to Huherko Remote

Huherko Remote is a product of its own: it has its own program files, folders, registry keys and installer, and can be installed
beside mRemoteNG. On its first start it **copies** the data of mRemoteNG. It never moves, changes or deletes a file of mRemoteNG.
Users find the steps in the [upgrade guide](HuherkoRemote.Documentation/upgrade_from_mremoteng.rst).

## Names

One scheme applies everywhere: `Huherko Remote` is the name for people, `HuherkoRemote` the one for code, and what belongs to a part of
the project follows after a dot.

| | mRemoteNG | Huherko Remote |
|-|-|-|
| Program | `mRemoteNG.exe`, `mRemoteNG.dll`, `mRemoteNG.dll.config` | `HuherkoRemote.exe`, `HuherkoRemote.dll`, `HuherkoRemote.dll.config` |
| Plugins | `mRp.<name>.dll`, `mRp.Contracts.dll` | `HuherkoRemote.Plugins.<name>.dll`, `HuherkoRemote.PluginContracts.dll` |
| Namespaces, solutions, projects, folders | `mRemoteNG.*`, `mRemoteNGTests`, `mRemoteNGInstaller`, ... | `HuherkoRemote.*`: `.Tests`, `.Specs`, `.Installer`, `.Documentation`, `.PluginContracts`, `.Plugins.<name>` |
| Installation folder | `%PROGRAMFILES%\mRemoteNG` | `%PROGRAMFILES%\Huherko Remote` |
| Data | `%APPDATA%\mRemoteNG Connection Manager` | `%APPDATA%\Huherko Remote` |
| Log | `%LOCALAPPDATA%\mRemoteNG Connection Manager` | `%LOCALAPPDATA%\Huherko Remote` |
| Options | `%LOCALAPPDATA%\Profi-KOM_Ltd\mRemoteNG_Url_<hash>\<version>\user.config` | `%LOCALAPPDATA%\Huherko\HuherkoRemote_Url_<hash>\<version>\user.config` |
| Options, portable | `mRemoteNG.settings` | `HuherkoRemote.settings` |
| Data files | `mremoteng.settings.db`, `mremoteng.profiles.db`, `mremoteng.keystore.json`, `mremoteng.dpapi.bin` | `HuherkoRemote.*` |
| Policies | `HKLM\SOFTWARE\mRemoteNG` | `HKLM\SOFTWARE\HuherkoRemote` |
| Password vaults | `HKCU\SOFTWARE\mRemote*Interface`, `HKCU\SOFTWARE\mRemoteVaultOpenbao` | `HKCU\SOFTWARE\HuherkoRemote\Connectors` |
| Single instance | `mRemoteNG_SingleInstanceMutex` | `HuherkoRemote_SingleInstanceMutex` |
| Installer | Upgrade code `dd678a54-...` | Upgrade code and component codes of its own |
| Name sent to servers: SQL Server connections, syslog, Passwordstate | `mRemoteNG`, `mRemoteNG Connection Manager`, `mRemote` | `Huherko Remote`, `Huherko Remote`, `HuherkoRemote` |

Adjust firewall rules, application control rules, scripts and filters on servers that name the program.

## Names that stay

These are part of the formats, so that files and databases can still be exchanged with mRemoteNG and every stored password can still
be read. `InterchangeWithMRemoteTests` and the tests of each format check them.

| Name | Reason |
|-|-|
| `confCons.xml`, its XML namespace `http://mremoteng.org` with the prefix `mrng`, and its versions | mRemoteNG reads and writes the same files |
| Tables and columns of the SQL database, but see [Shared SQL databases](#shared-sql-databases) | Shared databases |
| The default encryption key and the entropy texts of DPAPI (`mRemoteNG option password`, `mRemoteNG registry password`) | Every stored password depends on them |
| The keys `mRp.<plugin>.*` for data of plugins, and the plugin IDs `mRp.<plugin>` | They are in connections files, the list of disabled plugins and the panels chosen for plugins |
| The icon names `mRemoteNG` (the default) and `mRemote` | The attribute `Icon` of each connection |
| The first line of `ssh-transfer-known-hosts` | It is the mark of the format. With another one, copied host keys would be refused |
| Theme names such as `vs2015lightNG` | Saved in the options |
| `PuTTYNG.exe`, `VncSharpCore` | Components of other projects |

## How the data gets across

`EarlierDataImporter` runs before the program reads an option or writes a file.

- It does nothing if `%APPDATA%\Huherko Remote` has any file. If both programs have data, nothing is overwritten or mixed.
- It copies all files of `%APPDATA%\mRemoteNG Connection Manager` except logs: connections and their backups, external tools, layout, themes,
  credential repositories, user profiles, known SSH hosts and stored keys. Files of `%LOCALAPPDATA%\mRemoteNG Connection Manager`
  are added. If both have a `confCons.xml`, the local one is used, as in mRemoteNG, and the other is kept as `confCons.roaming.xml`.
- The copies are made in `%APPDATA%\Huherko Remote.import`. That folder is renamed when it is complete. After an interruption
  the next start begins again. If a file is locked or changes meanwhile, the user can try again, cancel, or start without the data.
- Full paths in `credentialRepositories.xml` and in the list of user profiles are changed in the copies, so that they lead to the copies.

`SettingsFolderMigrator` copies the newest `user.config` of mRemoteNG 1.77 or later (company folders `Profi-KOM_Ltd` and `mRemoteNG`). `EarlierOptionsConverter` renames
its sections and changes the options with a path in a folder of mRemoteNG: the connections file, the log and the plugins folder.
All other values stay as they are. The import from mRemoteNG 1.76 works as before.

The portable edition copies `mRemoteNG.settings` and the files `mremoteng.*` that are beside it, unless it has options already.

Data stored in Windows with DPAPI stays readable, because it belongs to the user account and not to a program or folder.

## Shared SQL databases

Huherko Remote 1.78.3 adds columns to the table `tblCons` in SQL Server and MySQL and sets the version of the database from 3.3 to 3.3.1.
They store what was lost before: the external credential provider and the ID of its secret, the settings for Vault, the access token
and the credential provider of the RD Gateway, colors, environment tags, the network type and the redirection server name. Nothing
that is there is changed or deleted. It happens when the first user with permission to change tables opens the database.

From then on, mRemoteNG and earlier builds of Huherko Remote can still load the connections, but they refuse to save to this database
and say so. This is on purpose: they do not read the ID of the secret and would delete it with every save. So **update all
users of a shared database at the same time**, and make a backup of the database first. There is no way back other than that backup.

Values that were lost before have to be entered once more.

## Policies

Each value is read from `HKLM\SOFTWARE\HuherkoRemote` first. If it is missing or empty there, the value of `HKLM\SOFTWARE\mRemoteNG` applies.
So no restriction is lost by the change of the program, and an administrator can set another value for Huherko Remote.
To remove a policy, delete it in both keys. If you set `SQLHost` in the new key, set the user and password there as well, or those of the old key are
used for the new server.

The last input for a password vault is copied from the old key of the current user when the vault is first used.

## Going back

Both programs stay usable. Uninstall Huherko Remote if you do not need it any more: mRemoteNG still has its data as it was. Changes made in
Huherko Remote are in its own `confCons.xml`, which you can open or import in mRemoteNG. If its version cannot open the format of the
file, use the copy `confCons.xml.v<format>.bak` beside it.

To repeat the import, close Huherko Remote, move `%APPDATA%\Huherko Remote` and `%LOCALAPPDATA%\Huherko` away, and start it.

## Known limits

- After the first start the two programs have separate data. Changes in one do not get into the other.
- A connections file **outside** the folders of mRemoteNG is not copied: both programs open the same file. The same goes for a shared database.
- The old copies stay on the disk, also those with weaker encryption. Delete them when you no longer need mRemoteNG.
- Plugins of others for mRemoteNG have to be built anew against `HuherkoRemote.PluginContracts.dll`.
- Unreleased builds of Huherko Remote that used the names and folders of mRemoteNG are not upgraded: uninstall them first. Their options are found.
