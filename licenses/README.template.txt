Licenses and source code of Huherko Remote
==========================================

Huherko Remote is based on mRemoteNG and is not an official release of it. The program is free software. It comes with
ABSOLUTELY NO WARRANTY, not even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.

License of this copy
--------------------
The program is a combined work of mRemoteNG, which is under the GNU General Public License without a stated version, and
of components under the GPL 2, the GPL 3 and other licenses. This copy as a whole is distributed under the terms of the
GNU General Public License, version 3 (GPL-3.0.txt). Section 9 of version 2 (COPYING.txt) lets the recipient choose any
version when a program does not specify one. The reasons, and what is still open about them, are in LICENSE_COMPLIANCE.md
in the source code. Every part also stays under its own license:

  THIRD_PARTY_NOTICES.md   all components with their licenses
  Packages                 the license and notice files of each package
  components               the licenses of the other components
  CREDITS.md               the authors of mRemoteNG

Source code of this copy
------------------------
Huherko Remote, with ObjectListView in the folder of the same name:
  https://github.com/traczpol-ai/Mremote-Huherko/tree/{commit}

VncSharpCore 2.0.0 (GPL):
  https://github.com/mRemoteNG/VncSharpCore/tree/af4591bf06cc074ada499ffc5d6275128ab9694f

MySql.Data 26.10.0 (GPL 2 with the Universal FOSS Exception):
  https://github.com/mysql/mysql-connector-net/tree/26.10.0

PuTTYNG.exe, PuTTY 0.85 with changes for mRemoteNG (MIT):
  https://github.com/mRemoteNG/PuTTYNG/tree/v0.85.0.1x64
  https://git.tartarus.org/?p=simon/putty.git;a=shortlog;h=refs/tags/0.85

The installer
-------------
The MSI installer is a program of its own, which only copies and removes the files. It contains parts of the WiX Toolset
7.0.1 under the Microsoft Reciprocal License (MS-RL.txt):
  https://github.com/wixtoolset/wix/tree/v7.0.1
