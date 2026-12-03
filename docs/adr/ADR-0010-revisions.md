# ADR-0010 — Revisions model

Status: Accepted (owner, 2026-12-02, V1). Internal draft.

## Decision
The approved revision stays current and read-only while a new Draft revision is prepared, proposed and approved. Approved content is never edited in place. Consumers read the current Approved revision through a single query helper.

## Consequences
Highest-complexity area (risk 9); revision rules are tested first (UT-REV). Lifecycle states and roles are in plan.md section 4.
