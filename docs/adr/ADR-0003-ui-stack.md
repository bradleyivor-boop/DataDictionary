# ADR-0003 — UI stack: Blazor Server and MudBlazor

Status: Accepted (owner, 2026-12-02, Q1). Internal draft.

## Decision
Blazor with Server interactivity and MudBlazor (MIT). No DevExpress, Telerik or other commercial UI kits. UI and minimal API call the same Application services.

## Consequences
- The 100 000-row server-paged grid and axe accessibility scan are verified in a P0 spike (AC-P0-11); a different grid is the fallback if it fails.
- Blazor Server needs a working CSP and scale-out (SignalR) check (AC-P0-12).
- MudBlazor is added to the dependency register when first used.
