# WiX built from source

The installer is built with the [WiX Toolset](https://github.com/wixtoolset/wix). This project does not use its released
packages from nuget.org but builds them from the source code, unchanged, at the commit in `source.json`.

## Build the packages

```powershell
.\HuherkoRemote.Installer\WiX\Build-Wix.ps1
```

This takes some minutes and has to be repeated only after a change of `source.json`. The script names what it needs in its
description. The packages end up in `HuherkoRemote.Installer\WiX\packages`. `NuGet.Config` takes `WixToolset.*` from there only, so
without this step the build of the installer stops with the message that `WixToolset.Sdk` was not found.

GitHub Actions does the same in `Build_WiX.yml`. `Test-WixPackages.ps1` then checks that no other WiX package was used.

## Licenses

- The source code comes under the Microsoft Reciprocal License (MS-RL). It allows building, changing and distributing it.
- The released packages come under the [Open Source Maintenance Fee agreement](https://github.com/wixtoolset/wix/blob/642f1a0f7c857ffa4fc9fa3f9d1433aab895dd29/OSMFEULA.txt).
  Its section 4 says that it applies only to the binary release and that anyone can compile the source code without it.
- WiX checks for `AcceptEula=wix7` in the packages built from source too, and its own build sets it. `Installer.wixproj` therefore
  sets the value. It is a technical switch here: no binary release is used.
- The packages keep the names that WiX needs internally. They are for this build only and are not published: the license gives no
  right to the name or the logo of WiX.

## Update WiX

Change `tag`, `commit` and `version` in `source.json`, and the version in `Installer.wixproj` and `Directory.Packages.props`.
Raise the number after `-src.` when `Build-Wix.ps1` changes the packages of the same commit. Compare the projects in
`Build-Wix.ps1` with `src\build_all.cmd` of WiX, and read the license files of the new version.
