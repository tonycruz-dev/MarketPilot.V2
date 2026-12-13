# Phase 8A.5 — Open-Source Publication Preparation

**Date:** 13 December 2026  
**Repository:** <https://github.com/tonycruz-dev/MarketPilot.V2>  
**Publication branch:** `main`  
**Publication status:** Not pushed; final owner approval is still required.

## Repository and history

The existing local repository and `main` branch were retained. GitHub confirms the existing repository is public; its default branch is `master` and it currently has no branch refs. The local `origin` points to that repository. No push or force-push has occurred.

Before rewriting history, a recovery bundle was created outside the repository, restricted to the current Windows user and system administrators, and verified with Git. The rewrite preserved the existing 11-commit sequence, author and committer names, messages, dates, source content, and `main`. All author and committer email metadata in rewritten refs uses the owner's supplied GitHub noreply identity; the exact address is omitted from this report. Repository-local author configuration uses the existing author name and supplied noreply identity; global Git configuration was not changed. Checks across all rewritten commits found no match for the former personal author address, machine-specific workspace/user paths, or environment-specific legacy database identifiers. Superseded hero/starter assets and their paths are absent from rewritten history. The final report and replacement favicon are committed as an additional local commit; the publication candidate therefore has 12 commits.

The verified pre-rewrite recovery bundle remains available locally. It contains the original metadata and must remain private; it is not part of the publication repository.

## Approved source and environment changes

- Added the approved MIT license for original MarketPilot V2 source, plus `CONTRIBUTING.md` and `THIRD-PARTY-NOTICES.md`.
- The MIT license does not grant redistribution rights to third-party market data, broker services, embedded widgets, or separately licensed assets. Provider data publication remains disabled unless redistribution rights are confirmed. Required provider/widget attribution is retained.
- Removed the unreferenced homepage hero image because its source and redistribution rights could not be established. Added a newly created SVG favicon. Removed unused starter assets.
- Replaced environment-specific database/schema defaults with generic configuration and validation. The actual owner Development target remains in ignored local settings; it is not tracked. The User Secrets locator remains in project files to preserve the existing local store; it is not a secret value.
- GitHub Actions includes full-history secret scanning, dependency vulnerability checks, .NET tests/build, React tests/build, and a synthetic LocalDB fixture. Workflow permissions are read-only and there is no automatic production deployment.
- The tracked inventory contains no local screenshots, financial exports, database backups, or private development-history reports. The separate local development-history folder is ignored and untracked.

## Final candidate verification

- Gitleaks 8.30.1 scanned all 12 commits and found no leaks. A directory scan of an exported snapshot of the tracked candidate also found no leaks. Separate metadata checks found no occurrence of the former personal email, local machine/workspace paths, or private legacy database/schema identifiers.
- .NET Release solution build succeeded with 0 warnings and 0 errors. Full .NET suite: 91 passed, 0 failed, 0 skipped.
- React tests: 25 passed across 7 files. React production build succeeded. Vite reports one advisory: the chart-renderer chunk is 553.03 kB minified (above the 500 kB threshold).
- `npm audit` found 0 vulnerabilities. NuGet audit found no vulnerable packages in the six projects.
- Workflow YAML parsed successfully. Relative links in 26 tracked Markdown documents resolve (0 broken).
- Dependency license metadata reviewed for the application includes MIT, Apache-2.0, ISC, BSD-3-Clause, 0BSD, and MPL-2.0; no known copyleft dependency was identified. `Microsoft.Data.SqlClient.SNI.runtime` has a separate Microsoft license notice, retained through package metadata. The npm root package is marked private and reports `UNLICENSED` as package metadata; the client package and lockfile declare MIT. The MIT file covers original project work only, not third-party data, services, or assets.
- The API and frontend were not serving on ports 5196/5175. A local smoke-test process launch was blocked by Windows execution policy, so live HTTP/browser operation is not verified; no policy bypass was attempted and no app process was started or stopped.

GitHub Actions will start only after the owner approves a push. Hosted CI results and GitHub-rendered documentation therefore remain pending. GitHub's default branch is `master`; changing it to `main` is a GitHub-side action and has not been made.

## Outstanding items and publication checkpoint

- The existing recovery bundle is sensitive because it predates the metadata and identifier cleanup; keep it private and outside the repository.
- Phase 8A.3 owner-assisted MFA and live GPT-6 Luna checks remain outstanding.
- No production access, database writes/migrations, broker trading, or Phase 8B work occurred.
- The repository has not been pushed. This is the final pre-push review. Wait for explicit owner approval before the first push; do not force-push.
