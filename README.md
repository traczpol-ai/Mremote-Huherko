<p align="center">
  <img width="450" alt="Huherko Remote" src="HuherkoRemote/Resources/Header_dark.png">
</p>

<p align="center">
  A free, open source manager for remote connections on Windows: many protocols, one window, tabs and panels
</p>

Huherko Remote keeps the connections to your servers and devices in one tree and opens them side by side in tabs. It runs on
64-bit Windows, stores connections in a file or a shared database, and costs nothing.

- [Features](#features)
- [Origin](#origin)
- [Installation](#installation)
- [Coming from mRemoteNG](#coming-from-mremoteng)
- [Building](#building)
- [Contributing and reporting problems](#contributing-and-reporting-problems)
- [License](#license)

## Features

- **Protocols:** RDP, VNC, Apple Remote Desktop (ARD), SSH, Telnet, HTTP/HTTPS, rlogin, raw sockets, PowerShell remoting, AnyDesk and WinBox (MikroTik)
- **Organization:** folders with inheritance, search, tabs, panels that can be docked, themes, quick connect
- **Storage:** an encrypted connections file, or a shared database in Microsoft SQL Server or MySQL
- **Credentials:** 1Password, Delinea Secret Server, Passwordstate, HashiCorp Vault and OpenBao
- **Tools:** external tools with variables of the connection, file transfer over SCP and SFTP, a port scan
- **Import:** connections of mRemoteNG and of other connection managers
- **Administration:** options can be set for all users in the Windows registry
- **Plugins:** see [docs/PLUGINS.md](docs/PLUGINS.md)

The [documentation](HuherkoRemote.Documentation/index.rst) describes all of them.

## Origin

**Huherko Remote is based on [mRemoteNG](https://github.com/mRemoteNG/mRemoteNG)** 1.78.2, which continues mRemote by Felix Deimel. Most
of the code was written by the authors of these projects. They are named in [CREDITS.md](CREDITS.md) and in the Git history,
and their copyright notices and licenses are preserved.

Huherko Remote is a modified version. It was first changed on 29 November 2026 and got its new name on 24 December 2026;
[CHANGELOG.md](CHANGELOG.md) and the Git history show every change. **It is not an official release of mRemoteNG.** The mRemoteNG project
does not maintain, support or endorse it, so please do not report problems with Huherko Remote there.

## Installation

### There is no release yet

Until there is one on the [releases page](https://github.com/traczpol-ai/Mremote-Huherko/releases), build the program from source as described [below](#building). Read [LICENSE_COMPLIANCE.md](LICENSE_COMPLIANCE.md) before you
distribute what you built.

### Requirements

- Windows 10 or 11, or Windows Server 2016, 2019 or 2022, 64-bit. The installer also accepts Windows 8.1 and Windows Server 2012 R2
- [.NET Desktop Runtime 11.0](https://dotnet.microsoft.com/download/dotnet/11.0). The self-contained version has it included
- [Microsoft Visual C++ Redistributable 2015-2026](https://aka.ms/vs/18/release/vc_redist.x64.exe), x64
- For connections stored in Microsoft SQL Server only: [Microsoft ODBC Driver 18 for SQL Server](https://learn.microsoft.com/sql/connect/odbc/download-odbc-driver-for-sql-server), x64

### Check a download

The files of a release are not signed yet, so Windows may show a warning with an unknown publisher when you start them for the first time. Download them only from the releases page
and compare the SHA-256 checksum with the line in `SHA256SUMS.txt` of the same release:

```powershell
Get-FileHash .\HuherkoRemote-Installer-1.0.0-x64.msi -Algorithm SHA256
```

If it is another one, do not start the file. The same checksum means that the download is complete and is the file from the releases page; only a signature could also prove who made it.

### Installer

The MSI package installs the program for all users and needs administrator rights. It can run without questions:

```
msiexec /i HuherkoRemote-Installer.msi /qn /lv* install.log
```

| Property | Description |
|-|-|
| `INSTALLDIR="<folder>"` | The installation folder. The default is `%PROGRAMFILES%\Huherko Remote`, or the folder of the installed version |
| `IGNOREPREREQUISITES=1` | Installs on a version of Windows that is not supported |

### Portable version

The self-contained version needs no installation: unpack it and start `HuherkoRemote.exe`. It keeps connections and options beside the program.

### Uninstall

Remove Huherko Remote in the Windows settings, or delete the folder of the portable version. Your data stays and can be deleted by hand:

- `%APPDATA%\Huherko Remote`: connections, credentials, external tools, layout
- `%LOCALAPPDATA%\Huherko` and `%APPDATA%\Huherko`: options
- `%LOCALAPPDATA%\Huherko Remote`: log
- `HKEY_CURRENT_USER\SOFTWARE\HuherkoRemote`: last input for password vaults

## Coming from mRemoteNG

Install Huherko Remote beside mRemoteNG and start it. It **copies** your connections, passwords and options on the first start. mRemoteNG and
its data stay as they are, so you can go back at any time. Nothing is copied over data that Huherko Remote already has.

Both programs read the same connections files and databases. The [upgrade guide](HuherkoRemote.Documentation/upgrade_from_mremoteng.rst) has the
steps, also for the portable version. [MIGRATION.md](MIGRATION.md) has the details for administrators: new names, policies and limits.

Huherko Remote does not check for updates, because it has no update server yet.

## Building

You need Windows, Visual Studio 2026 with MSBuild, and the .NET 11 SDK named in [global.json](global.json). `dotnet build` is not enough: the
application uses COM components.

```powershell
# The application
msbuild HuherkoRemote\HuherkoRemote.csproj /restore /p:Configuration=Release /p:Platform=x64

# The plugins, into the Plugins folder of the application
msbuild HuherkoRemote.Plugins.proj /restore /p:Configuration=Release /p:Platform=x64

# The tests
msbuild HuherkoRemote.Tests\HuherkoRemote.Tests.csproj /restore /p:Configuration=Release /p:Platform=x64
dotnet test HuherkoRemote.Tests\HuherkoRemote.Tests.csproj -c Release -p:Platform=x64 --no-build

# The installer. WiX is built from its source code once before that
.\HuherkoRemote.Installer\WiX\Build-Wix.ps1
msbuild HuherkoRemote.Installer\Installer\Installer.wixproj /restore /p:Configuration=Release /p:Platform=x64
```

| Folder | Content |
|-|-|
| `HuherkoRemote` | The application |
| `HuherkoRemote.PluginContracts`, `HuherkoRemote.Plugins.*` | The interface for plugins and the plugins that come with the program |
| `ExternalConnectors` | Access to password vaults |
| `HuherkoRemote.Tests`, `HuherkoRemote.Specs`, `HuherkoRemote.Plugins.*.Tests` | Tests |
| `HuherkoRemote.Installer` | MSI package and the build of WiX |
| `HuherkoRemote.Documentation` | Documentation for users |
| `docs` | Notes for developers: [plugins](docs/PLUGINS.md), [ZIP files](docs/DEPLOYMENT_OPTIONS.md), [releases](docs/RELEASING.md), [signing](docs/CODE_SIGNING.md), options, frame colors, panels |
| `branding`, `licenses`, `Tools` | Graphics, license texts of the components, scripts |

GitHub Actions builds and tests every pull request: the application, the plugins, the self-contained version and the installer, with an
installation beside mRemoteNG and the takeover of its data. It also checks licenses, known vulnerabilities and the use of the old name.

## Contributing and reporting problems

- Problems and ideas: [open an issue](https://github.com/traczpol-ai/Mremote-Huherko/issues/new/choose). Never attach passwords or a connections file
- Security vulnerabilities: not in a public issue, see [SECURITY.md](SECURITY.md)
- Code, translations and documentation: see [CONTRIBUTING.md](CONTRIBUTING.md)

To support the project that this one is based on, see [mremoteng.org](https://mremoteng.org).

## License

Huherko Remote is free software under the license of mRemoteNG, the [GNU General Public License](COPYING.txt), and comes without any warranty.
Components of other projects have licenses of their own: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). The program files as a whole are
distributed under version 2 of the GPL. [LICENSE_COMPLIANCE.md](LICENSE_COMPLIANCE.md) has the reasons and the open questions.
