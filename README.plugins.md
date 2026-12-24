# Plugin build and install workflow

This repository now separates the app solution from the plugin solution.

## Build the plugins

From the repository root on Windows using the Visual Studio 2026 toolchain:

```powershell
& "$env:ProgramFiles(x86)\Microsoft Visual Studio\2026\Enterprise\MSBuild\Current\Bin\MSBuild.exe" mRemoteNG.Plugins.sln /p:Configuration=Release /p:Platform=x64
```

If you do not use the Enterprise edition folder name, replace it with your installed VS2026 edition (Community, Professional, or Enterprise).

This builds the shared contract assembly and the plugin assemblies:

- `mRp.Contracts.dll`
- `mRp.ARD.dll`
- `mRp.PortScan.dll`
- `mRp.SshTransfer.dll`
- `mRp.AWS.dll`
- `mRp.MultiAddress.dll`

## Install into the app

After building, copy the generated plugin DLLs into the app's default plugin folder, while keeping the shared contracts assembly in the app's `Assemblies` folder:

The example below uses the x64 output path. For ARM64 builds, replace `x64` with `arm64`.

```powershell
Copy-Item .\mRemoteNG.PluginContracts\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.Contracts.dll .\mRemoteNG\bin\x64\Release\Assemblies\
Copy-Item .\mRemoteNG.Plugins.ARD\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.ARD.dll .\mRemoteNG\bin\x64\Release\Plugins\
Copy-Item .\mRemoteNG.Plugins.PortScan\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.PortScan.dll .\mRemoteNG\bin\x64\Release\Plugins\
Copy-Item .\mRemoteNG.Plugins.SshTransfer\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.SshTransfer.dll .\mRemoteNG\bin\x64\Release\Plugins\
Copy-Item .\mRemoteNG.Plugins.AWS\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.AWS.dll .\mRemoteNG\bin\x64\Release\Plugins\
Copy-Item .\mRemoteNG.Plugins.MultiAddress\bin\x64\Release\net11.0-windows10.0.26100.0\mRp.MultiAddress.dll .\mRemoteNG\bin\x64\Release\Plugins\
```

The app looks for plugin DLLs in:

```text
<app output folder>\Plugins
```

If other folders are set in Options > Plugins, they are used instead; separate several folders with `;`. DLLs in the app output folder itself are always scanned too. Subfolders are not.

Close mRemoteNG before you replace a plugin DLL. Plugins are loaded at startup, and again when the Plugins page is saved or refreshed, but the Tools menu shows a newly added plugin only after a restart.

A plugin is not loaded if its ID is in the list of disabled plugins, if it needs a newer version of mRemoteNG, or if another plugin with the same ID was loaded before it. The last two, and every error while loading, are written to the log.

## SSH file transfer (`mRp.SshTransfer.dll`)

Uploads one file at a time over SCP or SFTP. The user documentation is in [ssh_file_transfer.rst](mRemoteNGDocumentation/user_interface/ssh_file_transfer.rst).

- **Dependencies:** SSH.NET is a dependency of the app too and is in its `Assemblies` folder, so only the plugin DLL has to be copied. Build both from the same sources, so that the versions match.
- **Authentication:** user name and password only. There is no support for private keys, SSH agents or keyboard-interactive authentication.
- **Host keys:** checked before the credentials are sent. A new or changed key is trusted only after the user confirms its SHA-256 fingerprint; without a user to ask, the connection is refused. Ed25519, ECDSA and RSA keys are supported, host certificates are not.
- **Known hosts:** `ssh-transfer-known-hosts` in the settings directory of the app, which is `%AppData%\mRemoteNG Connection Manager`, or the app folder in the portable edition. The host passes that directory to plugins through `IPluginStorageContext`; without it the plugin does not connect. The format is its own, and the keys of PuTTY and OpenSSH are not read. A damaged file blocks all transfers until it is repaired or deleted.
- **Limits:** 60 seconds for each answer while an SFTP connection is opened, 2 minutes without progress during an upload, and 5 minutes plus 2 per GiB for the final confirmation. They are constants in `TransferLimits.cs` and `SecureTransferService.cs`, not settings.

### Tests against a real server

`mRemoteNG.Plugins.SshTransfer.Tests` runs without a server. The tests in the categories `RealScp` and `RealSftp` are ignored unless the environment variables `MRNG_SCP_HOST`, `MRNG_SCP_USER`, `MRNG_SCP_PASSWORD` and `MRNG_SCP_DIR` (`MRNG_SFTP_...` for SFTP) are set; `..._PORT` (default 22), `..._LARGE_MB` (default 100) and `..._DENIED_DIR` (a folder the account cannot write to) are optional. Use a test account: the uploaded files are not deleted from the server.

## Important notes

- Keep `mRp.Contracts.dll` in the app's `Assemblies` directory so it resolves like the other runtime dependencies.
- Apple Remote Desktop connections require the `mRp.ARD.dll` plugin. VNC remains built into the app.
- The repository's `NuGet.Config` uses the checked-in `VncSharpCore.2.0.0.nupkg` local feed because this release is not published on NuGet.org.
- Do not keep plugin projects inside the main `mRemoteNG.sln` unless you intentionally want the app solution to build them too.
- The app project does not reference the plugin projects directly anymore; it loads them from the plugin folder at runtime.
