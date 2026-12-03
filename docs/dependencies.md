# Dependency register

Internal draft. Every package must be OSI-approved or cleared with the owner. Licences below are from general knowledge and must be verified on first restore before sign-off of AC-P0-08.

| Package | Used in | Licence (to verify) | Purpose |
|---|---|---|---|
| Microsoft.CodeAnalysis.BannedApiAnalyzers | all projects | MIT | Bans direct system-clock calls (D-21) |
| Microsoft.NET.Test.Sdk | tests | MIT | Test host |
| xunit, xunit.runner.visualstudio | tests | Apache-2.0 | Test framework |
| Shouldly | tests | BSD-3-Clause | Assertions |
| Microsoft.Data.SqlClient | Integration.Tests | MIT | LocalDB connectivity |
| Microsoft.EntityFrameworkCore.SqlServer | Infrastructure | MIT | EF Core data access (SQL Server) |
| Respawn | Integration.Tests | Apache-2.0 | Reset data between integration tests |
| Yarp.ReverseProxy | Spikes.ScaleOut | MIT | Local load balancer for the scale-out spike only |
| MudBlazor | Web | MIT | UI component library (ADR-0003) |
| Deque.AxeCore.Playwright | E2E.Tests | MPL-2.0 (axe-core) | Automated accessibility scan (NF-A11Y-01) |
| bunit | Component.Tests | MIT | Blazor component tests |
| AngleSharp (transitive, pinned to 1.5.0) | Component.Tests | MIT | Pinned to clear NU1902 (GHSA-pgww-w46g-26qg) from the version bunit 1.40.0 pulls in |
| Microsoft.AspNetCore.Mvc.Testing | Integration.Tests | MIT | In-memory host for API and security tests |
| Microsoft.Playwright.Xunit | E2E.Tests | Apache-2.0 | Browser end-to-end tests. Downloads Chromium, Firefox and WebKit builds at install time (browser licences to be recorded) |
| System.Security.Cryptography.Pkcs (transitive, pinned to 10.0.13, the first patched 10.x release per the advisories) | Integration.Tests | MIT | Pinned to clear NU1902/NU1903 advisories from the version SqlClient 6.0.2 pulls in |
