# ADR-0015 — Key strategy and collation (ADR-KEY)

Status: Accepted (owner, chat, 2026-12-03), on the evidence of the P0 spike (V6, AC-P0-10). Internal draft.

## Decision
Every entity uses a single `Guid` primary key, generated in SQL Server's sort order by EF Core's SQL Server sequential Guid generator, and used as the clustered key. There is no second public identifier. The same key is used in the database, the API and the UI (D-14).

Database collation is `Latin1_General_100_CI_AS_SC`.

## Evidence
`ADR-0015-key-strategy-results.md`: sequential Guid inserted about twice as fast as the other layouts, stayed at 7% fragmentation and had the smallest parent footprint. Guid v7 behaved like a random Guid (99.4% fragmented) because SQL Server orders `uniqueidentifier` by its last bytes first.

## Rules that follow
- Guid v7 and `Guid.NewGuid()` are not used for clustered keys. A test fails if an entity key is configured without the sequential generator (to be added with the first entity in P1).
- Ids are guessable. Authorisation must never rely on an id being secret (ASVS); every read and write is checked against the caller's role and, when enabled, domain scope.
- Keys may be exposed in API paths and ETags; they are not treated as sensitive.

## Consequences
- Child tables are about 9% larger than with a bigint key (16 bytes against 8 per foreign key and index entry). Accepted.
- Bulk and import paths let EF generate keys; they must not supply random Guids.

## Follow-up (does not reopen the decision unless it contradicts the spike)
- Confirm in P1 with EF Core's own generator, not the server stand-in used in the spike, and with two app instances inserting at the same time (IT-DB-07).
- If that run shows materially worse fragmentation than the spike, raise it with the owner before building on the key.
