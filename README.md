<p align="center">
  <img width="450" alt="Huherko Remote" src="mRemoteNG/Resources/Header_dark.png">
</p>

<p align="center">
  An open source, multi-protocol, tabbed remote connections manager for Windows
</p>

**Huherko Remote is based on [mRemoteNG](https://github.com/mRemoteNG/mRemoteNG)**, which itself continues mRemote by
Felix Deimel. Most of the code was written by the authors of these projects. Original copyright notices, authorship
information and licenses are preserved: see [CREDITS.md](CREDITS.md), [COPYING.txt](COPYING.txt) and
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Huherko Remote is a modified version, first changed in November 2026.
It is not an official release of mRemoteNG, and the mRemoteNG team does not support it.
[CHANGELOG.md](CHANGELOG.md) and the Git history show what was changed.

## Features

The following protocols are supported:

* RDP (Remote Desktop Protocol)
* VNC (Virtual Network Computing)
* ARD (Apple Remote Desktop)
* SSH (Secure Shell)
* Telnet (TELecommunication NETwork)
* HTTP/HTTPS (Hypertext Transfer Protocol)
* rlogin (Remote Login)
* Raw Socket Connections
* Powershell remoting
* AnyDesk

For a detailed feature list and general usage support, refer to the [documentation](mRemoteNGDocumentation/index.rst).

## Upgrade from mRemoteNG

Huherko Remote opens the connections of mRemoteNG and takes over its options. The MSI package replaces an mRemoteNG
installed with an MSI package. Files, folders and registry keys keep the name mRemoteNG so that data, scripts and policies
go on working: the program is still called `mRemoteNG.exe`. See the
[upgrade guide](mRemoteNGDocumentation/upgrade_from_mremoteng.rst) for users and [MIGRATION.md](MIGRATION.md) for the details.

Huherko Remote does not check for updates. The update server of mRemoteNG offers mRemoteNG, which would replace it.

## Installation

### Supported Operating Systems

- [Windows 11](https://en.wikipedia.org/wiki/Windows_11)
- [Windows 10](https://en.wikipedia.org/wiki/Windows_10)
- [Windows 8.1](https://en.wikipedia.org/wiki/Windows_8.1)
- [Windows Server 2022](https://en.wikipedia.org/wiki/Windows_Server_2022)
- [Windows Server 2019](https://en.wikipedia.org/wiki/Windows_Server_2019)
- [Windows Server 2016](https://en.wikipedia.org/wiki/Windows_Server_2016)
- [Windows Server 2012 R2](https://en.wikipedia.org/wiki/Windows_Server_2012_R2)

### Minimum Requirements

Make sure you have the latest version installed:

* [Microsoft .NET Desktop Runtime 11.0](https://dotnet.microsoft.com/download/dotnet/11.0)
* For connections stored in Microsoft SQL Server only: [Microsoft ODBC Driver 18 for SQL Server](https://learn.microsoft.com/sql/connect/odbc/download-odbc-driver-for-sql-server), x64
* Microsoft Visual C++ Redistributable 2015–2026: [x64](https://aka.ms/vs/18/release/vc_redist.x64.exe)
* Microsoft Terminal Service Client 6.0 or later (needed if you use RDP with mstscax.dll and/or msrdp.ocx to be registered)

### Download

There is no release of Huherko Remote yet. Build it from source as described below.

### Command line install

The MSI package can be installed using the command line:

`msiexec /i C:\Path\To\HuherkoRemote-Installer.msi [/qn] [INSTALLDIR=value] [IGNOREPREREQUISITES=value] [/lv* <log path>]`

**Note on privileges**: The MSI installer supports dual-mode installation. By default, it will prompt for an installation scope in the UI. When running silently (`/qn`), it skips the UI and installs **per-machine** by default (which requires Administrator privileges). If you want to silently install it for the current user without requiring Administrator privileges, you must set the `MSIINSTALLPERUSER=1 ALLUSERS=2` properties from the command line.

| Argument/Property | Value | Description |
|-|-|-|
| /qn | | Runs the installer silently in the background |
| /lv* | file path | Writes a log to this file. Enclose a path with spaces in double quotes |
| INSTALLDIR | folder path | The installation folder. Enclose a path with spaces in double quotes. The default is `%PROGRAMFILES%\Huherko Remote`, or the folder of an installed mRemoteNG |
| IGNOREPREREQUISITES | `0` or `1` | When set to `1`, the installer does not stop if a prerequisite is not met |
| ALLUSERS | `2` | Enables single-package authoring so `MSIINSTALLPERUSER` can select the installation scope. |
| MSIINSTALLPERUSER | `1` | With `ALLUSERS=2`, installs for the current user; omit this property for a per-machine installation. |

## Uninstall

Remove Huherko Remote in the Windows settings, or delete the folder of the portable version. This user data stays and can be
deleted by hand:

* `%APPDATA%\mRemoteNG Connection Manager` has your connections. mRemoteNG uses this folder too
* `%LOCALAPPDATA%\Huherko` has the options, `%LOCALAPPDATA%\mRemoteNG Connection Manager` the log

## Build environment

This project must be built on Windows using Visual Studio 2026 tooling and the .NET 11 SDK. Use the MSBuild.exe from the Visual Studio 2026 installation instead of the .NET Core `dotnet build` fallback; the Windows desktop project requires the Visual Studio build environment and COM/desktop targets.

The application, libraries, plugins, and tests target .NET 11. The installer runs no .NET code of its own.

For local builds, prefer:

```powershell
& "$env:ProgramFiles(x86)\Microsoft Visual Studio\2026\Enterprise\MSBuild\Current\Bin\MSBuild.exe" mRemoteNG.sln /p:Configuration=Debug /p:Platform=x64
```

If your installation path differs, locate the VS2026 MSBuild from `vswhere.exe` first and then call that `MSBuild.exe` explicitly.

The solution contains the installer, which is built with WiX. WiX is built from its source code once before that, see
[mRemoteNGInstaller/WiX/README.md](mRemoteNGInstaller/WiX/README.md). For the application alone, build `mRemoteNG\mRemoteNG.csproj` instead of the solution.

```powershell
.\mRemoteNGInstaller\WiX\Build-Wix.ps1
```

The plugins are built from a separate solution. After building the application, build them into its `Plugins` folder, then the installer, which stops if a plugin is missing there:

```powershell
msbuild mRemoteNG.Plugins.proj /restore /p:Configuration=Release /p:Platform=x64
msbuild mRemoteNGInstaller\Installer\Installer.wixproj /restore /p:Configuration=Release /p:Platform=x64
```

See [README.plugins.md](README.plugins.md) for the full plugin workflow, [DEPLOYMENT_OPTIONS.md](DEPLOYMENT_OPTIONS.md) for the ZIP files and [branding/README.md](branding/README.md) for the graphics.

GitHub Actions builds and tests every pull request: the application, the plugins, the installer with an upgrade from mRemoteNG, known vulnerabilities of the packages, the licenses and a static security analysis.

## License

Huherko Remote comes under the same license as mRemoteNG, the [GNU General Public License](COPYING.txt), and without any
warranty. Components of other projects have licenses of their own. Whether all of them can be distributed together is not
settled: read [LICENSE_COMPLIANCE.md](LICENSE_COMPLIANCE.md) before you distribute binaries.

## Contribute

Report problems and suggest changes in the [issues](https://github.com/traczpol-ai/Mremote-Huherko/issues) of this
repository. To support the project that this one is based on, see [mremoteng.org](https://mremoteng.org).

These projects were made for mRemoteNG and use its connections file:

* [PSmRemoteNG](https://github.com/realslacker/PSmRemoteNG) A module to create mRemoteNG connection files from PowerShell.
* [mRemoteNGOpenVPN](https://github.com/T3los/mRemoteNGOpenVPN) A script that can be embedded as an external tool to control OpenVPN.
* [mRemoteNG-Icons](https://github.com/bearlikelion/mRemoteNG-Icons) A collection of fancy icons to customize the connections
