# ADR-0005 — Hosting: container-ready, Azure App Service

Status: Accepted (owner, 2026-12-02, Q3). Internal draft.

## Decision
The app is container-ready and deployed to Azure App Service. Infrastructure is defined as code (Bicep or Terraform, to be chosen) with Key Vault for secrets.

## Consequences
- Local development does not need a container runtime (ADR-0002). A container build is still verified in CI once an approved runtime exists.
- Data residency region is still to be stated (ADR-0017).
