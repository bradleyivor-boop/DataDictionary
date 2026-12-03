# ADR-0006 — CSV SubObjectName is validated, not stored

Status: Accepted (owner, 2026-12-02, Q4). Internal draft.

## Decision
The `Sub-Object Name` column is validated against the object's compositions and reported as a warning that it is not stored (plan R-IMP-11).

## Consequences
Composition is managed in the application, not through import. Import tests cover the warning (UT-IMP-02).
