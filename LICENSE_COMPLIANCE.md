# License compliance

State of 24 December 2026, version 1.78.3, before any release. This is a technical review of the repository, not legal
advice. **It does not confirm that the application complies with all licenses.** The open questions R1 to R4 should be
answered by a lawyer or the owners of the rights before binaries are distributed.

## The project

| | |
|-|-|
| Original projects | mRemote by Felix Deimel (up to 2009), continued as mRemoteNG since 2010 |
| New name | Huherko Remote, since version 1.78.3 |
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

This leaves two readings: version 2 only, or, by section 9 of the license, any version because none is specified. This
review does not choose one. The name change does not change the license: all code stays under the license it had.

## Obligations and what was done

| Obligation | Where it comes from | State |
|-|-|-|
| Keep copyright notices and the license text | GPL 2 section 1; MIT, BSD, Apache | Done. No notice was removed. `COPYING.txt` and `CREDITS.md` are unchanged |
| Name the original authors | As above | Done: About window, file properties, `README.md`, `CREDITS.md` |
| Say that the program was changed, and when | GPL 2 section 2 a | Done in `README.md` and `CHANGELOG.md`. The changed files have no notice of their own, as in mRemoteNG (R6) |
| Whole work under the GPL | GPL 2 section 2 b | No new license was added. Open: R1 to R3 |
| Show copyright and the missing warranty | GPL 2 section 2 c | Done in the About window |
| License with every copy | GPL 2 section 1 | Done: folder `Licenses` in the MSI and ZIP files, checked by the build |
| Source code for every binary | GPL 2 section 3 | The repository is public. The release workflow links the exact commit. PuTTYNG is open: R5 |
| Notices of the components | MIT, BSD, Apache section 4 | Done: `THIRD_PARTY_NOTICES.md`. Packages with a NOTICE file: R7 |
| No use of names of others | Trademark law, Apache section 6, BSD | The name and logo of mRemoteNG are used only to say where the program comes from. The trademark entry of Profi-KOM Ltd. was removed from the file properties, because that company did not make this version |

The company in the file properties and the installer is "Huherko", the name of the project. It names who publishes this
version and claims nothing about the code of others.

## Components

`THIRD_PARTY_NOTICES.md` lists the 53 packages and the other components. By license:

| License | Components |
|-|-|
| MIT, BSD-3-Clause, public domain | Most packages, PuTTY |
| Apache-2.0 | AWSSDK, log4net, OpenTelemetry, SQLitePCLRaw, VaultSharp |
| GPL-2.0-only as declared | VncSharpCore |
| GPL-2.0-only with the Universal FOSS Exception | MySql.Data |
| GPL-3.0-or-later | ObjectListView |
| Microsoft Software License Terms | Microsoft.Data.SqlClient.SNI.runtime |
| Microsoft Reciprocal License | Two dialog files of the installer |

CREDITS.md also names CefSharp, which the application no longer contains. The entry was left as it is.

## Open questions

All of them were in mRemoteNG before the name change and could not be settled from the repository.

### R1. GPL 3 and GPL 2 in one program (critical)
ObjectListView is under GPL 3 or later and is compiled into the application. The Free Software Foundation
[treats GPL 2 alone as incompatible with GPL 3](https://www.gnu.org/l/license-list.html). The combination can only work under
GPL 3, which needs:

- the application to allow it. That depends on the reading of its license above.
- VncSharpCore to allow it. Its package declares `GPL-2.0-only`, but the source files at the same commit (af4591b of
  mRemoteNG/VncSharpCore) say version 2 or any later version, as do those of the original VncSharp. The package entry looks like a
  mistake. The mRemoteNG project can confirm that.
- MySql.Data to allow it. Its Universal FOSS Exception may cover it; that needs a legal check.

### R2. Apache License 2.0 (critical if the application is GPL 2 only)
Both the [Free Software Foundation](https://www.gnu.org/l/license-list.html) and the
[Apache Software Foundation](https://apache.org/licenses/GPL-compatibility.html) describe Apache 2.0 as usable together with GPL 3
but not with GPL 2. If the application can be used under GPL 3, this question is settled too.

### R3. Closed Microsoft library (critical)
Microsoft.Data.SqlClient.SNI.runtime comes under the Microsoft Software License Terms, without source code. SQL Server connections use
it on Windows. The GPL has an exception for components of the operating system, but it is doubtful here, because this library comes with
the application. The authors of the application could allow the combination, or the connector could be distributed separately.

### R4. Files whose origin or right of use is not documented
- FilteredPropertyGrid, InputBox, IP TextBox and ADTree in `CREDITS.md` have an author but no license. Code Project articles
  are often under the Code Project Open License, which would not fit the GPL.
- The icons ending in `_16x` look like the Visual Studio Image Library, which has its own terms. The icons of connections show marks
  of other companies, such as Apple and Windows, and the SQL options page shows the logo of SQL Server.
- `Tools/exes` contains `link.exe`, `editbin.exe`, `dumpbin.exe` and `mspdbcore.dll` of Visual Studio and `sigcheck.exe` of
  Sysinternals. They are not part of the application, but the public repository distributes them. The current builds do not use them.
  Removing them is recommended; they would stay in the history.

### R5. Source code of PuTTYNG.exe
The binary says "Release 0.85 mRemoteNG". Its license is MIT, so source code is not required. The changes are public in
https://github.com/mRemoteNG/PuTTYNG, but no build that leads to exactly this file was checked.

### R6. Notices of change in every file
GPL 2 asks for them in the changed files. mRemoteNG never had them, and Git shows the author and date of every change. Whether that is
enough was not settled.

### R7. NOTICE files of Apache packages
The license check reads the license that a package declares. It does not collect NOTICE files from packages. log4net and the AWS SDK are
the ones to look at.

### R8. WiX Toolset 7 (settled)
The installer is built with WiX packages that the build makes from the source code of WiX, unchanged and under the Microsoft
Reciprocal License. The maintenance fee agreement names only the released binaries, which are no longer used: section 4 allows
compiling the source code without it. `mRemoteNGInstaller/WiX/README.md` has the details, also why `AcceptEula` is still set.
Every build of the installer in GitHub Actions checks that no other WiX package was used.

The MSI contains code of WiX: dialogs, texts and pictures, and the custom action library of the extension Util. Therefore
`THIRD_PARTY_NOTICES.md` names it with its source code, and the installed application contains `Licenses\MS-RL.txt`.

## Settled with this change

- The Windows API Code Pack was removed. Its license forbids distributing it so that it becomes subject to a license that requires
  source code or allows everyone to change it, which the GPL does. The two folder dialogs that used it are now those of Windows Forms.
- The font Handel Gothic (URW Software, 1994, in `HandelGotDBol.ttf`) was removed. It is a commercial font, and nothing in the
  repository shows a right to distribute it. It stays in the Git history, which was not rewritten.
- The logo of mRemoteNG was replaced everywhere in the application and the installer by one made for this project. The pictures in the
  documentation still show mRemoteNG.
- The start menu entries License and Credits of the installer led to files that did not exist. They work now.

## Assessment

| Requirement | Result |
|-|-|
| License files, copyright and authors kept | Met, checked by `Tools/Test-LicenseCompliance.ps1` in every build |
| Every distributed package has a known license | Met, checked in every build |
| Source code available | Met for this repository, not verified for PuTTYNG (R5) |
| All licenses fit together in one distributed program | **Not confirmed**: R1, R2, R3 |
| Right to use every file | **Not confirmed**: R4 |
