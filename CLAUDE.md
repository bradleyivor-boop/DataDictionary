# CLAUDE.md — Data Dictionary (new build)

Internal draft. This is the standing, **self-contained** brief for building the Data Dictionary application from scratch, with no DevExpress dependency. Everything needed to build it is in this file and its two companions. **No existing source code is needed or to be read, copied, referenced or extended.** A previous implementation exists; what was learned from it is captured in sections 1, 4, 5 and 8 as context only.

Companion files:

- [plan.md](plan.md) — build strategy, architecture, full data model, rules to build against, phases and sign-off gates.
- [testing.md](testing.md) — test strategy, per-phase acceptance criteria, end-to-end tests.
- [requirements-review.md](requirements-review.md) — the best-practice review whose recommendations (F-nn, V1–V8) are applied in v2 of these files; read it for the reasoning only, it is not needed to build.

Precedence: the owner's instruction in chat, then this file, then plan.md, then testing.md. When a decision changes, update the files in the same change.

## 1. What the application does

A metadata-governance tool ("data dictionary"). Users:

1. Catalogue **business objects** (entities), organised by **data domain** with named **owners and stewards**, and their **fields** (dictionary items): business and technical names, optional link to a **glossary term**, definition, data type from a **type catalogue**, length/precision, constraints, validation guidance, reference list, external-identifier info, cardinality, critical-data-element flag.
2. Classify each field for **privacy and security**: classification level (from the organisation's scheme), protection treatment (masking, tokenisation, encryption), PII flag and category, special-category flag, retention schedule.
3. Manage change through **revisions**: the approved revision stays current and read-only while a new Draft revision is prepared, proposed and approved by a different person (four-eyes); records can then be deprecated and retired; stewards periodically attest reviews.
4. Record **lineage**: inbound/outbound mappings between physical sources (identified by environment, system, database, schema, object, attribute) and dictionary fields, with several ordered sources, transformation and combine rules, field-to-field lineage and impact analysis.
5. Maintain **reference lists** and their values (including platform-specific and hierarchical values).
6. Attach **notes** and **business rules** to fields; notes to mappings.
7. **Import** dictionary and database metadata from CSV or Excel (dry run, upsert, per-row error report) and **export** it safely.
8. See a full **audit history** of every change.

The dictionary stores metadata only. It must never store the actual personal data that fields describe (a field flagged PII holds a description of the field, never a value).

## 2. Technology decisions (confirmed by the owner)

| Concern | Decision | Notes |
|---|---|---|
| Runtime | .NET 10 LTS, C# | Key strategy decided by a P0 spike (ADR-KEY): EF Core sequential GUIDs, or `bigint` identity plus public Guid. Guid v7 as a clustered key is not assumed (SQL Server orders GUIDs differently; verify) |
| Web | ASP.NET Core, Blazor (Server interactivity) with MudBlazor (MIT) | No DevExpress, Telerik or other commercial UI kits |
| API | ASP.NET Core minimal APIs + OpenAPI | Same application services used by UI and API |
| Data | EF Core + SQL Server | Code-first migrations; no lazy loading; collation `Latin1_General_100_CI_AS_SC` |
| Validation | FluentValidation + domain methods + DB constraints | One rule, enforced in three layers (plan.md section 5) |
| Auth | Microsoft Entra ID (OIDC); roles are Entra app roles/groups; ASP.NET Core authorization policies | No passwords and no in-app role assignment. Local dev uses a dev-only test identity provider compiled out of Release. Integrations use client credentials |
| Import/export | CsvHelper (CSV); an MIT-licensed Open XML library for `.xlsx` | Licence cleared and recorded before use |
| Tests | xUnit, Shouldly, Testcontainers (SQL Server), Respawn, bUnit, Playwright for .NET | See testing.md |
| Config / secrets | `appsettings` for non-secrets; user-secrets locally, Key Vault when deployed | No secrets in the repo |

Licence rule: every dependency must be OSI-approved or cleared with the owner; record each in `docs/dependencies.md`.

**Tooling status (open):** the current build machine has .NET SDK 9 only and no Docker. .NET 10 and Docker (or an agreed alternative such as SQL Server LocalDB for local integration tests) must be available before phase 0 can complete. The owner has not yet chosen how to resolve this; do not scaffold until they do.

## 3. Solution structure (new repository content only)

```
src/
  DataDictionary.Domain/          entities, enums, domain rules, no dependencies
  DataDictionary.Application/     use cases, validators, import pipeline, DTOs, interfaces
  DataDictionary.Infrastructure/  EF Core, migrations, audit interceptor, identity glue, clock
  DataDictionary.Web/             Blazor UI + minimal API + composition root
tests/
  DataDictionary.Architecture.Tests/  layering, static state, secrets, banned APIs, key strategy (added 2026-12-03)
  DataDictionary.Domain.Tests/
  DataDictionary.Application.Tests/
  DataDictionary.Integration.Tests/   Testcontainers SQL Server
  DataDictionary.Component.Tests/     bUnit
  DataDictionary.E2E.Tests/           Playwright
docs/                                 dependencies.md, adr/, asvs.md, threat-model.md, privacy-screening.md
infra/                                IaC (Bicep or Terraform), pipelines
```

Dependency direction: Web → Application → Domain; Infrastructure → Application, Domain. Domain references nothing. Build as an independent solution; it must compile and run with no reference to any other codebase.

## 4. Pitfalls to design against (lessons from the previous implementation)

The previous implementation (a DevExpress XAF application) was reviewed. These are the faults found there. They are written here as requirements-in-reverse so this file stands alone. Each has an ID used for traceability and a regression test in testing.md.

| ID | Pitfall observed previously | Requirement in the new build | Test |
|---|---|---|---|
| D-01 | Import results kept in a `static` field never reset, so counts/errors leaked between runs and users | Each import has its own run object; no static mutable state anywhere (architecture test) | IT-IMP-03, AT-ARCH-01 |
| D-02 | The "upsert" option was permanently off; re-importing duplicated data and then failed the uniqueness rule | Real upsert keyed on (Object, FieldName); mode chosen per run and shown in the report | UT-IMP-05, IT-IMP-01, E2E-04 |
| D-03 | Import silently ignored columns (reference table, status, sub-object) and did not check the object-name column was present | Every recognised column is applied or produces an explicit row warning/error; required columns validated before any row | UT-IMP-02, IT-IMP-02 |
| D-04 | Import stopped at the first error, hiding the rest; malformed or missing data was silently ignored | Validate the whole file, collect all errors; apply nothing if any error (unless "skip invalid rows" chosen); malformed rows are errors | UT-IMP-03, E2E-05 |
| D-05 | A dry run could still write data; its message printed a type name instead of errors | Dry run runs in a transaction that is always rolled back; report identical to a real run | IT-IMP-04, E2E-05 |
| D-06 | Database import: always treated rows as new, crashed reading the first error when there were none, showed success despite errors, dropped the description | Same pipeline as dictionary import, upsert, truthful outcome, description stored | IT-IMP-05, E2E-06 |
| D-07 | Uniqueness of a source column ignored the platform (and, by design, schema and environment), so the same table/column collided | Unique on the full physical identity: platform, environment, system, database, schema, object, attribute | IT-DB-02 |
| D-08 | Retention inherited from the object was read before the object was set, so it never worked | Explicit rule R-ITEM-12 | UT-ITEM-12 |
| D-09 | Several validation rules existed only as stubs that always passed (scale vs precision, min vs max occurrences, PII category) | Real rules R-ITEM-05..11 in domain, validators and DB constraints | UT-ITEM-05..11, IT-DB-03 |
| D-10 | Two competing "status" concepts; an "editable" flag that nothing enforced; editing replaced the live definition | One lifecycle with revisions: the approved revision is never edited in place; editability and approval enforced | UT-LIFE-01..08, UT-REV-01..06, E2E-03 |
| D-11 | Flattening nested objects had no cycle protection, mutated shared objects and had no-op code | Cycles rejected on save; canonical view is an immutable projection with a depth limit | UT-COMP-01..04 |
| D-12 | Reference value list: crash on missing key, misspelt flag name, setter silently cleared other fields | `IsGeneric`; null-safe projections; no side-effect setters | UT-REF-01..04 |
| D-13 | Computed display text could throw when relations were null | Null-safe display helpers | UT-DISP-01 |
| D-14 | Mixed key types; requirement logic duplicated in two places | One key strategy everywhere (ADR-KEY); requirement alignment in a single domain method | UT-ITEM-03, AT-ARCH-02, AT-ARCH-09 |
| D-15 | Seed created `Admin` and `User` accounts with empty passwords | No local accounts; Entra ID only; dev identity excluded from Release | IT-SEC-04, AT-ARCH-03 |
| D-16 | Any authenticated principal was auto-created as a user | Access comes only from Entra app roles; a principal with no role gets nothing and no row is created | IT-SEC-03, E2E-08 |
| D-17 | A signing key committed in configuration; any host header allowed | No secrets in repo (scan in CI); explicit allowed hosts; no app-issued tokens | AT-ARCH-04, IT-SEC-05 |
| D-18 | No business roles defined; effective permissions unclear | Reader, Steward, Approver, Admin (platform only, cannot approve), Integration, with a tested permission matrix; deny by default | IT-SEC-01..02, E2E-08 |
| D-19 | Unused modules, stale layout files and template comments | Add nothing without a requirement; no dead files or commented-out code | AT-ARCH-05 |
| D-20 | No automated tests | Test pyramid with phase gates and coverage thresholds | testing.md |
| D-21 | Local `DateTime.Now` used for timestamps | UTC via injected `IClock`; direct system-clock calls banned by analyzer | AT-ARCH-06, UT-CLK-01 |
| D-22 | Note author taken from static security context inside the constructor | Author/time set by the service from the authenticated user and `IClock`; immutable | UT-NOTE-01, IT-NOTE-01 |

## 5. Context: behaviour carried over from the previous application

These behaviours are known to be wanted. They are fully specified as numbered rules in plan.md section 5; this summary exists so the intent is clear without any other source.

- **Field catalogue (~45 attributes per field)** grouped as: placement, naming (technical, business label, canonical/semantic name, description), data type and size, defaults and derivation, requirement/nullability/uniqueness/key, validation guidance (regex, min/max, example), reference list, documentation (help text, business purpose, data dependency), external identifier, cardinality (min/max occurrences), privacy (sensitivity General/Public/Private/Masked, PII flag, PII category, masking rule, retention policy and days), governance (status, version, effective-from, last-reviewed-on).
- **Requirement behaviour**: Mandatory ⇒ not nullable, min occurrences ≥ 1; Optional ⇒ min 0; Suppressed ⇒ nullable and not used (full matrix in plan.md R-ITEM-03).
- **Conditional UI**: numeric settings (precision, scale, min, max, unit) show only for numeric types; length only for text types; PII fields only when PII is ticked; masking rule only when PII or Masked; external-id-unique only when external identifier is ticked.
- **Objects** have a type (MasterData, Transactional, Canonical), a data domain, owners/stewards/custodians/stakeholders as identities, system of record, golden-record platform, retention schedule, business definition. (The earlier application held owners as free text; the new one does not.) Objects can **contain other objects** (with role name and min/max occurrences); the "canonical list" shows an object's fields plus those of its contained objects.
- **Sources** are databases or APIs on a platform (environment, system, database, schema, table/API resource, attribute, data type, size, decimals; API adds URL, method and schema). **Mappings** link a field to one or more sources with direction Inbound/Outbound (the earlier application's From/To) and a transformation rule (default text "Straight data mapping, no transformation required").
- **Reference lists** hold keyed values; some values are generic (canonical), others platform-specific, with a parent/child relationship.
- **Notes** on fields and mappings are timestamped with the author; **business rules** (type, description, detail) attach to fields.
- **Audit trail** of changes was shown on the record; the new build audits every entity with an integrity chain.
- **CSV import** accepted many header spellings (aliases, section 6), flexible booleans, requirement short forms, "unbounded" max occurrences, legacy cardinality text such as "0..1" and "1..n", dry run, batch size, delimiter/header options, optionally a target object.

## 6. CSV import: canonical columns and accepted header aliases

Header matching is case-insensitive after trimming. The first name is canonical (and the export name); the others are accepted aliases. Columns marked **R** are required.

**Dictionary import**

| Canonical column | Accepted aliases | Notes |
|---|---|---|
| Object Name **R*** | ObjectName, Entity, Object | *Not required if a target object is chosen on the import screen |
| Sub-Object Name | SubObject Name, SubObjectName, Sub Object, SubObject | Validated, not stored (plan R-IMP-11) |
| Reference Table | ReferenceTable, Reference List, Lookup, Domain | Resolved by list name |
| Field Name (Technical) **R** | FieldName, API Name, Technical Name, Column Name | |
| Field Label **R** | FieldLabel, Label, Display Name | |
| Canonical Name (Semantic) | CanonicalName, Semantic Name | |
| Object Tab or Section within forms | ObjectTabOrSection, Tab/Section, Section | |
| Field Description | FieldDescription, Description | |
| Business Purpose | BusinessPurpose, Purpose | |
| Application Help Description | ApplicationHelpDescription, Help, Help Text | |
| Data Dependency | DataDependency, Dependency | |
| Application Field Type **R** | ApplicationFieldType, Type, Data Type | Resolved against the data type catalogue (optionally within a chosen platform); unknown ⇒ error, or stored as unmapped with a warning if the import option allows |
| ISO Definition Field Type | IsoDefinitionFieldType, ISO Type | |
| Field Length | FieldLength, Length, Max Length | integer |
| Precision (Total Digits) | Precision, Total Digits | integer |
| Decimal Points | Decimal Points (Scale), DecimalSpaces, Scale | integer |
| Default Value | DefaultValue | |
| Default Formatting | DefaultFormatting, Format | |
| Calculation or Formula | CalculationOrFormula, Formula | |
| Unit of Measure | UnitOfMeasure, UOM | |
| Mandatory (M), Optional (O), Suppressed (S) | Requirement, Mandatory, Required | values Mandatory/Optional/Suppressed or M/O/S |
| Nullable | IsNullable | boolean |
| Unique | IsUnique | boolean |
| Key Attribute | IsKey, Key | boolean |
| Validation Pattern (Regex) | Pattern, Regex | |
| Min Value | MinValue | |
| Max Value | MaxValue | |
| Example Value | ExampleValue, Example | |
| Cardinality | Cardinality (Legacy) | text like "0..1", "1..n" |
| Min Occurs | MinOccurs | integer |
| Max Occurs | MaxOccurs, Max Occurs (null = unbounded) | integer or n/many/unbounded/* |
| External Identifier | ExternalIdentifier | boolean |
| External Id Unique | ExternalIdUnique | boolean |
| Classification | Confidentiality / Sensitivity, ConfidentialitySensitivity, Sensitivity | Active classification level name. Earlier values General/Public/Private/Masked are accepted only via the documented mapping (plan R-IMP-26) with a warning |
| Protection Treatment | ProtectionTreatment | None, Masked, Tokenised, Encrypted, Hashed |
| Special Category | SpecialCategory | None, Health, Biometric, Genetic, RacialOrEthnicOrigin, PoliticalOpinion, ReligiousOrPhilosophicalBelief, TradeUnionMembership, SexLifeOrOrientation, CriminalOffence; anything other than None needs a Privacy approval reference before approval |
| Special Category Approval Ref | SpecialCategoryApprovalRef | |
| Critical Data Element | IsCriticalDataElement, CDE | boolean |
| Glossary Term | GlossaryTerm, Business Term | Resolved by name; unknown ⇒ error |
| Contains PII | ContainsPII | boolean |
| PII Category | PIICategory | None, Name, Email, Phone, Address, NationalIdentifier (also NI, NationalId), Financial, Other. Earlier values Health and Credentials: Health ⇒ Special Category Health with a warning; Credentials ⇒ Other with a warning |
| Masking Rule / Strategy | MaskingRule, Masking | |
| Retention Policy | RetentionPolicy, Retention Schedule | Resolved to a retention schedule by name; unknown ⇒ error (schedules are never created by import) |
| Retention Period (Days) | RetentionPeriodDays | integer; validated against the schedule, mismatch is a warning |
| Status | DictionaryItemStatus | Draft only; import writes Draft revisions and never approves (plan R-IMP-09) |
| Review Frequency (Months) | ReviewFrequencyMonths | integer 1..60 |
| Pattern Dialect | PatternDialect | Ecma, DotNet, Sql, Other |
| Version | Version Label, VersionLabel | free-text label; the system revision number is separate |
| Effective From | EffectiveFrom | ISO date |
| Last Reviewed On | LastReviewedOn | ISO date |

Boolean values accepted: y/yes/true/1 and n/no/false/0 (case-insensitive); blank means "not supplied" (in Upsert mode blank leaves the value unchanged; `[clear]` sets it to null). Two columns that resolve to the same field are an error; the aliases `Type`, `Key`, `Description`, `Object` and `Required` are ambiguous and produce a warning when used. When the matched header is `Required`, Yes/No map to Mandatory/Optional. A leading apostrophe before `=`, `+`, `-`, `@`, tab or CR is removed on import (reverses export protection). `.xlsx` files use the same headers; cells with formulas are rejected.

**Database / API metadata import** (a platform is chosen on the import screen)

| Canonical column | Accepted aliases |
|---|---|
| Table Name **R** | Table, Object |
| Environment | Env | Production, PreProduction, UAT, Test, Development; default from the import screen |
| System / Server | Server, System, Instance | optional |
| Database | Database Name, Catalog | optional; default from the import screen |
| Schema | Schema Name | optional; default from the import screen |
| HTTP Method | Method | API sources only |
| Attribute **R** | Field, Column |
| Description | Details, Definition |
| Field Size | Size |
| Decimal Points | Points |
| Data Type | Type |

These tables are the test fixture for AC-P6-01 and must be implemented exactly.

## 7. Rules for the build (summary; detail in plan.md)

1. **Rules live in the Domain layer** and are exposed as methods and validators. The UI contains no business logic; it reflects rule results (show/hide, enable/disable come from the same rule helpers).
2. **No static mutable state.** No service locator. Dependencies are injected.
3. **Time and identity are injected** (`IClock`, `ICurrentUser`); domain/application code never reads the system clock or the HTTP context.
4. **Soft delete** with `IsDeleted`; hard delete only via an Admin purge job, audited.
5. **Optimistic concurrency** (`RowVersion`, exposed as `ETag`/`If-Match` in the API) on every editable entity; conflicts show a clear message and never overwrite silently. **Approved content is never edited in place**: changes go on a new Draft revision and consumers read the current Approved revision.
6. **Every write is audited** (who, when, entity, key, field-level old/new) by one EF interceptor.
7. **Import is a pipeline**: parse → validate → plan → apply, with a persisted `ImportRun` and per-row results.
8. **Deny by default**: every page and endpoint declares a policy; a test enumerates routes and fails on any without one. Roles come from Entra only.
9. **Accessibility**: WCAG 2.2 AA; the same generic grid/form patterns for all entities.
10. **Small, reviewed steps**: each phase ends with a demo and written sign-off by the owner (testing.md section 9). Do not start the next phase before sign-off.

## 8. Migration context (only if the owner confirms migration, plan.md P8)

This context is for the one-off migration tool; the new application does not depend on it.

- The previous database was SQL Server with DevExpress XPO naming: tables named after classes, int `Oid` primary keys, soft-deleted rows marked by non-null `GCRecord`, an `OptimisticLockField` column. Exclude `GCRecord IS NOT NULL` rows.
- Table/column names of interest: field table `ItemsV1` (reference list column `ReferenceTableRef`, status column `StatusObject`); containment table `SubObjectV2` (columns for parent object, selected object, object definition/role, min and max occurs); `DictionaryObject`, `DictionaryStatus`, `Mapping`, `MappingNote`, `ItemNote`, `ItemRule` (Guid key), `ReferenceList`, `ListItem` (flag column spelled `GerenicItem`, self-reference for parent), `Platform`, `DataSource` (single table with a `Type` column "Database"/"API"; `PlatformObject` = table/API name, `Attribute` = column/field), `PermissionPolicyUserLoginInfo`. Confirm against the actual database before writing scripts.
- Value mapping: legacy status table names → new revision state/lifecycle (owner to supply the mapping; approved → Approved revision 1, others Draft revision 1, unmapped → Draft with a warning); legacy sensitivity General/Public/Private/Masked → classification and protection treatment via the owner-approved mapping (plan R-IMP-26); free-text owners → External ownership entries listed for clean-up; free-text field types → type catalogue or unmapped; free-text retention → schedule (unmatched listed for Privacy); legacy free-text cardinality → min/max occurrences; `GerenicItem` → `IsGeneric`; legacy sub-object rows → compositions; legacy mapping direction From/To → Inbound/Outbound; legacy data-source rows → sources with environment defaulted by the owner.
- Users and passwords are not migrated. Audit history is archived, not migrated.

## 9. Working agreements for Claude

- Read plan.md before writing code in any phase; update it (with a dated change note) if the design changes.
- Write the failing test first for any rule listed in plan.md section 5; reference the rule ID in the test name.
- Never weaken a test to make it pass. If a requirement seems wrong, stop and ask the owner.
- Do not read from, copy from, or depend on the previous implementation's code. If something is missing from these files, ask the owner rather than looking it up there.
- Do not commit secrets, real client data or real personal data. Test data is synthetic.
- Confirm with the owner before pushing, publishing, downloading or installing tooling, deleting data or changing permissions in any shared environment.
- Report results faithfully: if a test fails or a step is skipped, say so with the output.
- Keep commands reproducible: `dotnet build`, `dotnet test`, `dotnet ef`, `pwsh tests/run-e2e.ps1` (created in phase 0).
- Incidents involving a data leak, security incident or harmful output must be reported to the ESC Portal immediately.

## 10. Decisions (confirmed by the owner on 2026-12-02)

Record each as an ADR in P0 (AC-P0-01).

| # | Decision | Confirmed |
|---|---|---|
| Q1 | UI stack | Blazor + MudBlazor |
| Q2 | Identity | Microsoft Entra ID; first Admins supplied by the owner |
| Q3 | Hosting | Container-ready; Azure App Service |
| Q4 | CSV `SubObjectName` | Validated against the object's compositions; reported as a warning that it is not stored |
| Q5 | Data migration | Migrate objects, fields, mappings, lists, notes; archive audit history |
| Q6 | Approver segregation | The editor of a record may not approve it (four-eyes) |
| Q7 | Data in the dictionary | Synthetic data only until Privacy/Legal confirm otherwise |

**Requirements-review decisions (applied 2026-12-02 on the owner's instruction to make the recommended changes):**

| # | Decision | Applied |
|---|---|---|
| V1 | Revisions (approved revision stays current while a new one is drafted) | Yes |
| V2 | Glossary | `GlossaryTermId` link and a lightweight term table now; full glossary lifecycle in backlog |
| V3 | Classification scheme and PII/special-category lists | Use NTT DATA's scheme as supplied by Security/Privacy; placeholder seed until then; must be replaced before real data |
| V4 | Roles from Entra, Admin cannot approve, domain scoping | Yes; domain scoping configurable, default off |
| V5 | Retention schedules | Table built; contents supplied by Privacy/Legal |
| V6 | Key strategy | Decided by P0 benchmark spike (ADR-KEY) |
| V7 | Excel import | Yes, P6 |
| V8 | Availability, RPO/RTO, residency, users | Proposed defaults in plan R-NFR-08; owner to confirm; region to be stated |

Still open: tooling for P0 (section 2), and the external inputs above (classification scheme, special-category approval route, retention schedules, audit retention periods, data residency).
