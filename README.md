# Data Dictionary

Internal draft. See CLAUDE.md, plan.md and testing.md.

## Prerequisites
- .NET SDK 10 (`dotnet --list-sdks` shows 10.0.x)
- SQL Server LocalDB (`sqllocaldb info` shows `MSSQLLocalDB`) — ADR-0002

## Build, test, run
```
dotnet build
dotnet test
dotnet run --project src/DataDictionary.Web
```
Health check: https://localhost:7100/health
