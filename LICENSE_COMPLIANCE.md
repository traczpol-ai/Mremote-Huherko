# License compliance

State of 24 December 2026, version 1.78.3, before any release. This is a technical review of the repository, not legal
advice. **It does not confirm that the application complies with all licenses.** The open questions R1 to R4 should be
answered by a lawyer or the owners of the rights before binaries are distributed.

## The project

| | |
|-|-|
| Original projects | mRemote by Felix Deimel (up to 2009), continued as mRemoteNG since 2010 |
| New name | Huherko Remote, since version 1.78.3. On 24 December 2026 the program files, folders and registry keys got it too |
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

The MSI and ZIP files contain a combined work: the application and components under the Apache License 2.0. That combination is
only possible under version 3 of the GPL. So this project distributes the binaries as a whole **on the terms of the GPL 3**, based
on the first reading above. Each copy says so in `Licenses\README.txt` and contains both texts, `COPYING.txt` (GPL 2) and
`GPL-3.0.txt`. The source code keeps its licenses.

This is a choice of this project, not a confirmed fact. If the second reading is right, nobody but the authors of mRemote and
mRemoteNG could allow the combination. The answer of the mRemoteNG project or a lawyer is still open (R1).

New files that were written for this project from the ground up are marked `GPL-2.0-or-later`. They fit both readings.

## Obligations and what was done

| Obligation | Where it comes from | State |
|-|-|-|
| Keep copyright notices and the license text | GPL 2 section 1; MIT, BSD, Apache | Done. No notice was removed. `COPYING.txt` and `CREDITS.md` are unchanged |
| Name the original authors | As above | Done: About window, file properties, `README.md`, `CREDITS.md` |
| Say that the program was changed, and when | GPL 2 section 2 a, GPL 3 section 5 a | Done in `README.md` and `CHANGELOG.md`. The changed files have no notice of their own, as in mRemoteNG (R6) |
| Whole work under the GPL | GPL 2 section 2 b | No new license was added. Open: R1 and R2 |
| Show copyright and the missing warranty | GPL 2 section 2 c | Done in the About window |
| License with every copy | GPL 2 section 1, GPL 3 section 4 | Done: folder `Licenses` in the MSI and ZIP files, checked by the build |
| Source code for every binary | GPL 2 section 3, GPL 3 section 6 | `Licenses\README.txt` and the About window link the exact commit of this repository. The first also links the versions of VncSharpCore, MySql.Data, PuTTYNG and WiX. The build checks the commit and the versions of the GPL packages |
| Notices of the components | MIT, BSD, Apache section 4 | Done: `THIRD_PARTY_NOTICES.md` and the folder `Licenses\Packages` with the license and notice files of every package, checked by the build |
| No impression of an official version | GPL 3 section 5 a, trademark law | The program, its files, folders, installer and plugins have names of their own. The old name is left only where it says where the program or its data comes from, or where a file format needs it. `Tools/Test-OriginalName.ps1` checks that in every build |
| No use of names of others | Trademark law, Apache section 6, BSD | The name and logo of mRemoteNG are used only to say where the program comes from. The trademark entry of Profi-KOM Ltd. was removed from the file properties, because that company did not make this version |

The company in the file properties and the installer is "Huherko", the name of the project. It names who publishes this
version and claims nothing about the code of others.

## Components

`THIRD_PARTY_NOTICES.md` lists the packages and the other components. By license:

| License | Components |
|-|-|
| MIT, BSD-3-Clause, public domain | Most packages, PuTTY |
| GPL-2.0-only as declared | VncSharpCore |
| GPL-2.0-only with the Universal FOSS Exception | MySql.Data |
| Microsoft Reciprocal License | WiX Toolset, only in the installer |

CREDITS.md also names CefSharp and ObjectListView, which the application no longer contains. The entries were left as they are.

## Open questions

They were in mRemoteNG before the name change and could not be settled from the repository.

### R1. GPL 3 and GPL 2 in one program (critical)
ObjectListView, which was under GPL 3 or later, is no longer part of the application: its lists and the connection tree are controls
of this project based on Windows Forms. The binaries are still distributed under GPL 3 because of R2. The Free Software Foundation
[treats GPL 2 alone as incompatible with GPL 3](https://www.gnu.org/l/license-list.html). The combination can only work under
GPL 3, which needs:

- the application to allow it. That depends on the reading of its license above.
- VncSharpCore to allow it. Its package declares `GPL-2.0-only`, but the source files at the same commit (af4591b of
  mRemoteNG/VncSharpCore) say version 2 or any later version, as do those of the original VncSharp. The package entry looks like a
  mistake. The mRemoteNG project can confirm that.
- MySql.Data to allow it. Its Universal FOSS Exception may cover it; that needs a legal check.

### R2. Apache License 2.0 (settled in 1.78.3)
Apache 2.0 does not fit GPL 2. The four components under it (VaultSharp, the AWS SDK, log4net and SQLitePCLRaw) were replaced, by code of
this project or, for the log, by NLog (BSD-3-Clause).

### R3. Closed Microsoft library (settled in 1.78.3)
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
GPL 2 asks for them in the changed files. mRemoteNG never had them, and Git shows the author and date of every change. GPL 3 only asks
for a notice in the work, which `README.md` and `Licenses\README.txt` have.

### SQLite (settled in 1.78.3)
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
| All licenses fit together in one distributed program | **Not confirmed**: R1, R2 |
| Right to use every file | Known cases replaced. **Not confirmed** for the rest: R4 |
