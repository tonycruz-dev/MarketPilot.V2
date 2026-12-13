# Phase 8A.5 — GitHub Publication and Repository Verification

**Date:** 13 December 2026

**Local project:** `C:\path\to\MarketPilot.V2`

## Publication status: paused

The supplied repository exists, but unauthenticated GitHub metadata reports it is **public**, contrary to the required private visibility. The repository metadata also reports `master` as its default branch. The local `main` branch is preserved. The remote has no branch refs yet, and no V2 source has been pushed.

The local remote is configured as `origin` with the supplied URL. No GitHub visibility or branch setting was changed. No push, force-push, or remote repository creation was performed. Publication is paused until the owner changes the existing repository to **Private** and confirms that setting. Because it is currently public, do not publish source to it.

The GitHub repository API returned HTTP 200, `private=false`, and default branch `master`. The public response verifies visibility; this is not an assumption based on a 404 or an unauthenticated browser view. `git ls-remote --heads origin` returned no refs.

## Local Git and author identity

- Branch: `main`.
- Seven pre-existing V2 commits were preserved unchanged; one new local checkpoint commit was added for this report.
- The working tree was clean before the report was created and is clean after the report commit.
- Remote: `origin` points to the owner-supplied GitHub repository.
- Repository-local `user.name` and `user.email` are not set. Existing commits were authored using the global identity: **Antonio Lopes da Cruz**, with an email at `hotmail.com`. The full personal address is intentionally not reproduced in this report.
- The email is stored in each commit object and would be visible to repository readers if the existing commits were pushed. Setting a noreply address now only affects future commits; it does not change existing commit metadata.

To configure the GitHub-provided address for future commits without changing global settings, retrieve it from GitHub **Settings → Emails**, then run in the repository:

```powershell
git config --local user.name "<preferred commit name>"
git config --local user.email "<GitHub-provided noreply address>"
git config --local --get user.name
git config --local --get user.email
```

For accounts created after 18 July 2017, GitHub documents a noreply form like `ID+USERNAME@users.noreply.github.com`; use the exact address shown in the owner's account settings. [GitHub: setting your commit email](https://docs.github.com/en/account-and-profile/how-tos/email-preferences/setting-your-commit-email-address), [GitHub noreply address reference](https://docs.github.com/en/account-and-profile/reference/email-addresses-reference).

Removing the email from old commits would require rewriting commit history. That has **not** been done and requires explicit owner approval. The owner may instead explicitly accept that the existing author email will be visible to private repository readers.

## Dedicated secret scan: not run

Gitleaks and other dedicated secret-scanning CLIs are not installed in this environment. The earlier Phase 8A.4 pattern-based checks are not a substitute for this required publication scan. No clean-scan result is claimed; publication remains blocked until a dedicated scan covers both all existing Git history and the current tracked tree.

Install Gitleaks from its [official releases page](https://github.com/gitleaks/gitleaks/releases/latest) and extract the Windows x64 archive. The official tool supports separate Git-history and directory scans and redacted output ([Gitleaks usage](https://github.com/gitleaks/gitleaks#usage)). Then run from the repository root:

```powershell
$gitleaks = "<path to extracted gitleaks.exe>"
$historyReport = Join-Path $env:TEMP 'marketpilot-gitleaks-history.json'
$treeArchive = Join-Path $env:TEMP 'marketpilot-v2-head.zip'
$treeRoot = Join-Path $env:TEMP 'marketpilot-v2-head'
$treeReport = Join-Path $env:TEMP 'marketpilot-gitleaks-tree.json'

& $gitleaks version
& $gitleaks git --log-opts="--all" --redact --report-format json --report-path $historyReport .
if ($LASTEXITCODE -ne 0) { throw 'Gitleaks history scan found findings or failed; do not publish.' }

git archive --format=zip --output $treeArchive HEAD
Expand-Archive -LiteralPath $treeArchive -DestinationPath $treeRoot -Force
& $gitleaks dir --redact --report-format json --report-path $treeReport $treeRoot
if ($LASTEXITCODE -ne 0) { throw 'Gitleaks tracked-tree scan found findings or failed; do not publish.' }
```

These commands write reports only under the local temporary directory. Do not paste report contents or any detected value into chat. If the scan finds anything, report the finding count and affected paths/rule categories only, then stop for remediation. No credential rotation or history rewrite is authorized automatically.

## Repository inventory

The existing `main` history contains 168 tracked files before this Phase 8A.5 report was added:

| Content | Tracked files |
| --- | ---: |
| React client (`Client/`) | 51 |
| Backend source (`src/`) | 103 |
| Unit and integration tests (`tests/`) | 17 |
| Identity Provisioner | 2 |
| Technical and portfolio documentation (`docs/`) | 20 |
| Portfolio / LinkedIn materials | 3 (included in docs count) |
| EF migration source files | 6 |
| GitHub Actions workflows | 1 |
| npm lockfile | 1 |

The tracked tree contains the React client, backend projects, solution, tests, Identity Provisioner, EF migrations, README, technical docs, Mermaid diagrams, portfolio case study, LinkedIn drafts, CI workflow, sanitized configuration example, and frontend lockfile. Local phase-report archives, SQL transfer/rehearsal scripts, screenshots, Development appsettings, environment files, database files/backups, and local exports are not tracked. The actual root `.gitignore` exclusions were checked against the tracked file list.

## CI and documentation verification

The workflow `.github/workflows/ci.yml` exists and includes .NET restore/Release build/full tests, frontend install/tests/production build, and a synthetic LocalDB fixture. It has not been triggered because no source was pushed. The fixture was not executed in CI, so hosted LocalDB setup and the workflow result remain unverified. No tests were excluded in the workflow.

The root README and local relative documentation links were checked during Phase 8A.4. GitHub rendering, GitHub-relative navigation, and Mermaid rendering cannot be verified until the repository is private and the reviewed branch is pushed. The portfolio case study and LinkedIn drafts are tracked but have not been published.

## Required owner actions and remaining checks

1. Change the existing GitHub repository visibility from **Public** to **Private** in its Settings, then confirm it is private. Do not push while it remains public.
2. Install Gitleaks and complete the redacted history and tracked-tree scans. Pause and report finding counts/paths if either scan flags content.
3. Review the existing commit author email exposure. If it must be removed, explicitly approve a proposed history rewrite; otherwise confirm acceptance of the address in the existing private-repository commits.
4. Configure a repository-local GitHub noreply address for future commits using the exact value from account settings.
5. After the remote is private, verify its default branch can be set to `main` without overwriting remote content. Remote currently has no branch refs.
6. Provide explicit approval to push the existing `main` branch. No push has occurred.
7. After push, run and review GitHub Actions; verify the LocalDB fixture, full .NET suite, React tests and production build. Verify README and Mermaid rendering on GitHub.

Phase 8A.3 MFA enrollment, repeat sign-in, live GPT-6 Luna checks, Development authentication retirement approval, and production security requirements remain outstanding. Phase 8B has not started.
