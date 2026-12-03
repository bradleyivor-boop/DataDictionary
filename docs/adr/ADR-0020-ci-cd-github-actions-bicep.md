# ADR-0020 — CI/CD on GitHub Actions; infrastructure as code in Bicep

Status: Accepted (owner, chat, 2026-12-03). The pipelines and Bicep are unvalidated drafts. Internal draft.

## Decision
- CI runs on GitHub Actions (`.github/workflows/ci.yml` on every pull request and push to `main`; `nightly.yml` for the heavy checks).
- Infrastructure is defined in Bicep (`infra/main.bicep`, one parameter file per environment: test, uat, prod).
- The repository is on a personal GitHub account for now and will move to an organisation-owned location later (owner, 2026-12-03).

## What exists
- **CI:** restore, build Debug and Release with warnings as errors and the banned-API analyzer, vulnerable-package check, unit, component and integration tests, a Release build with the Release integration tests (proves the dev identity is compiled out, IT-SEC-04), Playwright smoke, CSP and grid checks, SBOM, and a non-blocking dependency review. Test results and spike reports are uploaded as artifacts.
- **Nightly:** the 50-user grid and axe run, and the two-instance scale-out and failover run.
- **Bicep:** log analytics and App Insights, Key Vault (RBAC, soft delete, purge protection), SQL server (Entra-only authentication, TLS 1.2, public access off) and database with the project collation, Linux App Service plan and web app (HTTPS only, sticky sessions, WebSockets, managed identity, no passwords in settings). `ASPNETCORE_ENVIRONMENT` is always `Production`.

## Not done, and why
- **Not validated or run.** Neither the workflows nor the Bicep has been executed or compiled. The Azure CLI and Bicep are not installed here; install them (with the owner's approval) and run `az bicep build` and `what-if` first. LocalDB on the GitHub runner image is also assumed, not confirmed.
- **No deployment pipeline yet** (AC-P0-13): promotion Test, UAT, Prod with approvals, the EF migration bundle, and rollback need an Azure subscription, federated credentials and environment protection rules.
- **Coverage gate, mutation tests, accessibility scan on every page:** need coverage and Stryker tooling first.
- **Network isolation, shared Data Protection key store, backup and DR, alerts:** open decisions (ADR-0017, ADR-0019).

## To do when the repository moves to the organisation
1. Enable secret scanning and push protection, Dependabot alerts, and Advanced Security features the organisation licenses; then make the dependency-review step blocking.
2. Branch protection on `main`: pull request required, at least one approving review from someone other than the author (four-eyes, ADR-0008), required status check `build-and-test`.
3. Add `CODEOWNERS`. Create GitHub environments `test`, `uat`, `prod` with required reviewers.
4. Pin every third-party action to a commit SHA (they are on version tags in the draft).
5. Azure sign-in from GitHub with federated (OIDC) credentials, never stored secrets; least-privilege role per environment.
6. Review runner cost and whether self-hosted or larger runners are needed.

## Consequences
Workflows run on the personal account until the move, using its free minutes; they contain no secrets. Anyone with access to a fork or the repository can read the workflows, so nothing environment-specific (region, names, group ids) is committed: parameter files read it from environment variables.
