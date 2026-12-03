# ADR-0004 — Identity: Microsoft Entra ID

Status: Accepted (owner, 2026-12-02, Q2). First Admin accounts to be supplied by the owner. Internal draft.

## Decision
Microsoft Entra ID (OIDC) is the only identity and role source. No local accounts or passwords, and no in-app role assignment. Local development uses a dev-only test identity provider compiled out of Release. Integrations use client credentials.

## Consequences
- Entra app registration and app roles must be requested in P0 (risk 4); the dev identity provider covers the gap.
- A principal with no role gets nothing and no row is created (D-16).
- Release refuses to start with the dev identity enabled (IT-SEC-04).
