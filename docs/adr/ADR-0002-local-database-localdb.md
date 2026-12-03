# ADR-0002 — SQL Server LocalDB for local development and integration tests

Status: Accepted (owner, chat, 2026-12-03). Internal draft.

## Context
CLAUDE.md section 2 left the P0 tooling question open: Docker was not available on the build machine, and Docker Desktop licensing at company scale is unconfirmed.

## Decision
- Local development and the integration test harness use SQL Server LocalDB (`(localdb)\MSSQLLocalDB`), not Testcontainers.
- CI may still use an ephemeral SQL Server container or service where an approved container runtime exists; that is a separate decision.

## Consequences
- Integration tests run on Windows only until CI is decided.
- Data reset between tests (Respawn) and migrations are applied by the harness in P0 (AC-P0-05).
- Testcontainers is not a dependency for now.
- LocalDB must be installed (ships with Visual Studio or SQL Server Express LocalDB). Check with `sqllocaldb info`.
- Collation `Latin1_General_100_CI_AS_SC` must be set on the test database when it is created.
