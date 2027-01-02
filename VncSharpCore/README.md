# VncSharpCore, changed for Huherko Remote

The VNC client of the application: the RFB protocol and the control that shows the remote desktop. It is the source code of
[VncSharpCore](https://github.com/mRemoteNG/VncSharpCore) at the commit in `source.json`, with the changes below. The application
builds it from here, as a part of `HuherkoRemote.csproj`. No package is used.

## Licenses

- GNU General Public License, version 2 or (at your option) any later version, as the source files say: `COPYING.txt`.
  Copyright (C) 2008 David Humphrey and the contributors that `CHANGELOG.txt` names.
- `zlib.NET` is under a BSD license, copyright (c) 2006-2007 ComponentAce: `zlib.NET/license.txt`.

The same texts are delivered with the application, from `licenses/components`.

## Taking it over (2026-12-25)

- The project file is new. The library is no longer signed with a strong name, and the solution, the package and the key file were left out.
- `VncClient.cs` and `CHANGELOG.txt` were converted to UTF-8.

## Update

Compare the folder with the one in `source.json` at the old and at the new commit, take over the difference, and change `source.json`,
`licenses/README.template.txt` and this file. A changed source file says so at its top.
