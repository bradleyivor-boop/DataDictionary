# ADR-0007 — Data migration scope

Status: Accepted (owner, 2026-12-02, Q5). Internal draft.

## Decision
Migrate objects, fields, mappings, reference lists and notes from the previous database with a re-runnable tool and reconciliation report. Audit history is archived, not migrated. Users and passwords are not migrated.

## Consequences
- Trial migration in P4, final in P8 (plan section 6).
- Real data may only enter a non-synthetic environment after Privacy/Legal lift ADR-0009.
- The status and sensitivity value mappings need the owner's approval before P8.
