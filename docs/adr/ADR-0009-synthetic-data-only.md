# ADR-0009 — Synthetic data only

Status: Accepted (owner, 2026-12-02, Q7). Internal draft.

## Decision
All environments hold synthetic data only until Privacy/Legal confirm otherwise. The dictionary stores metadata only and never the personal data its fields describe.

## Consequences
- Test and seed data is synthetic; no client or personal data in the repo or CI.
- Lifting this restriction needs written confirmation from Privacy/Legal and an ADR superseding this one.
- A data leak or incident is reported to the ESC Portal immediately.
