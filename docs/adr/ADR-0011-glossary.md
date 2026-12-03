# ADR-0011 — Glossary link and lightweight term table

Status: Accepted (owner, 2026-12-02, V2). Internal draft.

## Decision
Fields carry a `GlossaryTermId` link to a lightweight glossary term table. The full glossary lifecycle (status, owners, hierarchy) is backlog.

## Consequences
Import resolves glossary terms by name; an unknown term is an error. See plan.md section 9 for what is deferred.
