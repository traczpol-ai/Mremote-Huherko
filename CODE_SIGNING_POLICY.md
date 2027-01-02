# Code signing policy

> **Draft.** The files of Huherko Remote are not signed yet. SignPath Foundation has not accepted this project, and no application has been sent. The parts
> in square brackets have to be filled in or removed first.

[Only after SignPath Foundation has accepted the project:] Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org)

## What is signed

- Only files that the workflow `Build_NB.yml` of this repository built from its source code: `HuherkoRemote*.exe`, `HuherkoRemote*.dll`, `ExternalConnectors*.dll`, the bundled plugins and the installer.
- Files of others, such as libraries, PuTTYNG and the .NET runtime, are included as their authors made them and are not signed by us.
- All signed files have the product name "Huherko Remote" and the same product version.

## Team

| Role | Members |
|-|-|
| Committers and reviewers | [names and GitHub accounts] |
| Approvers of every signing request | [names and GitHub accounts] |

- Changes by others come as pull requests. A reviewer reads them before they are merged.
- An approver allows every release by hand.
- Everybody in the team uses multi-factor authentication for GitHub and for the signing service.

## Privacy

[To be confirmed by the maintainer:] This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or
operating it. It connects to the servers, databases and password vaults that the user or an administrator has set up. The check for updates is off unless an address for it is configured.

## Problems

Report a signed file that should not exist, or that behaves in an unexpected way, as described in [SECURITY.md](SECURITY.md).
