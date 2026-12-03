# ADR-0012 — Classification scheme and PII lists

Status: Accepted with an open input (owner, 2026-12-02, V3). Internal draft.

## Decision
Use NTT DATA's classification scheme and PII and special-category lists as supplied by Security and Privacy. Until then a clearly labelled placeholder seed is used.

## Consequences
- The placeholder must be replaced before any real data is held (also blocked by ADR-0009).
- Legacy sensitivity values (General, Public, Private, Masked) map to classification and protection treatment through the owner-approved mapping (R-IMP-26).
- External dependency: Security and Privacy must supply the scheme (risk 8).
