# Architecture decision records

Internal draft. One file per decision, named `ADR-nnnn-short-title.md`. Status is Accepted, Proposed (awaiting an owner or external input) or Superseded. Changing a decision means a new ADR plus a dated line in plan.md section 8.

| ADR | Decision | Source | Status |
|---|---|---|---|
| 0001 | ADR format and process | P0 | Accepted |
| 0002 | SQL Server LocalDB for local dev and integration tests | owner, chat 2026-12-03 | Accepted |
| 0003 | UI stack: Blazor Server and MudBlazor | Q1 | Accepted |
| 0004 | Identity: Microsoft Entra ID | Q2 | Accepted (first Admins pending) |
| 0005 | Hosting: container-ready, Azure App Service | Q3 | Accepted |
| 0006 | CSV SubObjectName validated, not stored | Q4 | Accepted |
| 0007 | Data migration scope | Q5 | Accepted |
| 0008 | Four-eyes approval | Q6 | Accepted |
| 0009 | Synthetic data only | Q7 | Accepted |
| 0010 | Revisions model | V1 | Accepted |
| 0011 | Glossary link and lightweight term table | V2 | Accepted |
| 0012 | Classification scheme and PII lists | V3 | Accepted (placeholder seed until Security/Privacy supply the scheme) |
| 0013 | Roles from Entra, Admin cannot approve, domain scoping | V4 | Accepted |
| 0014 | Retention schedules | V5 | Accepted (contents pending from Privacy/Legal) |
| 0015 | Key strategy and collation (ADR-KEY): sequential Guid clustered key | V6 | Accepted (owner, 2026-12-03; spike results in ADR-0015-key-strategy-results.md) |
| 0018 | Data grid: MudBlazor MudDataGrid with server-side data (grid spike) | AC-P0-11 | Accepted (owner, 2026-12-03) |
| 0019 | Scale-out with sticky sessions and shared Data Protection keys; strict CSP (scale-out and CSP spike) | AC-P0-12 | Accepted (owner, 2026-12-03); shared key store still to be chosen |
| 0020 | CI/CD on GitHub Actions; infrastructure as code in Bicep | owner, chat 2026-12-03 | Accepted (pipelines and Bicep are unvalidated drafts) |
| 0016 | Excel import | V7 | Accepted |
| 0017 | Availability, RPO/RTO, residency, users | V8 | Proposed (owner to confirm; region to be stated) |
