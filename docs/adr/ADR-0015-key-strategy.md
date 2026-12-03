# ADR-0015 — Key strategy and collation (ADR-KEY)

Status: Proposed. To be decided by the P0 benchmark spike (owner, 2026-12-02, V6; AC-P0-10). Internal draft.

## Options
1. EF Core's SQL Server sequential GUID generator as the key.
2. Clustered `bigint` identity key with a non-clustered Guid public id.

Guid v7 as a clustered key is not assumed: SQL Server orders GUIDs differently, so this must be verified.

## Decision criteria (to be completed by the spike)
Insert throughput, index fragmentation, page splits, join and lookup cost at the target volume, and API id exposure. One strategy is used everywhere (D-14).

## Already decided
Database collation is `Latin1_General_100_CI_AS_SC` (the model and test harness set it). The spike confirms it.

## Decision
Pending spike results (IT-DB-07).
