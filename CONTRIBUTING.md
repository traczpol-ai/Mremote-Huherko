# Contributing to Huherko Remote

Bug reports, translations, documentation and code are welcome.

## Problems and ideas

Search the [issues](https://github.com/traczpol-ai/Mremote-Huherko/issues) first, then open a new one with the matching form. Remove passwords, user
names, host names and addresses from logs and pictures, and never attach a connections file. Report vulnerabilities as described in
[SECURITY.md](SECURITY.md).

Huherko Remote is based on mRemoteNG but is a project of its own. Please report a problem to mRemoteNG only if you have seen it in
mRemoteNG itself.

## Code

1. For a larger change, open an issue first, so that nobody works in vain.
2. Create a branch from `master` and keep it to one topic.
3. Build and test as described in the [README](README.md#building). The code must compile without warnings.
4. Add tests for what you change, and an entry at the top of [CHANGELOG.md](CHANGELOG.md) if users notice it.
5. Open a pull request. All checks of GitHub Actions have to pass.

The style is in `HuherkoRemote/.editorconfig`. New files go into the folder that fits their namespace.

### What must not change by accident

Users have connections, passwords and options that later versions must read, and exchange files with mRemoteNG. So these need a reason,
a migration and tests: the format of `confCons.xml`, the tables of the database, encryption keys and entropy texts, names of options,
IDs of plugins, and folders and file names of the data. [MIGRATION.md](MIGRATION.md) explains them.

### The name mRemoteNG

The program is called Huherko Remote. The old name belongs only where it names the origin, a format, data of mRemoteNG or an address.
`Tools/Test-OriginalName.ps1` fails for every other place. If yours is justified, add it to `Tools/original-name-allowlist.txt` with the reason.

## Licenses

Contributions come under the license of the project, the [GNU General Public License](COPYING.txt). Submit only code, pictures and texts that
you wrote or that a compatible license allows, and name their source. Copyright notices, authors and license texts of others stay as they are.
A new package or a copied file needs an entry in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and `licenses/packages.json`.

Your name stays in the Git history. You can add it to [CREDITS.md](CREDITS.md); do not remove or change entries there.
