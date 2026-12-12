# Phase 8A.4 — Source Relocation Plan

This plan was recorded before relocation. The operation is additive; it does not delete or overwrite source.

| Source | Destination | Method | Notes |
| --- | --- | --- | --- |
| `src/MarketPilot.Web` | `Client` | Copy application source, public assets, manifests, lockfile and configuration examples | Exclude `node_modules`, `dist`, `TestResults` and other generated outputs. Preserve the source directory unchanged until owner approval to clean it up. |
| `src/MarketPilot.Api` | `src/MarketPilot.Api` | Keep in place | Preserve project name, namespace, launch profile and UserSecretsId. |
| `src/MarketPilot.Core` | `src/MarketPilot.Core` | Keep in place | Preserve existing architecture and project references. |
| `src/MarketPilot.Infrastructure` | `src/MarketPilot.Infrastructure` | Keep in place | Preserve existing contexts and migration history. |
| `tests/*` | `tests/*` | Keep in place | No test project relocation. |
| `tools/MarketPilot.IdentityProvisioner` | `tools/MarketPilot.IdentityProvisioner` | Keep in place | Preserve its UserSecretsId. |
| `GlobalMarketRaceAPI/v2-investigation/prototype` | No relocation | Keep outside the V2 target | This is the earlier design prototype, inside a separate V1 Git checkout. It is not the current React app. |

No project is being replaced, no original source is being removed, and no existing Git history is being rewritten. The target folder has no `.git` directory. The existing sibling V1 repository has unrelated uncommitted changes and remains untouched. `Client` did not exist when this plan was prepared.

The solution does not include a frontend project entry; .NET project references therefore remain unchanged. Vite's API proxy and development port will be set through non-secret environment variables in the local startup script. The actual frontend dependency lockfile will live at `Client/package-lock.json`; the empty root npm lockfile is not a frontend lockfile and will be excluded from version control without deleting it.
