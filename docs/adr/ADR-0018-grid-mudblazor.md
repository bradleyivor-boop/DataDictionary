# ADR-0018 — Data grid: keep MudBlazor `MudDataGrid` with server-side data

Status: Accepted (owner, chat, 2026-12-03), on the evidence of the P0 grid spike (AC-P0-11). Keep MudBlazor. Internal draft.

## Spike
`/spikes/grid` shows 100 000 synthetic rows in `MudDataGrid` (MudBlazor 8.11.0, Blazor Server). Paging, sorting and search run on the server; the page holds 25 to 100 rows. Playwright test `GridSpikeTests` (run with `pwsh tests/run-e2e.ps1`, `E2E_USERS=50`) signs in with the dev identity, runs axe-core and times 10 actions per user (4 sorts, 3 searches, 3 next-page clicks).

## Results (one run, 2026-12-03)
| Check | Target | Result |
|---|---|---|
| Axe, serious or critical violations (NF-A11Y-01) | 0 | 0 |
| Axe, moderate violations | not gated | 2: `landmark-one-main`, `region` (page has no `<main>` landmark; 15 nodes outside landmarks) |
| 50 concurrent users x 10 actions, errors (NF-PERF-01) | < 0.1% | 0 of 500 |
| Action latency p95 (NF-PERF-01) | < 2 s | 431 ms (p50 162 ms, max 668 ms) |
| Initial page load | not gated | median 339 ms, max 822 ms |
| 10 users | | p95 395 ms, 0 errors |

## What the numbers do not show
- The data lives in memory and is queried with LINQ. A real SQL Server query with indexes, joins on revisions and the audit interceptor will be slower; P1 repeats the check on the real schema (AC-P1-02).
- Browsers and server share one machine, so figures include client CPU; this is pessimistic for the client and optimistic for network latency.
- 50 simulated users is the target, not production traffic, and each did only 10 actions. No scale-out or SignalR behaviour was exercised (that is the separate AC-P0-12 spike).
- Axe is an automated scan. The manual keyboard and screen-reader check (NF-A11Y-02) has not been done on this page.
- One run on one machine.

## Decision
Keep MudBlazor and `MudDataGrid` for lists, always with `ServerData` (never loading all rows to the client). Fix the two moderate axe findings when the real layout is built in P1 (add a `<main>` landmark and put page content inside landmarks). Fallback if later volumes or accessibility fail: a different grid or Blazor rendering mode (risk 10).

## Cleanup
`SyntheticItemSource`, `GridSpike.razor` and `GridSpikeTests` are spike code. Remove them (or turn them into the first real list) once this ADR is accepted.

**Note (2026-12-03):** the spike code for this decision (sample grid page, synthetic data source, scale-out proxy and tests) was removed at P1 once the decision was accepted. The findings above remain the record; the grid is now exercised on real data by `PerformanceTests` and the browser tests.
