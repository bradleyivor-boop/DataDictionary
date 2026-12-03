# ADR-0019 — Scale-out with sticky sessions and shared keys; strict CSP

Status: Accepted (owner, chat, 2026-12-03), on the evidence of the P0 scale-out and CSP spike (AC-P0-12, NF-SCL-01, IT-SEC-08). Open item: the production shared Data Protection key store is not yet chosen (decision 2 below). Internal draft.

## Spike
- Two web instances (A, B) behind a local reverse proxy (YARP) with round-robin for new clients, cookie session affinity and active health checks. Both instances share ASP.NET Core Data Protection keys through a file directory.
- Playwright run `pwsh tests/run-scaleout.ps1`: four signed-in users (Reader, Steward, Approver, Admin) each search the grid for a different term, idle 15 seconds, and use the same circuit again; then the instance serving a recorded session is stopped and the session is reloaded.
- Strict CSP set on every response (`SecurityHeaders`), checked by integration test IT-SEC-08 and a browser test that fails on any CSP or console error.

## Results (one run, 2026-12-03)
| Check | Result |
|---|---|
| New users spread across instances | Yes (A, B, A, B in the run) |
| Each user stays on one instance across page loads, reloads and API calls | Yes |
| No cross-user leakage: each user's search box, rows and `/whoami` identity were their own | Yes |
| Circuit stable over 15 s idle and reuse (no reconnect dialog) | Yes |
| After one instance is stopped, a reload reaches the survivor, still signed in and interactive | Yes |
| Blazor Server and MudBlazor under `script-src 'self'` (no inline script, no eval) | No violations; grid, sort, search and paging work |
| `unsafe-eval` in the CSP | Not present |

## What the results do not show
- One run, on one machine, with 4 users; no soak test and no load at scale-out.
- The load balancer is a local stand-in (YARP). Azure App Service ARR affinity or Azure Front Door and Azure SignalR Service are not exercised.
- A negative control (instances without shared keys) was not run; the shared-key requirement comes from ASP.NET Core documentation.
- A circuit on a stopped instance is lost: the user loses unsaved page state and reloads. The test shows recovery by reload, not a seamless failover.
- The dev identity cookie was tested, not Entra sign-in (P2). Entra will add its own cookie and token handling that must be rechecked behind the balancer.
- Safari and Firefox were not run; only Chromium.

## Decision
1. Run two or more instances with sticky sessions (cookie affinity) so a Blazor Server circuit stays on one instance. Azure SignalR Service is the fallback if affinity proves unreliable in Azure.
2. All instances share Data Protection keys. The local spike used a file directory. Production needs a shared, protected store (for example Azure Blob Storage with Key Vault wrapping, or the database); the choice is open and needs the owner and Security.
3. Keep the strict CSP (`script-src 'self'`, no eval). `style-src` must keep `'unsafe-inline'` because MudBlazor sets style attributes at runtime; record that as an accepted weakening in `docs/asvs.md`.
4. Users must expect to reload after an instance is lost; unsaved edits are lost. Long forms should warn or autosave (to review in P1).

## Cleanup
The `X-Instance-Id` header (configured by `Instance:Id`), `spikes/DataDictionary.Spikes.ScaleOut`, `tests/run-scaleout.ps1` and `ScaleOutTests` are spike tooling. Keep the security headers and the Data Protection key setting.

**Note (2026-12-03):** the spike code for this decision (sample grid page, synthetic data source, scale-out proxy and tests) was removed at P1 once the decision was accepted. The findings above remain the record; the grid is now exercised on real data by `PerformanceTests` and the browser tests.
