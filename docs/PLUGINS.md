# Plugin build and install workflow

The plugins come with Huherko Remote: the MSI installer and the ZIP files contain all of them. The app loads them from its `Plugins` folder at runtime.

## Build the plugins

From the repository root on Windows using the MSBuild.exe of Visual Studio 2026, after building `HuherkoRemote.csproj` with the same configuration and platform:

```powershell
msbuild HuherkoRemote.Plugins.proj /restore /p:Configuration=Release /p:Platform=x64
```

This builds the plugins and copies them into the `Plugins` folder of the app build:

- `HuherkoRemote.Plugins.ARD.dll`
- `HuherkoRemote.Plugins.PortScan.dll`
- `HuherkoRemote.Plugins.SshTransfer.dll`
- `HuherkoRemote.Plugins.AWS.dll`
- `HuherkoRemote.Plugins.MultiAddress.dll`

For development, `HuherkoRemote.Plugins.sln` has the plugins together with their tests. It does not copy anything into the app.

A new plugin has to be added to `HuherkoRemote.Plugins.proj` and to the list in `Installer.wixproj`, which stops the installer build if one is missing.

The versions of Huherko Remote started again at 1.0.0. A plugin that asks for 1.78.2 or 1.78.3 is not loaded any more: set its `MinimumHostVersion` to 1.0.0.

## Where the app looks

The app looks for plugin DLLs in:

```text
<app output folder>\Plugins
```

This folder is always used. Folders set in Options > Plugins are searched after it; separate several with `;`. DLLs in the app output folder itself are scanned last. Subfolders are not. If two folders have a DLL of the same name, the first one is used, so an old copy of a bundled plugin does no harm.

Close Huherko Remote before you replace a plugin DLL. Plugins are loaded at startup, and again when the Plugins page is saved or refreshed, but the Tools menu shows a newly added plugin only after a restart.

A plugin is not loaded if its ID is in the list of disabled plugins, if it needs a newer version of Huherko Remote (`MinimumHostVersion`), or if another plugin with the same ID was loaded before it. The last two, and every error while loading, are written to the log.

## SSH file transfer (`HuherkoRemote.Plugins.SshTransfer.dll`)

Contains two plugins, which use the same code to connect:

- SSH File Transfer uploads one file at a time over SCP or SFTP. The user documentation is in [ssh_file_transfer.rst](../HuherkoRemote.Documentation/user_interface/ssh_file_transfer.rst).
- SFTP Files (`Huherko.SftpBrowser`) shows the files of a server and downloads, uploads, renames and deletes them over SFTP. The user documentation is in [sftp_browser.rst](../HuherkoRemote.Documentation/user_interface/sftp_browser.rst). Its code is in the folder `Browser`. Names from the server are not trusted: `LocalName` decides which of them can be local files.

- **Dependencies:** SSH.NET is a dependency of the app too and is in its `Assemblies` folder, so the plugin has no other files. Build both from the same sources, so that the versions match.
- **Authentication:** password, private key file, or the keys of Pageant and the OpenSSH agent of Windows. There is no support for keyboard-interactive authentication. The login of a connection comes through `ISshLoginProvider`, an optional capability of `IPluginConnection`: the host reads the password vault, after asking the user, and the settings of PuTTY.
- **Host keys:** checked before the credentials are sent. A new or changed key is trusted only after the user confirms its SHA-256 fingerprint; without a user to ask, the connection is refused. Ed25519, ECDSA and RSA keys are supported, host certificates are not.
- **Known hosts:** `ssh-transfer-known-hosts` in the settings directory of the app, which is `%AppData%\Huherko Remote`, or the app folder in the portable edition. The host passes that directory to plugins through `IPluginStorageContext`; without it the plugin does not connect. The format is its own, and the keys of PuTTY and OpenSSH are not read. A damaged file blocks all transfers until it is repaired or deleted.
- **Limits:** 60 seconds for each answer while an SFTP connection is opened, 2 minutes without progress during an upload or a download, and 5 minutes plus 2 per GiB for the final confirmation. They are constants in `TransferLimits.cs` and `SecureTransferService.cs`, not settings.

### Tests against a real server

`HuherkoRemote.Plugins.SshTransfer.Tests` runs without a server. The tests in the categories `RealScp` and `RealSftp` are ignored unless the environment variables `HUHERKO_SCP_HOST`, `HUHERKO_SCP_USER`, `HUHERKO_SCP_PASSWORD` and `HUHERKO_SCP_DIR` (`HUHERKO_SFTP_...` for SFTP) are set; `..._PORT` (default 22), `..._LARGE_MB` (default 100) and `..._DENIED_DIR` (a folder the account cannot write to) are optional. Use a test account: the uploaded files are not deleted from the server. `Tools/Test-SshTransferServer.ps1` sets up such a server for the workflow `SSH_Transfer.yml`, and for the tests of the application with PuTTY in `Validate.yml`, and removes it afterwards; do not run it on a computer that you use.

## Important notes

- Keep `HuherkoRemote.PluginContracts.dll` in the app's `Assemblies` directory so it resolves like the other runtime dependencies.
- Apple Remote Desktop connections require the `HuherkoRemote.Plugins.ARD.dll` plugin. VNC remains built into the app.
- The repository's `NuGet.Config` uses the checked-in `VncSharpCore.2.0.0.nupkg` local feed because this release is not published on NuGet.org.
- Plugins of your own belong in a separate folder set in Options > Plugins, or in `Plugins` under another file name. The installer leaves files that it did not install.
- Do not keep plugin projects inside the main `HuherkoRemote.sln` unless you intentionally want the app solution to build them too.
- The app project does not reference the plugin projects directly anymore; it loads them from the plugin folder at runtime.
