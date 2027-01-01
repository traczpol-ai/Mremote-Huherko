#!/usr/bin/env python3
"""Looks for secrets in every line that a commit has ever added, not only in the current files.

    python3 -I Tools/find_secrets.py            the history of the current commit
    python3 -I Tools/find_secrets.py --all      the history of all branches and tags

Needs the full history (fetch-depth: 0) and nothing but Python and git. A finding is reported with its rule, commit and
path, never with the value: the logs of this repository are public. A removed secret stays in the history, so it has to be
revoked, not only deleted.
"""
import argparse
import re
import subprocess
import sys

# Formats which are rarely something else. A general search for "password =" finds hundreds of settings and labels here.
RULES = {
    "private-key": r"-----BEGIN (?:RSA |DSA |EC |OPENSSH |ENCRYPTED |PGP )?PRIVATE KEY(?: BLOCK)?-----",
    "putty-private-key": r"\bPrivate-Lines: \d",
    "aws-access-key": r"\b(?:AKIA|ASIA)(?!.{9}EXAMPLE)[A-Z2-7]{16}\b",
    "aws-secret-key": r"(?i:aws_?secret_?(?:access_?)?key)\W{1,6}[A-Za-z0-9/+]{40}\b",
    "github-token": r"\b(?:gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{50,})",
    "gitlab-token": r"\bglpat-[A-Za-z0-9_-]{20,}",
    "slack": r"\bxox[abeoprs]-[A-Za-z0-9-]{10,}|https://hooks\.slack\.com/services/T\w+/B\w+/\w{16,}",
    "google-api-key": r"\bAIza[A-Za-z0-9_-]{35}\b",
    "azure-storage-key": r"AccountKey=[A-Za-z0-9+/]{86}==",
    "azure-client-secret": r"\b[A-Za-z0-9_~.]{3}8Q~[A-Za-z0-9_~.-]{34}\b",
    "vault-token": r"\bhv[sbr]\.[A-Za-z0-9_-]{24,}",
    "1password-token": r"\bops_eyJ[A-Za-z0-9+/=_-]{100,}",
    "nuget-api-key": r"\boy2[a-z0-9]{43}\b",
    "npm-token": r"\bnpm_[A-Za-z0-9]{36}\b",
    "json-web-token": r"\beyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{20,}",
    "url-with-password": r"\b(?:https?|ftp|ssh|mysql|mongodb(?:\+srv)?)://[^\s/:@\"'<>{}$]+:[^\s/@\"'<>{}$]{3,}@[\w.-]+",
}
# Findings that are no secrets, as (rule, path), each with a comment that says why.
KNOWN = {
    # "user" and "secret" at a.example, to test that such an address is refused. Only in the history.
    ("url-with-password", "HuherkoRemote.Tests/Config/DatabaseConnectors/DatabaseConnectionOptionsTests.cs"),
}
ANY_RULE = re.compile("|".join(f"(?P<r{i}>{pattern})" for i, pattern in enumerate(RULES.values())))
RULE_NAMES = list(RULES)
SAMPLES = {
    "private-key": "-----BEGIN " + "RSA PRIVATE KEY-----",
    "aws-access-key": "AKIA" + "ABCDEFGHIJKLMNOP",
    "github-token": "ghp_" + "a1" * 18,
    "vault-token": "hvs." + "a1" * 12,
    "url-with-password": "https://" + "someone:something@example.org",
}


def added_lines(revisions):
    """Yields (commit, path, line). A merge shows the lines that are in none of its parents."""
    command = ["git", "-c", "core.quotePath=false", "log", *revisions, "-p", "--cc", "-U0", "--no-color", "--no-ext-diff",
               "--no-textconv", "--no-renames", "--format=%x00%H"]
    with subprocess.Popen(command, stdout=subprocess.PIPE) as git:
        commit = path = ""
        in_header = False
        for raw in git.stdout:
            if raw.startswith(b"\0"):
                commit = raw[1:].strip().decode()
            elif raw.startswith(b"diff --"):
                in_header = True
            elif in_header and raw.startswith(b"+++ "):
                path = raw[4:].strip().decode("utf-8", "replace").removeprefix("b/")
            elif raw.startswith(b"@@"):
                in_header = False
            elif not in_header and raw.lstrip(b" ").startswith(b"+"):
                yield commit, path, raw.decode("utf-8", "replace")
    if git.returncode != 0:
        sys.exit(f"git log failed with exit code {git.returncode}")


def main():
    parser = argparse.ArgumentParser(description="Looks for secrets in the history of this repository")
    parser.add_argument("--all", action="store_true", help="all branches and tags instead of the current commit")
    options = parser.parse_args()

    for rule, sample in SAMPLES.items():
        match = ANY_RULE.search(sample)
        if not match or RULE_NAMES[int(match.lastgroup[1:])] != rule:
            sys.exit(f"The rule {rule} does not find its sample")
    if subprocess.run(["git", "rev-parse", "--is-shallow-repository"], capture_output=True, text=True, check=True).stdout.strip() != "false":
        sys.exit("The history is not complete. Check out with fetch-depth: 0")

    found = {}
    commits = set()
    lines = 0
    for commit, path, line in added_lines(["--all"] if options.all else ["HEAD"]):
        commits.add(commit)
        lines += 1
        for match in ANY_RULE.finditer(line):
            rule = RULE_NAMES[int(match.lastgroup[1:])]
            if (rule, path) not in KNOWN:
                found.setdefault((rule, path), []).append(commit)

    print(f"Read {lines} added lines of {len(commits)} commits")
    if lines == 0:
        sys.exit("No line was read")
    for (rule, path), where in sorted(found.items()):
        print(f"::error title=Possible secret::{rule} in {path}, {len(where)} times, first in commit {where[-1][:12]}")
    if found:
        sys.exit(1)
    print("No secrets found")


if __name__ == "__main__":
    main()
