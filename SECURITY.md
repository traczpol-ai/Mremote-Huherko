# Security

## Report a vulnerability

Please do not report vulnerabilities in public issues, discussions or pull requests.

Use the private reports of GitHub: open the tab **Security** of this repository and choose
[**Report a vulnerability**](https://github.com/traczpol-ai/Mremote-Huherko/security/advisories/new). Only the maintainers can read the report.
If GitHub does not show this button, open an issue that only asks for a private contact, without any details of the vulnerability.

Helpful for the report:

- the version or commit, and whether it is the installed or the portable one
- what an attacker can do, and what they need for it
- steps to reproduce it, with made-up data

Do not send real passwords, connections files or logs with names of servers.

## Versions

There is no release of Huherko Remote yet. Fixes go into the branch `master`.

## Vulnerabilities of mRemoteNG

Huherko Remote is based on mRemoteNG. If a vulnerability is in mRemoteNG too, please also report it to
[that project](https://github.com/mRemoteNG/mRemoteNG/security), which publishes its own fixes.

## Good to know

- A connections file without a master password is encrypted with a key that is public. Set a password for the root of the connection tree, or let
  Windows protect the file (Options > Security).
- Huherko Remote copies the data of mRemoteNG on its first start. The old files stay, also backups with weaker encryption. Delete them when you no
  longer need mRemoteNG.
