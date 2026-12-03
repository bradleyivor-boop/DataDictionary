# ADR-0016 — Excel import

Status: Accepted (owner, 2026-12-02, V7). Internal draft.

## Decision
`.xlsx` import is in scope in P6, using the same headers and pipeline as CSV. An MIT-licensed Open XML library is used once its licence is cleared and recorded in `docs/dependencies.md`. Cells with formulas are rejected.

## Consequences
Library choice is an open item for P6. Export neutralises formula-injection characters (leading `=`, `+`, `-`, `@`, tab, CR).
