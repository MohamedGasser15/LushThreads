# LushThreads — CI/CD Architecture & Operations Guide

This guide documents the GitHub Actions Continuous Integration and Continuous Delivery / Deployment (CI/CD) pipeline defined in [`.github/workflows/ci.yml`](../.github/workflows/ci.yml).

---

## 1. Pipeline Overview

- **Continuous Integration (`build-and-test`):** On every push/PR targeting `master` or manual `workflow_dispatch`, restores dependencies, compiles Tailwind CSS, validates JavaScript syntax, scans npm (`--audit-level=high`) and NuGet (`--vulnerable --include-transitive`) dependencies, builds `LushThreads.sln` in `Release` with `TreatWarningsAsErrors=true`, verifies EF Core has no pending model changes, starts SQL Server LocalDB (`MSSQLLocalDB`), executes all **181** tests, and uploads `.trx` results (`if: always()`).
- **Continuous Delivery (`publish-artifact`):** Runs only after `build-and-test` succeeds. Rebuilds Tailwind CSS, publishes `LushThreads.Web.csproj` in `Release`, removes `appsettings.Development.json` and logs, verifies required binaries/assets (`LushThreads.Web.dll`, `tailwind.output.css`, `placeholder.svg`, `storefront-modals.js`, `SkiaSharp` native libraries, no `node_modules`, no `*.mdf`, no real secrets), and uploads `lushthreads-release` (`retention-days: 14`).
- **Continuous Deployment (`deploy-production`):** Runs **only** on `master` (`push` or `workflow_dispatch`) after both `build-and-test` and `publish-artifact` succeed. Uses the GitHub `production` Environment (supporting manual approval), downloads the exact validated `lushthreads-release` artifact, deploys to MonsterASP via `msdeploy.exe` (`WMSVC`), and runs an HTTP `200` health check against `https://lushthreads.runasp.net/`.

---

## 2. Pipeline Flow

```mermaid
flowchart LR
    A[push / PR to master / workflow_dispatch] --> B[Job 1: build-and-test<br/>windows-latest, 25m]
    B -->|Success| C[Job 2: publish-artifact<br/>windows-latest, 15m]
    C -->|master push or dispatch| D[Job 3: deploy-production<br/>Environment: production, concurrency locked]
    D --> D1[Download lushthreads-release artifact]
    D1 --> D2[MSDeploy sync WMSVC + DoNotDeleteRule + AppOffline + skip configs/images]
    D2 --> D3[HTTP 200 Health Check https://lushthreads.runasp.net/]
```

---

## 3. Security & Concurrency Controls

- **Least-Privilege Permissions:** `permissions: contents: read` at workflow and job levels; `persist-credentials: false` on all `actions/checkout@v4` steps; `pull_request_target` is never used.
- **Concurrency:**
  - Feature/PR CI runs cancel superseded in-progress runs (`cancel-in-progress: ${{ github.ref != 'refs/heads/master' }}`).
  - `deploy-production` uses a dedicated concurrency group (`production-monsterasp-deploy`, `cancel-in-progress: false`) so a live MSDeploy sync is never aborted mid-flight.
- **Strict TLS Validation:** `-allowUntrusted` is **omitted** from `msdeploy.exe` arguments so TLS certificate validation is never bypassed.

---

## 4. Production Data, Configuration & Image Protection

The `deploy-production` job protects live MonsterASP state using:
- **`-enableRule:DoNotDeleteRule` (`SkipExtraFilesOnServer=true`):** Preserves existing files on MonsterASP that are not in the package (uploaded `wwwroot/img/products/`, server-side configs, and local Data Protection keys if present).
- **`-enableRule:AppOffline` (`EnableMsDeployAppOffline=true`):** Places `App_Offline.htm` during file sync to cleanly stop IIS and avoid DLL file locks, then removes it to trigger a clean application restart.
- **`-skip:objectName=filePath,absolutePath=".*appsettings(\.Production)?\.json"`:** Prevents the sanitized `appsettings.json` in the artifact from overwriting any server-side configuration or secrets.
- **`-skip:objectName=dirPath,absolutePath=".*wwwroot\\img\\products"`:** Defense-in-depth skip rule protecting uploaded product images.
- **Database Safety Gate (Persistent & Fail-Closed):** `build-and-test` resolves the latest migration ID in `LushThreads.Infrastructure/Migrations/` (`latest_migration`). `deploy-production` compares `latest_migration` against the GitHub Repository/Environment Variable `PRODUCTION_APPLIED_MIGRATION`. If `PRODUCTION_APPLIED_MIGRATION` is unset or does not match `latest_migration` (and `workflow_dispatch` `confirm_migrations_applied` is not `true`), deployment is **blocked** across all subsequent pushes until the DBA/owner applies the reviewed idempotent SQL script manually and updates `PRODUCTION_APPLIED_MIGRATION`. CI jobs never receive production database credentials.

---

## 5. Required GitHub Secrets & Variables

Configure these **4** secrets and **1** variable under **GitHub Repository → Settings → Environments → `production`** (or Repository Settings → Secrets and variables → Actions):

| Secret Name | Purpose | Where to Obtain |
|---|---|---|
| `MONSTERASP_WEBDEPLOY_SERVICE_URL` | WMSVC host/URL (e.g., `site23310.siteasp.net`) | MonsterASP Control Panel → Web Deploy settings (or `MSDeployServiceURL` in `.pubxml`) |
| `MONSTERASP_WEBDEPLOY_SITE_PATH` | IIS application/site path (e.g., `site23310`) | MonsterASP Control Panel (or `DeployIisAppPath` in `.pubxml`) |
| `MONSTERASP_WEBDEPLOY_USERNAME` | Web Deploy username (e.g., `site23310`) | MonsterASP Control Panel (or `UserName` in `.pubxml`) |
| `MONSTERASP_WEBDEPLOY_PASSWORD` | Web Deploy password | MonsterASP Control Panel → Hosting / Web Deploy password |

---

## 6. Manual GitHub Setup & Rollout Checklist

1. **Create `production` Environment:** **Settings → Environments → New environment** → name it `production`.
2. **Enable Initial Manual Approval:** Under `production` Environment → **Required reviewers**, add yourself (note: Environment protection rules on private repositories may require GitHub Pro/Team/Enterprise; public repositories support them on Free plans).
3. **Add Environment Secrets:** Add the 4 `MONSTERASP_WEBDEPLOY_*` secrets listed above.
4. **Configure Branch Protection on `master`:** **Settings → Branches → Add branch protection rule** for `master` → require PRs and require status check **`Build, Security Scan & Test`**.
5. **Initial Manual Verification:** Push/merge to `master` (or trigger `workflow_dispatch`), approve the pending `production` deployment, and verify MSDeploy TLS trust, WMSVC reachability, and the HTTP `200` health check.
6. **Enable Fully Automatic Deployment:** Once initial deployment succeeds cleanly, remove **Required reviewers** from the `production` Environment (if desired) so future merges to `master` deploy automatically after CI passes.

---

## 7. Rollback Procedure

1. Open **Actions → LushThreads CI/CD** and select the last known-good workflow run on `master`.
2. Download the `lushthreads-release` artifact (retained for 14 days).
3. Re-run that workflow or deploy the downloaded artifact via Visual Studio Web Deploy / `msdeploy.exe` with `-enableRule:DoNotDeleteRule`, `-enableRule:AppOffline`, and the `-skip` rules for `appsettings*.json` and `wwwroot/img/products`.
4. **Database Schema Compatibility (Critical):** Do **not** blindly restore an old production database backup, as that would erase orders, payments, and customer accounts created after the backup. Instead, verify whether the failed release introduced a backward-incompatible schema change; if so, apply a tested forward-fix SQL script (preserving live data) or roll forward with a hotfix rather than running incompatible binaries.
