# Releasing

## The version

`VersionPrefix` in [Directory.Build.props](../Directory.Build.props) is the only place with the version. Everything else reads it: the program, the plugins, the installer, the names of the files and the update files.

| | Development build | Release |
|-|-|-|
| Shown in the program and in the file properties | `1.0.0-dev.123` | `1.0.0` |
| File version | `1.0.0.123` | `1.0.0.123` |
| Name in the list of installed programs | Huherko Remote 1.0.0-dev.123 (64 bit) | Huherko Remote (64 bit) |
| Tag | `v1.0.0-dev.123` | `v1.0.0` |

- Every build is a development build, unless the release workflow is told otherwise.
- The last number counts the hours since 1 January 2027, so it grows without a commit. It decides which options of a user are the latest.
- Windows Installer ignores that number. Two packages with the same first three numbers replace each other, in both directions.
- After a release, raise `VersionPrefix` and add a heading to `CHANGELOG.md`, before the next build is given to anybody.
- The connections file (3.0), the database (3.3.x) and the plugins have versions of their own.

Development builds from before January 2027 were called 1.78.3. Windows takes 1.0.0 for older, so the installer has a new upgrade code and removes these builds by their old one. Their options are taken over at the first start. Do not install such a build again over 1.0.0: it does not know the new code, and would be a second program in the same folder.

## A release

1. Answer the open questions in [LICENSE_COMPLIANCE.md](../LICENSE_COMPLIANCE.md).
2. Finish the text in `docs/release-notes/<version>.md` and remove the remark that it is a draft.
3. Decide about the signature: [CODE_SIGNING.md](CODE_SIGNING.md). Without one, which is how 1.0.0 is released, nothing has to be set up; the files are not signed and users compare the checksums.
4. Actions > Release > Run workflow on `master`, with the box "Release build". Without the box it makes a development build.
5. Check the draft: the files, `SHA256SUMS.txt`, the text, an installation on a test computer. Then publish it. Until then nobody sees it, and there is no tag.

The workflow stops if the tag exists already, or if `CHANGELOG.md` does not start with this version.
