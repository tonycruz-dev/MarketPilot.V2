# Phase 8A.5 — Open-Source Publication Preparation

**Date:** 13 December 2026
**Repository:** <https://github.com/tonycruz-dev/MarketPilot.V2>
**Local branch:** `main`

## Current checkpoint

The owner approved MIT licensing for original MarketPilot V2 source, history rewriting with the exact GitHub-generated noreply address supplied privately, and generalizing local database identifiers. The approved changes are being prepared locally. The current GitHub repository is public and has no branch refs; the local `main` branch and existing `origin` are preserved. **No push or Git history rewrite has occurred yet.** The exact noreply address is not reproduced in project documentation or reports.

The existing user-secrets store identifier is retained in the project because it resolves the owner's existing local credentials. It is a configuration locator, not a credential. Owner-specific database and schema names are now held only in ignored Development settings; tracked source and synthetic CI use generic values.

## Changes prepared

- Added the approved MIT `LICENSE`, `CONTRIBUTING.md`, and `THIRD-PARTY-NOTICES.md`; updated README, security, setup, database, and change-log documentation.
- Added Gitleaks history scanning and NuGet/npm vulnerability checks to GitHub Actions; repository workflow permissions remain read-only and no deployment job was added.
- Replaced hard-coded local database/schema names with generic configuration keys and a validated LocalDB target allowlist. Existing Development settings retain the owner's local target; CI uses an isolated synthetic database and schema.
- Removed the unreferenced hero image (source/licence could not be established), unused starter logo/sprite assets, and replaced the browser favicon with a new original MarketPilot SVG mark.
- Kept broker and Copilot credentials out of React configuration. The anonymous market overview continues to publish instrument metadata only; broker prices remain disabled pending redistribution permission.

## Verification so far

- Gitleaks 8.30.1 found no secret matches in the earlier history/tree scan. A new complete history and source-tree scan is required after the approved rewrite.
- .NET Release build passed; full suite passed 91/91.
- React tests passed 25/25; production build passed with a Vite warning for one 553 kB minified chart-renderer chunk.
- npm audit and the NuGet transitive audit reported no vulnerable packages. License metadata review found MIT, Apache-2.0, ISC, BSD-3-Clause, 0BSD, and MPL-2.0; the only npm `UNLICENSED` label is the app root marked `private`, while `Client/package.json` and the lockfile both declare MIT.
- Workflow YAML parsed successfully and current relative documentation links resolve.
- The API and frontend were not serving on ports 5196/5175 at the start. A local smoke-test process launch was rejected by the execution policy, so live HTTP/browser operation is not verified. No app process was stopped, started, or modified.

## Remaining work before final publication review

1. Make a restricted-ACL recovery bundle outside the repository.
2. Rewrite all unpublished commits to replace personal author/committer email, scrub historic local paths/database identifiers, and remove the unverified asset paths. Preserve names, messages, dates, and commit ordering; keep `main`.
3. Re-run Gitleaks over all rewritten refs and the current tree; verify author metadata, paths, synthetic fixtures, licences, and absence of private financial records.
4. Re-run the complete .NET and React tests, Release builds, dependency audits, and local documentation checks; report the live application smoke-test limitation.
5. Present a final pre-push review. The owner must then explicitly approve the first push. No push/force-push, production access, database writes, or Phase 8B work is authorized.

The remote currently has no refs and reports `master` as its default branch. Resolve the default branch to `main` through GitHub settings only after final release approval. Phase 8A.3 MFA and live GPT-6 Luna owner checks remain outstanding. Phase 8B has not started.
