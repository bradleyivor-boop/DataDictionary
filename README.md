# Data Dictionary

Internal draft. See CLAUDE.md, plan.md and testing.md.

## Prerequisites
- .NET SDK 10 (`dotnet --list-sdks` shows 10.0.x)
- SQL Server LocalDB (`sqllocaldb info` shows `MSSQLLocalDB`) — ADR-0002

## Build, test, run
```
dotnet build
dotnet run --project src/DataDictionary.Web
```
Health check: https://localhost:7100/health

Tests (run one project at a time; running the whole solution with `dotnet test` also runs the browser tests, which need a running app):
```
dotnet test tests/DataDictionary.Architecture.Tests
dotnet test tests/DataDictionary.Domain.Tests
dotnet test tests/DataDictionary.Application.Tests
dotnet test tests/DataDictionary.Component.Tests
dotnet test tests/DataDictionary.Integration.Tests     # needs LocalDB
```

Browser tests (first time on a machine, install the browser once):
```
pwsh tests/DataDictionary.E2E.Tests/bin/Debug/net10.0/playwright.ps1 install chromium
pwsh tests/run-e2e.ps1           # starts the app, runs the tests, stops the app
pwsh tests/run-scaleout.ps1      # two instances behind a proxy (scale-out spike)
```

Local sign-in: in Development the app offers synthetic dev users at `/dev-login` (no passwords). This exists only in Debug builds.
