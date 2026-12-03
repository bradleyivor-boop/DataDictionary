# ADR-0013 — Roles from Entra, Admin cannot approve, domain scoping

Status: Accepted (owner, 2026-12-02, V4). Internal draft.

## Decision
Roles are Reader, Steward, Approver, Admin (platform only, cannot approve) and Integration, taken from Entra app roles or groups. Authorisation is deny by default, with a policy declared on every page and endpoint. Domain scoping is configurable, default off.

## Consequences
A test enumerates routes and fails on any without a policy (AT-ARCH-07). The permission matrix is tested per role (IT-SEC-01..02).
