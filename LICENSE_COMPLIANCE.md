# License compliance

State of 24 December 2026, before the first release, 1.0.0. This is a technical review of the repository, not legal
advice. **It does not confirm that the application complies with all licenses.** The open questions R2 and R4 should be
answered by a lawyer or the owners of the rights before binaries are distributed.

## The project

| | |
|-|-|
| Original projects | mRemote by Felix Deimel (up to 2009), continued as mRemoteNG since 2010 |
| New name | Huherko Remote, since its first version, 1.0.0. On 24 December 2026 the program files, folders and registry keys got it too |
| Source of the code | https://github.com/mRemoteNG/mRemoteNG, branch `clean` in this repository at e1fcb6a1 |
| Changes since then | From 29 November 2026, listed in `CHANGELOG.md` and in the Git history |

The first commit of the history (1e65ee06, 6 January 2010) has the message "Original mRemote 1.50 source as received from
Felix Deimel." The history names 174 authors; those with the most commits are David Sparer, Dimitrij Gorodeckij, Sean Kaim,
Faryan Rezagholi and Riley McArdle. `CREDITS.md` lists the contributors and translators.

## The license of the project

The license is the GNU General Public License. The evidence about the version:

- `COPYING.txt` is the text of version 2. It says nothing about later versions of this program.
- The source files of the application have no license header.
- The help of mRemote 1.50 (`mRemoteV1/Help/Introduction.htm` in 1e65ee06) says "GPL" and, in another place, "GPL (V2)".
- The About window says "GNU General Public License (GPL)" without a version.

This leaves two readings. By section 9 of the license, recipients may choose any version if a program does not specify one;
the license text itself does not specify one for the program. The help of 2009 speaks for version 2 only. It was written by the
original author, but it is neither a notice in the source code nor in `COPYING.txt`, and later versions of the program did not
repeat it. The name change does not change the license: all code stays under the license it had. `COPYING.txt`, the copyright
notices and `CREDITS.md` are those of mRemoteNG.

## The terms of the binaries

The MSI and ZIP files contain a combined work: the application and its components. This project distributes them as a whole **on the
terms of the GPL 2**, whose text is in `COPYING.txt`. Each copy says so in `Licenses\README.txt`. That fits both readings above, and
no recipient has to rely on the first one. The source code keeps its licenses.

Until 24 December 2026 the documents named the GPL 3, because ObjectListView (GPL 3 or later) and components under the Apache License
2.0 were part of the program. No release was made on those terms. These components were replaced, so no component of the program is
under GPL 3 and no package is under Apache 2.0 any more. One question is left for the self-contained version, which contains the .NET
runtime: see R2.

New files that were written for this project from the ground up are marked `GPL-2.0-or-later`. They fit both readings.

## Obligations and what was done

| Obligation | Where it comes from | State |
|-|-|-|
| Keep copyright notices and the license text | GPL 2 section 1; MIT, BSD | Done. No notice was removed. `COPYING.txt` and `CREDITS.md` are unchanged |
| Name the original authors | As above | Done: About window, file properties, `README.md`, `CREDITS.md` |
| Say that the program was changed, and when | GPL 2 section 2 a | Done in `README.md` and `CHANGELOG.md`. The changed files have no notice of their own, as in mRemoteNG (R6) |
| Whole work under the GPL | GPL 2 section 2 b | The binaries as a whole are under the GPL 2. Open for the self-contained version: R2 |
| Show copyright and the missing warranty | GPL 2 section 2 c | Done in the About window |
| License with every copy | GPL 2 section 1 | Done: folder `Licenses` in the MSI and ZIP files, checked by the build |
| Source code for every binary | GPL 2 section 3 | `Licenses\README.txt` and the About window link the exact commit of this repository. The first also links the versions of MySql.Data, PuTTYNG and WiX, and the original of VncSharpCore, whose changed source code is in this repository. The build checks the commit and the versions of the GPL packages |
| Notices of the components | MIT, BSD | Done: `THIRD_PARTY_NOTICES.md` and the folder `Licenses\Packages` with the license and notice files of every package, checked by the build |
| No impression of an official version | Trademark law | The program, its files, folders, installer and plugins have names of their own. The old name is left only where it says where the program or its data comes from, or where a file format needs it. `Tools/Test-OriginalName.ps1` checks that in every build |
| No use of names of others | Trademark law, BSD | The name and logo of mRemoteNG are used only to say where the program comes from. The trademark entry of Profi-KOM Ltd. was removed from the file properties, because that company did not make this version |

The company in the file properties and the installer is "Huherko", the name of the project. It names who publishes this
version and claims nothing about the code of others.

## Components

`THIRD_PARTY_NOTICES.md` lists the packages and the other components. By license:

| License | Components |
|-|-|
| MIT, BSD-3-Clause, public domain | Most packages, PuTTY, .NET runtime (with parts of others, see R2) |
| GPL 2 or later | VncSharpCore, built from the folder `VncSharpCore` |
| GPL-2.0-only with the Universal FOSS Exception | MySql.Data |
| Microsoft Reciprocal License | WiX Toolset, only in the installer |

CREDITS.md also names CefSharp and ObjectListView, which the application no longer contains. The entries were left as they are.

## Open questions

They were in mRemoteNG before the name change. What could be settled since then is marked.

### R1. GPL 3 and GPL 2 in one program (settled in 1.0.0)
The Free Software Foundation [treats GPL 2 alone as incompatible with GPL 3](https://www.gnu.org/l/license-list.html). ObjectListView,
the only component under GPL 3 (or later), was replaced by controls of this project based on Windows Forms. The components under the GPL
fit version 2:

- VncSharpCore was a package that declared `GPL-2.0-only`. It is built from its source code now (af4591b of mRemoteNG/VncSharpCore, with
  changes that `VncSharpCore/README.md` lists). The source files say version 2 or any later version, as do those of the original VncSharp.
- MySql.Data is under version 2 only, with the Universal FOSS Exception. Used on the terms of version 2, it needs no exception.

### R2. Apache License 2.0 (settled for the packages, open for the self-contained version)
Both the [Free Software Foundation](https://www.gnu.org/l/license-list.html) and the
[Apache Software Foundation](https://apache.org/licenses/GPL-compatibility.html) describe Apache 2.0 as not usable together with GPL 2.
The four components under it (VaultSharp, the AWS SDK, log4net and SQLitePCLRaw) were replaced, by code of this project or, for the log,
by NLog (BSD-3-Clause). The build fails if a package under Apache 2.0 or GPL 3 comes back.

The notices of some components mention Apache 2.0 for parts of others:

- **.NET runtime, only in the self-contained version (open).** The runtime is under the MIT License, but its notices name small parts
  from other projects under Apache 2.0, among them OpenTelemetry, ImageSharp, fastmod and LLVM (with an exception that allows GPL 2).
  The exception of the GPL 2 for system libraries does not cover components that accompany the program. Whether these parts matter for a
  program that only runs on the runtime is a legal question. The normal version does not contain the runtime, so it is not affected.
  The runtime of ASP.NET Core, whose notices name gRPC and fast-text-encoding under Apache 2.0, is not part of the program. The build
  checks that.
- Microsoft.Bcl.AsyncInterfaces, Microsoft.Bcl.Cryptography, System.Data.Odbc and System.Management (MIT) come with the same list for
  the whole of .NET. It does not say which parts are in these four libraries.
- The license file of MySql.Data covers all products of MySQL and names OpenSSL and OpenTelemetry. The package contains neither: beside
  the library itself, it has only the Kerberos libraries of MIT.

`licenses/packages.json` lists these cases. The build fails if the texts of another package mention Apache 2.0 or GPL 3.

### R3. Closed Microsoft library (settled in 1.0.0)
Microsoft.Data.SqlClient.SNI.runtime, which came under the Microsoft Software License Terms without source code, is no longer part of
the application. SQL Server connections use System.Data.Odbc (MIT) and the ODBC driver of Microsoft. That driver is closed too, so it is
neither in this repository nor in the installer, and the application does not download it: the user installs it from Microsoft and
accepts its license there. The build fails if one of these libraries comes back.

### R4. Files whose origin or right of use is not documented
Replaced or removed, see below: the code in question of `CREDITS.md`, the icons and the programs of Microsoft. Still open:
- `ExternalConnectors/DSS/SecretServerRestClient.cs` was generated from the interface description of Secret Server by Delinea. The
  repository does not say under which terms that description may be used.
- The themes `vs2015*.vstheme` contain color values of Visual Studio. DockPanel Suite (MIT) distributes such themes too.
  The origin of `darcula.vstheme` is not documented.
- `CmdArgumentsInterpreter.cs` comes from Code Project. `CREDITS.md` names the MIT License; the page of the article was not checked.
- Three comments name an answer on Stack Overflow (HTTPBase, MessageFocusDecorator, PortScanner). The code next to them uses the idea
  or a single call of an API, so nothing was replaced.
- The source code was searched for named sources and known patterns. Copied code without any hint of its origin would not be found.
- The removed files stay in the Git history, which was not rewritten.

### R5. Source code of PuTTYNG.exe
The binary says "Release 0.85 mRemoteNG". Its license is MIT, so source code is not required. The tag `v0.85.0.1x64` of
https://github.com/mRemoteNG/PuTTYNG has the changes to PuTTY 0.85; it was made three minutes after the time stamp in the binary.
Nobody built the file again to compare it.

### R6. Notices of change in every file
GPL 2 asks for them in the changed files. mRemoteNG never had them. Git shows the author and date of every change, and `README.md`,
`CHANGELOG.md` and `Licenses\README.txt` say that the program was changed. The changed files of VncSharpCore have a notice at their top. Whether that is enough was not checked by a lawyer.

### R7. Windows SDK projection for .NET (settled)
Because of the target framework `net11.0-windows10.0.26100.0`, the .NET SDK added `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll`
from its package Microsoft.Windows.SDK.NET.Ref to every build. The package declares the Windows SDK License Terms, not a free license.
Only Windows Hello used them. `HuherkoRemote/Security/MasterPassword/WindowsRuntime` now calls these parts of Windows itself. It was
written from the metadata that comes with Windows, without taking over code. The property `IncludeWindowsSDKRefFrameworkReferences` in
`Directory.Build.props` keeps the projection out, with the same target framework. A build that gets the files again fails, and the
license check looks for them in every version of the program. Only the tests, which are not distributed, still use the projection, to
compare both ways.

### SQLite (settled in 1.0.0)
Microsoft.Data.Sqlite (MIT) needs SQLitePCLRaw (Apache 2.0). Both were replaced by code of this project in
`HuherkoRemote/Config/Sqlite`, which calls the C interface of SQLite directly. The native library `e_sqlite3.dll` comes from the package
`SQLite` on nuget.org, which was part of the application before, has no dependencies and declares SQLite as public domain. SourceGear
builds it from the source code of SQLite; it is not the file that sqlite.org offers, so the checksums there do not apply to it.

### R7. Settled: NOTICE files of Apache packages
The packages that came without their license or NOTICE (log4net, the AWS SDK and SQLitePCLRaw) are no longer used.

### R8. WiX Toolset 7 (settled)
The installer is built with WiX packages that the build makes from the source code of WiX, unchanged and under the Microsoft
Reciprocal License. The maintenance fee agreement names only the released binaries, which are no longer used: section 4 allows
compiling the source code without it. `HuherkoRemote.Installer/WiX/README.md` has the details, also why `AcceptEula` is still set.
Every build of the installer in GitHub Actions checks that no other WiX package was used.

The MSI contains code of WiX: dialogs, texts and pictures, and the custom action library of the extension Util. Therefore
`THIRD_PARTY_NOTICES.md` names it with its source code, and the installed application contains `Licenses\MS-RL.txt`.

## The installer

The MSI file is a program of its own. Windows Installer runs it; it copies and removes the files of the application and starts it at
the end if the user wants. The application does not use it, and neither contains code of the other. The dialogs and the helper
libraries in the MSI come from the WiX Toolset under the Microsoft Reciprocal License, which asks for its text and the source code of
these files. `Licenses\MS-RL.txt` and the link in `Licenses\README.txt` provide both. The Free Software Foundation lists this
license as incompatible with the GPL, so none of its code may go into the application. The installer had changed copies of two dialog
files of WiX. It now uses the standard ones unchanged.

## Settled with this change

- FilteredPropertyGrid (Code Project, no license) and ADTree (license not documented) were written anew, from what their callers, tests
  and the documentation of .NET require and without taking over code. A few lines of both showed up in search results during the work.
- ObjectListView (GPL 3 or later) was replaced by controls written for this project, from what their callers, tests, screenshots and the
  documentation of Windows Forms require. Its source code was read to find out how it behaves, but no code was taken over.
- The dialog with commands and check boxes was written anew. The old one resembled the PSTaskDialog library from Code Project and had
  no notice.
- The IP address box from Code Project was only used by a test and was removed, as was an unused helper for screen scaling.
- InputBox: the code of 2016 was already replaced in mRemoteNG in 2018 (b976fe4b) by a form of its own. The entry in `CREDITS.md` stays.
- Code from Stack Overflow (CC BY-SA), the Terminals project, blogs and a forum was replaced: scaling of images, the load balance
  setting of RDP, reading protected strings, quoting of command lines, the settings of the Internet Explorer control and Tab in the
  config window.
- The icons that looked like the Visual Studio Image Library, the icons of connections with marks of other companies, the SQL Server
  logo and the logos of two password managers were replaced. The new ones are made from Fluent UI System Icons (MIT) and own drawings.
- The programs of Visual Studio and Sysinternals (`Tools/exes`) and `Microsoft.VisualStudio.Interop.dll` were removed.
- Packages that nothing used were removed: OpenTelemetry, Microsoft.Xaml.Behaviors.Wpf and UserSecrets with their dependencies.
- Files lifted from DockPanel Suite (`DockPaneStripNG.cs`, `HuherkoAutoHideStrip.cs`) are now named in `THIRD_PARTY_NOTICES.md`.

- The Windows API Code Pack was removed. Its license forbids distributing it so that it becomes subject to a license that requires
  source code or allows everyone to change it, which the GPL does. The two folder dialogs that used it are now those of Windows Forms.
- The font Handel Gothic (URW Software, 1994, in `HandelGotDBol.ttf`) was removed. It is a commercial font, and nothing in the
  repository shows a right to distribute it. It stays in the Git history, which was not rewritten.
- The logo of mRemoteNG was replaced everywhere in the application and the installer by one made for this project. The pictures in the
  documentation still show mRemoteNG.
- VaultSharp (Apache 2.0) was replaced by code of this project that uses the public HTTP API of HashiCorp Vault and OpenBao.
- The AWS SDK (Apache 2.0) was replaced by code of this project that uses the public Query API of Amazon EC2 and Signature Version 4.
- The start menu entries License and Credits of the installer led to files that did not exist. They work now.

## Assessment

| Requirement | Result |
|-|-|
| License files, copyright and authors kept | Met, checked by `Tools/Test-LicenseCompliance.ps1` in every build. The change of names was made in commits of their own, so `git log --follow` and `git blame` still show the authors |
| Every distributed package has a known license, and its text and notices are delivered | Met, checked in every build, also for the .NET runtime |
| Source code available | Met for this repository and the GPL components; PuTTYNG linked, not rebuilt (R5) |
| All licenses fit together in one distributed program | The declared licenses of all packages fit the GPL 2, checked in every build. **Not confirmed** for the parts of the .NET runtime in the self-contained version: R2 |
| Right to use every file | Known cases replaced. **Not confirmed** for the rest: R4 |
