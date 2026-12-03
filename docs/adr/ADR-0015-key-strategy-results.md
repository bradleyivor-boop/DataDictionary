# ADR-0015 spike results — key strategy (first run)

Internal draft. Synthetic data only. Code: `spikes/DataDictionary.Spikes.KeyStrategy`. Run: LocalDB, Release build, 200 000 parents, 4 children each, inserts in batches of 1 000, one run, warm cache, collation `Latin1_General_100_CI_AS_SC`.

| # | Layout | Insert s | Rows/s | Clustered frag % | Public-id idx frag % | Parent pages (clustered) | Parent pages (other idx) | Child pages (table + FK idx) | 10k lookups ms | Join ms |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Guid clustered, random (Guid.NewGuid) | 3.0 | 67,703 | 99.4 | 0.0 | 4,196 | 1,208 | 16,626 | 1305 | 287 |
| 2 | Guid clustered, SQL sequential (NEWSEQUENTIALID) | 1.6 | 126,040 | 7.0 | 0.0 | 2,897 | 1,208 | 16,626 | 1806 | 323 |
| 3 | Guid clustered, v7 (Guid.CreateVersion7) | 3.2 | 61,596 | 99.4 | 0.0 | 4,211 | 1,208 | 16,626 | 1140 | 418 |
| 4 | bigint identity + public Guid v7 | 3.0 | 66,151 | 3.9 | 99.8 | 3,115 | 2,073 | 15,156 | 1242 | 266 |
| 5 | bigint identity + public Guid random | 3.3 | 60,593 | 3.7 | 99.9 | 3,115 | 2,050 | 15,156 | 1224 | 196 |

"Parent pages (other idx)" includes the Code index in all layouts and the public-id unique index in 4 and 5.

## What the numbers support
- **Guid v7 behaves like a random Guid in SQL Server** (99.4% fragmented, same size as random). SQL Server orders `uniqueidentifier` by its last bytes first, so a time-ordered prefix does not help. This confirms the plan's caution (F-09): v7 must not be the clustered key, and also does not help a public-id index (layout 4).
- **Sequential Guid in SQL Server order** (layout 2) inserts about twice as fast as the others, stays at 7% fragmentation, and has the smallest parent footprint (2,897 clustered pages against 4,196 for random).
- **bigint clustered** keeps the parent table compact (3,115 pages) and child tables about 9% smaller (15,156 against 16,626 pages), but the extra public-id index costs 2,050 to 2,073 pages and fragments to about 99.8% whatever Guid it holds.
- Total parent pages: layout 2 about 4,105; layouts 4 and 5 about 5,190; layout 1 about 5,400.

## What they do not support
- Lookup and join times are single warm-cache runs and vary too much to rank (for example layout 2 has the best insert but the slowest lookups). Do not decide on them.
- The "leaf page allocations" column was 2 or 3 for every layout, so that counter is not measuring page splits here. Ignored.
- Layout 2 uses the server's `NEWSEQUENTIALID()` as a stand-in for EF Core's client-side sequential Guid generator. The final run should use EF Core's generator itself, including two app instances inserting at once.

## Interim lean (not a decision)
A single Guid key generated in SQL Server order (layout 2, EF Core's sequential generator) is simplest and best on inserts and size. It needs the owner to accept that ids are guessable, so authorisation must never depend on id secrecy (ASVS). bigint plus public Guid is defensible if smaller child tables matter more than the extra index.

## To close ADR-0015
1. Repeat with 3 runs and a larger scale (for example 1 000 000), and use EF Core's generator.
2. Add a two-instance concurrent insert case.
3. Owner chooses; ADR-0015 moves from Proposed to Accepted; IT-DB-07 is written to match.
