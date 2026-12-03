# plan.md — Data Dictionary build plan

Internal draft for the owner's review. Read [CLAUDE.md](CLAUDE.md) first (scope, stack, working agreements, pitfall register D-xx). Acceptance criteria and tests are in [testing.md](testing.md); IDs below (R-xx rules, AC-Px phase criteria, E2E-xx) are the traceability keys between the three files. The reasoning behind the v2 changes is in [requirements-review.md](requirements-review.md) (findings F-01 to F-34); where a finding is applied, the ID is cited as "(F-nn)".

Decisions Q1–Q7 are confirmed (CLAUDE.md section 10). Review decisions V1–V8 are applied as recommended (CLAUDE.md section 10); the P0 tooling question is still open (CLAUDE.md section 2).

---

## 1. Strategy

- **Clean-sheet build**, not a port. Behaviour worth keeping is specified here as rules; known pitfalls are designed out (CLAUDE.md section 4).
- **Vertical slices**: each phase delivers working, demonstrable, tested software through UI, API and database.
- **Rules first**: domain rules are written as tests before code (R-xx IDs appear in test names).
- **Gate per phase**: demo + automated evidence + written sign-off by the owner (testing.md section 9). No next phase before sign-off.
- **Shift left on security, privacy and accessibility**: threat model, privacy screening and spikes happen in P0; ASVS and accessibility checks run every phase, not only at the end (F-10, F-28).
- **The new build is independent of any earlier application.** The earlier application is left untouched until cut-over (P8) only as a rollback; it is not a build input.
- **Synthetic data only** in all environments until Q7 is lifted by Privacy/Legal.

### Phase overview

| Phase | Name | Outcome the owner can see | Size |
|---|---|---|---|
| P0 | Foundations and de-risking | Wired app; CI/CD and IaC; threat model and privacy screening done; spikes (keys, grid at scale, scale-out) decided as ADRs | M |
| P1 | Catalogues and core dictionary | Platforms, domains, data types, classification, retention schedules, glossary terms, objects and items with revisions and all field rules; data profiling of existing data | L (may be split P1a catalogues / P1b dictionary at the owner's request) |
| P2 | Security and audit | Entra login with app roles, permission matrix, domain scoping, audit with integrity chain | M |
| P3 | Lifecycle workflow | Revisions: Draft → Proposed → Approved, four-eyes, supersede, deprecate/retire, review attestation | M |
| P4 | Structure and reference data | Object composition, reference lists and values, notes, item rules, ownership; trial migration | M |
| P5 | Sources and lineage | Sources with full physical identity, multi-source mappings, lineage and impact analysis | M |
| P6 | Import and export | CSV and Excel import (dry run, upsert, report), export, API hardening | L |
| P7 | Search and reporting | Global search, PII/special-category, CDE, coverage, review-due reports | S |
| P8 | Migration, hardening, UAT, cut-over | Existing data migrated, security/performance/accessibility sign-off, go-live | M |

Sizes are relative; no calendar dates are committed until the owner confirms team size.

---

## 2. Architecture

- Layered: Domain (pure rules) → Application (use cases, validators, import pipeline) → Infrastructure (EF Core, audit interceptor, identity, clock) → Web (Blazor Server + minimal API).
- Cross-cutting services injected everywhere: `IClock` (UTC), `ICurrentUser` (id, name, roles, domain assignments), `IAuditContext` (correlation id, import run id).
- **UI and API call the same Application services.** Authorisation policy is declared on each page/endpoint; route-enumeration test enforces this (AT-ARCH-07).
- **Concurrency**: `RowVersion` on all editable entities; UI commands carry the version loaded; the API exposes it as `ETag` / `If-Match` (R-API-02).
- **Paging/sorting/filtering are server-side** for every list.
- **Errors** return RFC 9457 problem details (API) and field-level messages (UI). Rule violations carry the rule ID (for example `R-ITEM-05`).
- **Logging/observability**: structured logs, correlation id per request, OpenTelemetry traces/metrics, no personal or sensitive data in logs.
- **Time**: UTC in storage; displayed in the user's browser time zone.
- **Configuration**: strongly typed options validated at start-up; Release refuses to start with dev identity enabled or required settings missing.
- **Identity**: Entra ID is the only identity and role source (app roles / groups); the app keeps a read-only user cache for display and audit (R-SEC-02).
- **Keys**: decided (ADR-0015, 2026-12-03): one `Guid` key per entity from EF Core's SQL Server sequential GUID generator, clustered, no separate public id. Guid v7 was measured and rejected as a clustered key (F-09).

### Environments

| Env | Purpose | Data | Identity |
|---|---|---|---|
| Local | Development | Synthetic seed | Dev test IdP (Debug only) |
| CI | Automated tests | Ephemeral SQL Server container per run | Test auth handler (test projects only) |
| Test | Automated E2E and owner acceptance | Synthetic; migrated copy only after Q5/Q7 sign-off | Entra test tenant with non-MFA test users, or the test-only auth handler (never enabled in Prod, guarded by IT-SEC-04) |
| UAT | Human acceptance | As Test | Real Entra sign-in with MFA |
| Prod | Live | Real | Entra ID |

### Delivery pipeline (F-24)

- **CI (every pull request)**: restore → build with warnings as errors → analyzers (banned `DateTime.Now/UtcNow`, banned `static` mutable fields) → unit → integration (Testcontainers or agreed alternative) → component (bUnit) → E2E smoke → secret scan → dependency/licence/vulnerability scan (fail on high) → SBOM → coverage gate → publish artefacts. Nightly: full E2E, accessibility scan, performance suite, mutation tests.
- **CD**: infrastructure as code (Bicep or Terraform) for all environments; promotion Test → UAT → Prod with approvals; EF Core migration bundle run by the pipeline before app deployment; releases are backward-compatible for one version (expand/contract migrations); documented rollback; secrets from Key Vault.

### Definition of done (every story)

1. Rules involved are listed by ID and each has a passing automated test.
2. Unit, integration and (where user-visible) E2E tests exist and pass in CI.
3. Audit entry produced for every write (checked by test).
4. Authorisation policy declared and tested for each role.
5. Accessibility: automated scan clean **and** manual keyboard/screen-reader spot-check recorded (testing.md NF-A11Y-02).
6. ASVS L2 items relevant to the story reviewed (`docs/asvs.md`); no new warnings, no secrets, dependency scan clean.
7. Docs updated (this plan, ADR if a decision changed).
8. Demo-able in the Test environment.

---

## 3. Data model

Conventions for **every** table unless stated:

| Column | Type | Rule |
|---|---|---|
| `Id` | per ADR-KEY (`uniqueidentifier` with sequential generation, or `bigint` identity plus `PublicId uniqueidentifier`) | One strategy everywhere |
| `CreatedUtc`, `ModifiedUtc` | `datetime2(3)` | Set by interceptor from `IClock` |
| `CreatedBy`, `ModifiedBy` | `nvarchar(256)` | Entra object id |
| `IsDeleted` | `bit` default 0 | Soft delete; global query filter |
| `RowVersion` | `rowversion` | Concurrency token |

Enums are stored as `nvarchar(30)` with a `CHECK` constraint. Text columns have explicit maximum lengths; `nvarchar(max)` only where stated. Collation: `Latin1_General_100_CI_AS_SC` (case-insensitive, accent-sensitive, supplementary characters) (F-09). Unique indexes on names are filtered `WHERE IsDeleted = 0`.

### 3.1 Catalogues (reference data owned by governance, not by importers)

**Platform**: `Name` (≤200, unique), `Description`, `IsActive`.

**DataDomain** (hierarchy for organising objects and scoping stewardship) (F-04): `Name` (≤200), `ParentDomainId` null, `Description`. Unique (ParentDomainId, Name). Depth ≤ 5.

**DataType** (F-02): `PlatformId` null (null = logical/global type), `Name` (≤100, for example `nvarchar`, `Text`, `decimal`), `LogicalType` (`String|Integer|Decimal|Boolean|Date|DateTime|Binary|Other`), `HasLength` bit, `HasPrecisionScale` bit, `IsActive`. Unique (PlatformId, Name).

**ClassificationLevel** (F-05): `Name`, `Rank` int, `Description`, `IsActive`. Contents come from the **NTT DATA classification scheme** supplied by Security/Privacy (V3). Until supplied, the seed is a clearly labelled placeholder (`Public`, `Internal`, `Confidential`, `Restricted`) that must be replaced before any non-synthetic data is entered.

**RetentionSchedule** (F-12): `Name` (unique), `RetentionPeriodDays` int null (null = indefinite/needs review), `TriggerEvent` (≤200, for example "End of contract"), `DisposalAction` (`Delete|Anonymise|Archive|Review`), `LegalBasis` (≤500), `IsActive`. Contents supplied by Privacy/Legal (V5).

**GlossaryTerm** (F-07, lightweight in v1): `Name` (≤200, unique), `Definition` (max), `Synonyms` (≤500), `IsActive`. A fuller glossary lifecycle (status, owners, term hierarchy) is a post-go-live backlog item.

### 3.2 Versioned core: objects and items (F-01)

Each versioned record has a **header** (stable identity, never changes meaning) and **revisions** (content). The current **Approved** revision is never edited; a change is made on a new **Draft** revision (R-LIFE-07). Consumers read the current Approved revision (R-VIEW-01).

**DictionaryObject (header)**

| Column | Type | Constraints |
|---|---|---|
| Name | nvarchar(200) | required, unique (R-OBJ-01); renamed only by a rename command (audited) |
| DomainId | FK DataDomain | null (reported as "no domain") |
| LifecycleStatus | nvarchar(30) | `Active` \| `Deprecated` \| `Retired`; default `Active` |
| CurrentRevisionId | FK | null until first approval |
| WorkingRevisionId | FK | null, or the single Draft/Proposed revision |
| LastReviewedOn | date | null; not in the future (R-ITEM-14) |
| NextReviewDue | date | null; computed (R-LIFE-09) |

**DictionaryObjectRevision**: `ObjectId`, `RevisionNumber` int (monotonic per object), `State` (`Draft|Proposed|Approved|Superseded`), `VersionLabel` nvarchar(50) null (human label, not validated), `ChangeSummary` nvarchar(1000) (required for revisions after the first), `ObjectType` (`MasterData|Transactional|Canonical`, required), `BusinessDefinition` (max), `SystemOfRecord` (≤200), `GoldenRecordPlatformId` FK Platform null, `RetentionScheduleId` FK null, `ReviewFrequencyMonths` int null (1..60), `ApprovedBy`, `ApprovedUtc`, `SupersededUtc`.

**ObjectOwnership** (F-04; header-level, audited, not versioned): `ObjectId`, `Role` (`Owner|Steward|Custodian|Stakeholder`), `PrincipalType` (`User|Group|External`), `PrincipalId` (Entra object id; null for External), `DisplayName`, `Email`. Unique (ObjectId, Role, PrincipalType, PrincipalId/Email).

**DictionaryItem (header)**: `ObjectId` FK, `FieldName` (≤128), `LifecycleStatus`, `CurrentRevisionId`, `WorkingRevisionId`, `LastReviewedOn`, `NextReviewDue`. Unique (ObjectId, FieldName) (R-ITEM-02).

**DictionaryItemRevision** (all content columns)

| Column | Type | Constraints |
|---|---|---|
| ItemId, RevisionNumber, State, VersionLabel, ChangeSummary, ApprovedBy, ApprovedUtc, SupersededUtc | | as for object revision |
| FieldLabel | nvarchar(200) | required |
| CanonicalName | nvarchar(256) | null |
| GlossaryTermId | FK GlossaryTerm | null |
| FieldDescription | nvarchar(max) | null |
| ObjectTabOrSection | nvarchar(200) | null |
| DataTypeId | FK DataType | required unless `UnmappedTypeText` set (R-ITEM-13) |
| UnmappedTypeText | nvarchar(200) | null; flagged for review; blocks approval |
| IsoDefinitionFieldType | nvarchar(200) | null |
| FieldLength | int | null, ≥ 1; allowed when type `HasLength` |
| Precision | int | null, 1..38; allowed when type `HasPrecisionScale` |
| DecimalSpaces | int | null, 0..Precision |
| MinValue / MaxValue | nvarchar(200) | numeric logical types only; Min ≤ Max |
| UnitOfMeasure | nvarchar(50) | numeric logical types only |
| DefaultFormatting | nvarchar(200) | null |
| DefaultValue / CalculationOrFormula | nvarchar(max) | null |
| Requirement | nvarchar(30) | `Optional\|Mandatory\|Suppressed`; default `Optional` |
| IsNullable | bit | default 1 (see matrix R-ITEM-03) |
| IsUnique / IsKey | bit | default 0 |
| IsCriticalDataElement | bit | default 0 (F-13) |
| Pattern | nvarchar(max) | null |
| PatternDialect | nvarchar(20) | `Ecma\|DotNet\|Sql\|Other`; default `Ecma` (F-14) |
| ExampleValue | nvarchar(500) | null |
| ReferenceListId | FK ReferenceList | null |
| ApplicationHelpDescription / BusinessPurpose / DataDependency | nvarchar(max) | null |
| ExternalIdentifier / ExternalIdUnique | bit | default 0 |
| MinOccurs / MaxOccurs | int / int null | R-ITEM-06 |
| ClassificationId | FK ClassificationLevel | required before Proposed (R-ITEM-19) |
| ProtectionTreatment | nvarchar(30) | `None\|Masked\|Tokenised\|Encrypted\|Hashed`; default `None` |
| ContainsPii | bit | default 0 |
| PiiCategory | nvarchar(30) | `None, Name, Email, Phone, Address, NationalIdentifier, Financial, Other`; default `None` |
| SpecialCategory | nvarchar(40) | `None, Health, Biometric, Genetic, RacialOrEthnicOrigin, PoliticalOpinion, ReligiousOrPhilosophicalBelief, TradeUnionMembership, SexLifeOrOrientation, CriminalOffence`; default `None` (R-ITEM-18) |
| SpecialCategoryApprovalRef | nvarchar(100) | Privacy approval reference; required to approve when SpecialCategory ≠ None |
| MaskingRule | nvarchar(200) | null (protection rule/strategy) |
| RetentionScheduleId | FK RetentionSchedule | null (R-ITEM-12) |
| ReviewFrequencyMonths | int | null, 1..60 |
| PlatformId | FK Platform | null; the platform this field lives on (R-ITEM-21) |
| EffectiveFrom | date | null |

`PiiCategory` no longer contains `Health` (now a special category) or `Credentials` (a secrets issue handled by classification and protection treatment) (F-05).

**RevisionContributor**: `RevisionType` (`Object|Item`), `RevisionId`, `UserId`; one row per distinct user who modified the revision (used by four-eyes, R-LIFE-05).

**ItemRule** (business/quality rule; belongs to a revision and is copied when a revision is created): `RevisionId`, `RuleType` (`Completeness|Validity|Uniqueness|Consistency|Timeliness|Accuracy|Derivation|Other`), `Description` (≤500), `DetailRuleDescription` (max). (F-13)

**ObjectComposition** (header-level): `ParentObjectId`, `ChildObjectId` (≠ parent), `RoleName` (≤200), `MinOccurs`, `MaxOccurs`. Edit rules per R-COMP-06.

**ItemNote** / **MappingNote**: parent FK, `Text` (≤4000), author/time from `CreatedBy`/`CreatedUtc`; immutable (R-NOTE-01..03). Notes belong to the header and are visible across revisions.

### 3.3 Reference data

**ReferenceList**: `Name` (unique), `Description`.

**ReferenceListValue**: `ReferenceListId`, `Key` (≤200), `Value` (≤500), `IsGeneric` bit, `PlatformId` (required when not generic; null when generic), `ParentValueId` null. Unique (ReferenceListId, PlatformId, Key). Rules R-REF-01..06.

### 3.4 Sources and lineage (F-03, F-20)

**DataSource** (table-per-hierarchy via `Kind`)

| Column | Type | Constraints |
|---|---|---|
| Kind | nvarchar(20) | `Database` \| `Api` |
| PlatformId | FK Platform | required |
| Environment | nvarchar(30) | `Production|PreProduction|UAT|Test|Development`; required, default `Production` |
| SystemName | nvarchar(200) | null (server/instance or API host/system) |
| DatabaseName | nvarchar(200) | null (database kind) |
| SchemaName | nvarchar(200) | null (database kind) |
| ObjectName | nvarchar(200) | required (table/view or API resource path) |
| HttpMethod | nvarchar(10) | API kind only |
| AttributeName | nvarchar(200) | required (column or JSON path) |
| DataType | nvarchar(100) | null (as stated at the source) |
| FieldSize / DecimalPoints | int null | ≥ 0; DecimalPoints ≤ FieldSize |
| Description | nvarchar(1000) | null |
| Url / Schema | nvarchar(500) / max | API kind only |
| IdentityHash | binary(32) persisted computed | SHA-256 of normalised (Kind, PlatformId, Environment, SystemName, DatabaseName, SchemaName, ObjectName, HttpMethod, AttributeName); unique among non-deleted (R-DS-01). A hash avoids the index key-size limit |

**Mapping** (a lineage link for an item in one direction): `ItemId`, `Direction` (`Inbound` = a source populates the field; `Outbound` = the field populates a target), `Name` nvarchar(200) null, `TransformationRule` (max, default "Straight data mapping, no transformation required"), `CombineRule` nvarchar(500) null (how several sources are combined).

**MappingSource**: `MappingId`, `Ordinal` int, `DataSourceId` null, `SourceItemId` null (exactly one of the two is set, allowing field-to-field lineage across objects), `Role` nvarchar(50) null (for example Primary, Lookup), plus denormalised `ItemId`, `Direction`. Unique (ItemId, Direction, DataSourceId) and (ItemId, Direction, SourceItemId) among non-deleted (R-MAP-02).

### 3.5 Governance, audit, import, identity

**StatusChange**: `EntityType` (`Object|Item`), `EntityId`, `RevisionId` null, `FromState`, `ToState`, `Reason` (≤1000), `ChangedBy`, `ChangedUtc`. Covers both revision state changes and lifecycle-status changes.

**AuditLog** (append-only; the application login has insert/select only): `Sequence` bigint identity, `EntityType`, `EntityId`, `Action` (`Insert|Update|Delete|Restore`), `ChangedBy`, `ChangedUtc`, `Changes` (JSON array of `{field, old, new}`), `CorrelationId`, `ImportRunId` null, `PreviousHash` binary(32), `RowHash` binary(32) (hash chain, R-AUD-07).

**ImportRun**: `Kind` (`Dictionary|Database`), `SourceFormat` (`Csv|Xlsx`), `FileName`, `FileSha256`, `Mode` (`CreateOnly|Upsert`), `IsDryRun`, `SkipInvalidRows`, `CreateMissingObjects`, `CreateMissingReferenceLists`, `AllowUnmappedTypes`, `TypePlatformId` null, `PlatformId` null, `Environment` null, `DatabaseName` null, `SchemaName` null, `TargetObjectId` null, `StartedBy`, `StartedUtc`, `CompletedUtc`, `Outcome` (`Succeeded|SucceededWithWarnings|Failed|DryRunOnly`), counts `Created/Updated/Unchanged/Skipped/Errors/Warnings`. File contents are not retained.

**ImportRowResult**: `ImportRunId`, `RowNumber` (file line), `Outcome` (`Created|Updated|Unchanged|Skipped|Error`), `Severity` (`Info|Warning|Error`), `Column` null, `Message` (≤1000).

**DomainAssignment** (F-06; used only when domain scoping is on): `PrincipalType` (`User|Group`), `PrincipalId`, `DomainId`, `Role` (`Steward|Approver`).

**AppUserCache**: `ExternalId` (unique), `DisplayName`, `Email`, `LastSeenUtc`. Created or refreshed only for principals holding at least one app role. No role data is stored here; roles come from the token.

### 3.6 Key indexes and constraints (non-exhaustive)

- Unique filtered indexes above; FK indexes on all foreign keys; one working revision per header (filtered unique on `WorkingRevisionId`).
- `CHECK` constraints mirror R-ITEM-05..10 and R-ITEM-18 so the database refuses data that bypasses the application (IT-DB-03).
- Full-text index on current revision text (item name, label, canonical name, descriptions, purpose; object name and definition) plus glossary synonyms.
- Composite indexes: DictionaryItem (ObjectId, LifecycleStatus), DataSource (PlatformId, ObjectName), MappingSource (DataSourceId), AuditLog (EntityType, EntityId, Sequence).

### 3.7 Entity relationship summary

```
Platform 1──* DataSource 1──* MappingSource *──1 Mapping *──1 DictionaryItem *──1 DictionaryObject
MappingSource *──0..1 DictionaryItem (item-to-item lineage)
DictionaryObject 1──* ObjectRevision ; DictionaryItem 1──* ItemRevision ; ItemRevision 1──* ItemRule
DictionaryObject 1──* ObjectOwnership ; DictionaryObject *──0..1 DataDomain (hierarchy)
DictionaryObject 1──* ObjectComposition (parent) ; ObjectComposition *──1 DictionaryObject (child)
ItemRevision *──0..1 ReferenceList 1──* ReferenceListValue (self-reference; *──0..1 Platform)
ItemRevision *──0..1 DataType | GlossaryTerm | ClassificationLevel | RetentionSchedule
DictionaryItem 1──* ItemNote ; Mapping 1──* MappingNote
All entities ──* AuditLog ; Object/Item ──* StatusChange ; ImportRun 1──* ImportRowResult
```

---

## 4. Lifecycle and roles

### 4.1 Revision states and lifecycle status

Applies to Objects and Items. A record has at most **one working revision** (Draft or Proposed) and at most **one current Approved revision**; earlier approved revisions are `Superseded` and kept.

**Revision transitions**

| From | To | Who | Reason | Conditions |
|---|---|---|---|---|
| (none) | Draft (revision 1) | Steward, Approver | no | New record |
| Approved (current) | New Draft revision ("Revise") | Steward, Approver | `ChangeSummary` required | Copy of current; current stays Approved and visible; only if no working revision exists and record is `Active` (R-LIFE-07) |
| Draft | Proposed | Steward, Approver | no | All validation rules pass (R-LIFE-04); required classification and type set |
| Proposed | Approved | Approver | no | Approver is not a contributor to this revision (R-LIFE-05); special-category approval reference present (R-ITEM-18); object has an Owner (R-OWN-01); previous current becomes Superseded |
| Proposed | Draft | Approver | yes | Reject |
| Draft | (discarded) | Steward, Approver | no | Revision deleted; if it is revision 1 the record is deleted (R-OBJ-04) |

**Lifecycle status** (header; meaningful once a revision has been approved)

| From | To | Who | Reason | Conditions |
|---|---|---|---|---|
| Active | Deprecated | Approver | yes | No Proposed revision pending; impact acknowledged (R-MAP-07) |
| Deprecated | Retired | Approver | yes | Terminal; retiring an object retires its items in the same transaction |
| Deprecated | Active | Approver | yes | Reinstate |

All other transitions are rejected (R-LIFE-01).

### 4.2 Roles and permission matrix

Roles are **Entra app roles** (or groups mapped to them): `DD.Reader`, `DD.Steward`, `DD.Approver`, `DD.Admin` (platform administration), `DD.Integration` (client-credentials read access for systems). A user may hold several roles; permissions are the union, **but four-eyes always applies** (R-LIFE-05). There is no in-app role assignment (F-06).

| Capability | Reader | Steward | Approver | Admin | Integration |
|---|---|---|---|---|---|
| Read current approved content, search, export | yes | yes | yes | yes | yes (API read) |
| See Draft/Proposed revisions and unapproved items | no | yes | yes | yes | no |
| View audit history and import history | no | yes | yes | yes | no |
| Create/edit Draft revisions, mappings, lists, sources, notes, rules, ownership | no | yes | yes | no | no |
| Run imports | no | yes | yes | no | no |
| Propose, discard Draft | no | yes | yes | no | no |
| Approve, reject, deprecate, retire, reinstate | no | no | yes | no | no |
| Attest review | no | yes | yes | no | no |
| Maintain catalogues (data types, classification, retention schedules, domains, domain assignments, glossary) | no | glossary and domain content in own domain | no | yes (with change note; Privacy/Security reference for classification and retention) | no |
| Purge soft-deleted data, run integrity verification, view user cache | no | no | no | yes | no |

Admin deliberately cannot approve or edit dictionary content (separation of platform administration from governance). Deny by default (R-SEC-01). Granting or removing roles is done in Entra under the corporate joiner/mover/leaver process; the app records role seen at sign-in in audit. **Domain scoping** (R-SEC-09) is off by default and switched on by configuration when the owner decides.

---

## 5. Rules to build against

Every rule has an ID. **A rule is built only when its tests exist** (testing.md maps each ID to tests). Layer: **D** domain, **V** validator, **DB** constraint.

### 5.1 Dictionary item (R-ITEM)

| ID | Rule | Layer |
|---|---|---|
| R-ITEM-01 | `ObjectId`, `FieldName`, `FieldLabel` and a data type (`DataTypeId` or `UnmappedTypeText`) are required; values trimmed; max lengths per section 3 | D V DB |
| R-ITEM-02 | `(ObjectId, FieldName)` unique among non-deleted item headers, case-insensitive; renaming is a command re-checking this | V DB |
| R-ITEM-03 | **Requirement alignment (single method `ApplyRequirement`, invoked on change and before save)** per the matrix below | D |
| R-ITEM-04 | New items default: revision 1 Draft, Optional, nullable, Min 0 / Max 1, ProtectionTreatment None, ContainsPii false, PiiCategory None, SpecialCategory None | D |
| R-ITEM-05 | `DecimalSpaces ≤ Precision`; `Precision` 1..38; `DecimalSpaces ≥ 0` | D V DB |
| R-ITEM-06 | `MinOccurs ≥ 0`; `MaxOccurs` null (unbounded) or ≥ `max(MinOccurs, 1)` | D V DB |
| R-ITEM-07 | `ContainsPii = false` ⇒ `PiiCategory = None` and `SpecialCategory = None`; `MaskingRule` kept only if `ProtectionTreatment ≠ None` | D DB |
| R-ITEM-08 | `ContainsPii = true` ⇒ `PiiCategory ≠ None` or `SpecialCategory ≠ None` | D V DB |
| R-ITEM-09 | `MaskingRule` required when `ContainsPii = true` or `ProtectionTreatment ≠ None` | D V |
| R-ITEM-10 | `ExternalIdentifier = false` ⇒ `ExternalIdUnique = false` | D DB |
| R-ITEM-11 | `Pattern` is validated per `PatternDialect`: `DotNet` and `Ecma` must compile (with match timeout; Ecma checked against the portable subset); `Sql` and `Other` are stored unvalidated. `ExampleValue` not matching a validated pattern is a **warning**, not an error | V |
| R-ITEM-12 | **Retention inheritance**: when an item is created with no `RetentionScheduleId`, copy it from its object's current revision (at creation). An explicit item value wins; later object changes never overwrite; the object page lists items that differ | D |
| R-ITEM-13 | **Data type rules**: the type comes from the catalogue (`DataType`). `FieldLength` allowed only when `HasLength`; `Precision` and `DecimalSpaces` only when `HasPrecisionScale`; `MinValue`, `MaxValue`, `UnitOfMeasure` only when `LogicalType` is Integer or Decimal. An unmapped type (`UnmappedTypeText`) permits all of these with a warning and **blocks approval** until mapped. The UI shows/hides fields with the same helper | D V |
| R-ITEM-14 | `LastReviewedOn` not after today (UTC) | V |
| R-ITEM-15 | For numeric items with both set, `MinValue ≤ MaxValue` (numeric comparison); non-numeric text is an error | V |
| R-ITEM-16 | Moving an item to another object is an explicit command re-checking R-ITEM-02 | D V |
| R-ITEM-17 | Content is editable only on a **Draft working revision** of a record whose lifecycle status is Active (R-LIFE-02) | D |
| R-ITEM-18 | `SpecialCategory ≠ None` ⇒ `ContainsPii = true`; such an item cannot be Approved without `SpecialCategoryApprovalRef` (Privacy approval reference). Items with special-category data are highlighted in lists and reports | D V |
| R-ITEM-19 | `ClassificationId` is required before a revision can be Proposed; the classification must be an active level | V |
| R-ITEM-20 | `RetentionScheduleId` must reference an active schedule; `ReviewFrequencyMonths` 1..60 | V |
| R-ITEM-21 | **Platform (optional)**: `PlatformId`, when set, must be an active platform; a platform-specific data type must belong to the item's platform (logical types fit any). Added 2026-12-03 at the owner's request so a field can say which platform it lives on; sources and lineage (P5) build on it | D V DB |

**Requirement matrix (R-ITEM-03, F-11)**

| Requirement | IsNullable | MinOccurs | Notes |
|---|---|---|---|
| Mandatory | forced `false` | `max(MinOccurs, 1)`; `MaxOccurs` raised to `MinOccurs` if lower | |
| Optional | `true` or `false`; `false` (technical NOT NULL) requires a `DefaultValue` | forced 0 | |
| Suppressed (field exists in the model but is not captured/used by the application) | forced `true` | forced 0 | Mandatory-only rules and default-value rule not applied |

### 5.2 Dictionary object (R-OBJ, R-OWN, R-DOM, R-GLO, R-CAT)

| ID | Rule |
|---|---|
| R-OBJ-01 | `Name` required, trimmed, unique among non-deleted, case-insensitive |
| R-OBJ-02 | `ObjectType` required, from the allowed set |
| R-OBJ-03 | `RetentionScheduleId`, when set, references an active schedule; `ReviewFrequencyMonths` 1..60 |
| R-OBJ-04 | Soft delete allowed only for a record that has never been approved (revision 1 Draft), by Steward+; cascades soft delete to its items, compositions and mappings; restore re-applies uniqueness checks. Approved records are deprecated/retired, not deleted |
| R-OBJ-05 | Display names are null-safe projections built by one helper |
| R-OWN-01 | An object revision cannot be Approved without at least one `Owner`; at least one `Steward` is recommended (warning) |
| R-OWN-02 | Ownership principals are Entra users/groups (resolved at entry) or External (name and email required); duplicates rejected |
| R-DOM-01 | Domain names unique among siblings; no cycles; depth ≤ 5; a domain with objects cannot be deleted (deactivate or move) |
| R-GLO-01 | Glossary term name unique; a term in use cannot be deleted (deactivate) |
| R-CAT-01 | Catalogue entries (data types, classification levels, retention schedules, domains) in use are deactivated, never deleted. Changes are audited and carry a change note; classification and retention changes require an approval reference from Security/Privacy |

### 5.3 Composition and canonical view (R-COMP)

| ID | Rule |
|---|---|
| R-COMP-01 | Parent and child must differ |
| R-COMP-02 | The composition graph must stay acyclic; a cycle is rejected with the path in the message |
| R-COMP-03 | `RoleName` unique per parent |
| R-COMP-04 | `MinOccurs ≥ 0`; `MaxOccurs` null or ≥ `max(MinOccurs,1)` |
| R-COMP-05 | The **canonical list** of an object is a read-only projection of **current Approved revisions**: its own items plus, for each composition, the child's canonical items tagged with the path (`Parent.Role[.Role…]`). Maximum depth 10. It never mutates entities. Items of retired objects are included and flagged. Steward+ may request a "working" projection that substitutes Draft revisions |
| R-COMP-06 | Composition changes follow the parent object's rules: editable when the object has a Draft working revision; otherwise Approver correction with audit and a note (as R-MAP-04) |

### 5.4 Reference data (R-REF)

| ID | Rule |
|---|---|
| R-REF-01 | List `Name` required, unique among non-deleted |
| R-REF-02 | Value `Key` required; unique within (list, platform); generic values (platform null) unique within list |
| R-REF-03 | `IsGeneric = true` ⇒ `PlatformId` null; `IsGeneric = false` ⇒ `PlatformId` required. A flag change that would violate this is rejected; no silent clearing of other fields |
| R-REF-04 | `ParentValueId` must be in the same list, not itself, and must not create a cycle; for a platform-specific value the parent, if set, must be generic |
| R-REF-05 | `SelectionItems` (comma-separated keys of generic values, ordered by key) is a null-safe projection; empty list yields empty string |
| R-REF-06 | A list or value in use by an item revision cannot be deleted; it can be deactivated |

### 5.5 Data sources and mappings (R-DS, R-MAP)

| ID | Rule |
|---|---|
| R-DS-01 | Unique on the full physical identity (IdentityHash: Kind, Platform, Environment, System, Database, Schema, Object, Method, Attribute) among non-deleted, case-insensitive. The same table/column in two schemas, environments or platforms is allowed |
| R-DS-02 | `Api` requires an absolute http(s) `Url`; `Database` must not have Url/Schema/HttpMethod; empty strings normalise to null |
| R-DS-03 | `FieldSize`, `DecimalPoints ≥ 0`; when both set `DecimalPoints ≤ FieldSize` |
| R-DS-04 | Display description is a null-safe projection, for example "Prod / SqlSrv01 / Sales.dbo.Customer.City" |
| R-MAP-01 | `ItemId`, `Direction`, and at least one `MappingSource` are required |
| R-MAP-02 | A source (data source or item) may be linked to the same item in the same direction only once |
| R-MAP-03 | `TransformationRule` defaults to "Straight data mapping, no transformation required" and is never null; `CombineRule` required when more than one source |
| R-MAP-04 | Mapping edits are allowed while the item has a Draft working revision or the user is Approver (corrections on approved items create an audit entry and a note) |
| R-MAP-05 | Lineage queries from an item (sources/targets by direction) and from a source (items), bounded and paged, upstream and downstream traversal to a depth limit of 10 |
| R-MAP-06 | Item-to-item lineage must stay acyclic; a cycle is rejected with the path |
| R-MAP-07 | **Impact analysis**: deprecating or retiring an item/object shows dependent lineage (downstream items and sources, mappings, references from other items). The Approver must acknowledge the impact and give a reason |
| R-MAP-08 | Direction semantics are fixed: `Inbound` = sources populate the field; `Outbound` = the field populates targets. Lineage naming is kept compatible with namespace/name conventions (for example OpenLineage) for future export |

### 5.6 Notes (R-NOTE)

| ID | Rule |
|---|---|
| R-NOTE-01 | Text required, ≤ 4000 characters |
| R-NOTE-02 | Author and timestamp are set by the service from `ICurrentUser` and `IClock`; the client cannot supply them |
| R-NOTE-03 | Notes are immutable; an Admin can soft-delete (audited). Notes can be added in any state except Retired |

### 5.7 Lifecycle and revisions (R-LIFE, R-VIEW)

| ID | Rule |
|---|---|
| R-LIFE-01 | Only transitions in 4.1 are allowed; others return a rule error |
| R-LIFE-02 | The current Approved revision is **never modified in place**. Only a Draft working revision is editable; Proposed is read-only; Superseded revisions are immutable. Notes and mapping/composition corrections per R-NOTE-03, R-MAP-04, R-COMP-06 excepted |
| R-LIFE-03 | Reason is mandatory where marked in 4.1 |
| R-LIFE-04 | A revision cannot be Proposed while it fails validation (all applicable R-ITEM/R-OBJ rules); retiring an object retires all its items in the same transaction |
| R-LIFE-05 | **Four-eyes**: the approver must not appear in `RevisionContributor` for that revision (any user who ever modified it), regardless of roles held |
| R-LIFE-06 | Every transition writes a `StatusChange` row and an audit entry |
| R-LIFE-07 | **Revise**: creates a new Draft revision (copy of the current Approved one, including item rules) with a required `ChangeSummary`; the current revision stays Approved and visible to all consumers; only one working revision at a time; revision numbers are monotonic; approving the new revision supersedes the previous one (retained, with `SupersededUtc`); `VersionLabel` is optional free text |
| R-LIFE-08 | An item revision cannot be Approved while its object is Deprecated or Retired |
| R-LIFE-09 | **Review cycle and attestation**: on approval, `NextReviewDue = approval date + ReviewFrequencyMonths` (when set). A Steward/Approver may **attest** a review (audited), setting `LastReviewedOn` and recomputing `NextReviewDue` without creating a revision. Overdue records appear in the "reviews due" queue |
| R-LIFE-10 | Deprecate/Retire are blocked while a Proposed revision is pending; a Draft working revision must be discarded or proposed-and-resolved first |
| R-VIEW-01 | Lists, search, canonical view, exports and API read the **current Approved revision**. Records never approved are shown to Steward+ with a "Not yet approved" badge and are excluded from consumer exports and from Reader and Integration views |
| R-VIEW-02 | Record pages show current content, the working revision (Steward+), revision history and a read-only comparison between any two revisions |

### 5.8 Security (R-SEC)

| ID | Rule |
|---|---|
| R-SEC-01 | Deny by default; every route declares a policy (AT-ARCH-07) |
| R-SEC-02 | Authorisation comes from Entra app roles in the token. A principal with no app role is authenticated but has no access (403 page) and no user-cache row is created. No in-app provisioning |
| R-SEC-03 | Permission matrix in 4.2 enforced in Application services (not only UI) |
| R-SEC-04 | No passwords, tokens or keys in source, config, logs or test data; Release fails to start if dev identity is enabled |
| R-SEC-05 | `AllowedHosts` explicit per environment; HTTPS only, HSTS, secure cookies, anti-forgery on state-changing UI posts |
| R-SEC-06 | **CSV export** neutralises *text* cells that begin with `=`, `+`, `-`, `@`, tab or CR by prefixing `'`, except values that are plain numbers (strict numeric pattern) in numeric or date columns, which are written raw. **Excel export** writes typed cells (strings as strings, never formulas) with no prefix. Import removes a single leading `'` that precedes one of `=`, `+`, `-`, `@`, tab or CR and reports the count (R-IMP-25) |
| R-SEC-07 | Uploads: max 20 MB, `.csv`/`.txt`/`.xlsx` only (never `.xlsm`/macros), content type and signature checked, processed in memory, never written to a web-accessible path, not retained after the run |
| R-SEC-08 | Role seen at sign-in, role-related denials and failed authorisation attempts are logged and audited |
| R-SEC-09 | **Domain scoping** (configurable, default off): when on, Steward and Approver write/approve rights apply only to objects in domains assigned to them (and descendants); objects without a domain are editable by any Steward and appear in a "no domain" report |
| R-SEC-10 | A Content-Security-Policy suitable for Blazor Server (nonce-based scripts, WebSocket connect-src, no `unsafe-eval`) is sent; verified by an automated test |
| R-SEC-11 | Supply chain: SBOM generated per build; dependency versions locked; vulnerability scan fails the build on high/critical; automated update pull requests |
| R-SEC-12 | Rate limiting on uploads, import runs and API endpoints; limits configurable |
| R-SEC-13 | Documented break-glass procedure (time-boxed elevated Entra role through the corporate privileged-access process) and a periodic access review of app roles and domain assignments (at least annually) |

### 5.9 Audit and data retention (R-AUD)

| ID | Rule |
|---|---|
| R-AUD-01 | Every insert, update, soft delete, restore of an audited entity (headers, revisions, notes, rules, mappings, catalogues, ownership, domains) creates an `AuditLog` row in the same transaction |
| R-AUD-02 | Field-level old/new values; unchanged saves create no row |
| R-AUD-03 | Audit views limited to Steward+; the application database login has insert/select only on `AuditLog` |
| R-AUD-04 | Import changes carry `ImportRunId`; transitions carry the `StatusChange` reason |
| R-AUD-05 | All timestamps are UTC from `IClock` |
| R-AUD-06 | Retention periods are configuration values set by Privacy/Legal: audit log, import history, soft-deleted rows (default proposal 90 days before purge), user cache. A scheduled job purges or pseudonymises actor identifiers after the retention period; the job itself is audited |
| R-AUD-07 | **Tamper evidence**: each audit row stores `PreviousHash` and `RowHash` (SHA-256 over the previous hash and the row content). A nightly verification job recomputes the chain and raises an alert on mismatch; audit rows are also exported to immutable storage where the hosting environment provides it |

### 5.10 Import and export (R-IMP, R-EXP)

Canonical columns and accepted aliases are defined in CLAUDE.md section 6 and implemented exactly (also test fixtures).

| ID | Rule |
|---|---|
| R-IMP-01 | Required columns checked in the header before any row: `FieldName`, `FieldLabel`, `ApplicationFieldType`, and `ObjectName` unless a target object is chosen. Missing ⇒ run fails with a header error |
| R-IMP-02 | The whole file is parsed and validated first (all rows, all rules). Every error is collected. If any error exists **nothing is applied**, unless `SkipInvalidRows` is selected, in which case valid rows apply and invalid rows are reported `Skipped` |
| R-IMP-03 | Malformed rows (wrong field count, bad quoting, bad encoding) are errors, never ignored |
| R-IMP-04 | Unrecognised header columns are reported as a warning listing the column names. Headers matched through an ambiguous alias (`Type`, `Key`, `Description`, `Object`, `Required`) are warned |
| R-IMP-05 | Row key = (Object name, FieldName), trimmed, case-insensitive. Duplicate keys inside the file are errors |
| R-IMP-06 | Modes: `CreateOnly` — an existing key is an error. `Upsert` — an existing key is updated; a **blank cell leaves the value unchanged**; the token `[clear]` sets it to null; an update that changes nothing is `Unchanged` |
| R-IMP-07 | Objects missing: error unless `CreateMissingObjects` is on, in which case created as Draft and reported |
| R-IMP-08 | `ReferenceTable`: resolved by list name; missing ⇒ error unless `CreateMissingReferenceLists` is on. Retention schedules, classification levels, data types, domains and glossary terms are **never** created by import; unknown names are errors (types may be stored as unmapped when `AllowUnmappedTypes` is on, with a warning) |
| R-IMP-09 | `Status` column: only `Draft` accepted; any other value is an error ("use the approval workflow"). Import writes only Draft revisions: an `Upsert` on an item whose current revision is Approved **creates a new Draft revision** (change summary "Import <run id>"); if a Proposed revision exists the row is an error; imports never approve |
| R-IMP-10 | Enum-like values accept case-insensitive names and documented short forms (M/O/S, Y/N/true/false/1/0, unbounded/n/many/*); invalid values give an error listing allowed values |
| R-IMP-11 | `SubObjectName`, if provided, must match a composition role of the object; it is not stored and a warning says so (Q4) |
| R-IMP-12 | Legacy `Cardinality` text ("0..1", "1..n") is parsed into Min/MaxOccurs; if both Cardinality and Min/Max columns are present, Min/Max win and a warning is issued |
| R-IMP-13 | Dry run runs the same code in a transaction that is always rolled back; its report equals what a real run would produce; nothing persists except the `ImportRun` record marked `DryRunOnly` |
| R-IMP-14 | A real run applies all rows in one transaction (limit 50 000 rows); failure rolls back everything. Lock escalation and log growth are performance-tested (NF-PERF-02); a staged set-based apply may be used if needed, keeping the atomic outcome |
| R-IMP-15 | The report (counts + per-row results with file line numbers) is shown on screen and downloadable as CSV; outcome text is truthful (errors never shown as success) |
| R-IMP-16 | Re-importing the same file in `Upsert` mode produces only `Unchanged` rows (idempotent) |
| R-IMP-17 | Database/API metadata import uses the same pipeline and rules, upserting on R-DS-01; the screen supplies Platform and optional Environment, System, Database, Schema defaults; the file may override them per row via optional columns; `Description` is stored |
| R-IMP-18 | CSV: UTF-8 (with or without BOM); delimiter and header presence are options; culture-invariant parsing; dates ISO `yyyy-MM-dd` |
| R-IMP-19 | Each run is isolated: its state is local to the run object; simultaneous imports never share results |
| R-IMP-20 | Two columns resolving to the same target field is an error (for example both `Type` and `Data Type`) |
| R-IMP-21 | When the header matched the alias `Required`, values Yes/No map to Mandatory/Optional (in addition to M/O/S and full names) |
| R-IMP-22 | `.xlsx` import: first worksheet unless a sheet is chosen; same rules as CSV; cells containing formulas are errors ("formulas not allowed"); macro-enabled files rejected |
| R-IMP-23 | A downloadable template (CSV and xlsx) with canonical headers, a data-validation sheet of allowed values, and example rows |
| R-IMP-24 | If a file with the same SHA-256 was previously imported, a warning is shown before the run |
| R-IMP-25 | Leading `'` before `=`, `+`, `-`, `@`, tab or CR is removed on import (reversing export neutralisation) and the number of cells changed is reported as a warning |
| R-IMP-26 | `ConfidentialitySensitivity` accepts the active classification names; the earlier values General/Public/Private/Masked are accepted only as a documented mapping (Public→Public, General→Internal, Private→Confidential, Masked→Confidential plus `ProtectionTreatment = Masked`) with a warning, until the classification scheme is confirmed |
| R-IMP-27 | `RetentionPolicy` resolves a retention schedule by name; `RetentionPeriodDays` is validated against the schedule and a mismatch is a warning (the schedule governs) |
| R-EXP-01 | Export (CSV/JSON/Excel) uses the canonical column names; filtered exports respect the current filter; CSV export followed by `Upsert` import yields all `Unchanged` (round trip) |
| R-EXP-02 | Export honours R-SEC-06 and includes only data the user may read (R-VIEW-01) |

### 5.11 API (R-API) (F-16)

| ID | Rule |
|---|---|
| R-API-01 | Versioned routes (`/api/v1/...`); breaking changes require a new version; OpenAPI document published and snapshot-tested |
| R-API-02 | Each resource returns an `ETag` from its row version; updates require `If-Match`; mismatch returns 412 with problem details |
| R-API-03 | Collection endpoints use one paging, sorting and filtering contract (page size ≤ 200) |
| R-API-04 | Errors use RFC 9457 problem details including the rule ID |
| R-API-05 | Machine-to-machine access uses Entra client credentials with the `DD.Integration` role; read-only; rate-limited |

### 5.12 Non-functional (R-NFR)

| ID | Requirement |
|---|---|
| R-NFR-01 | List pages return within 2 s at the 95th percentile with 100 000 items (server paging); the volume is an assumption to be replaced by real figures from data profiling (P1) |
| R-NFR-02 | Import of 10 000 rows completes within 60 s including validation |
| R-NFR-03 | Item detail page loads within 1 s p95 |
| R-NFR-04 | WCAG 2.2 AA on all pages: automated scan zero serious/critical issues and manual keyboard/screen-reader checks each phase; applicable accessibility obligation confirmed with Legal |
| R-NFR-05 | Browser support: current Edge, Chrome, Firefox |
| R-NFR-06 | Backup/restore documented and rehearsed before go-live |
| R-NFR-07 | No unhandled exception shows a stack trace to users; a correlation id is displayed |
| R-NFR-08 | **Service levels (owner to confirm, V8)**: proposed availability 99.5% monthly in business hours, RPO 24 h, RTO 8 h, 50 concurrent users, one region (owner to state data residency), support hours as agreed |
| R-NFR-09 | Disaster recovery approach documented (database geo-backup or equivalent) and tested once before go-live |
| R-NFR-10 | Log and telemetry retention set with Privacy (R-AUD-06); no personal data in logs |

---

## 6. Phase detail

Acceptance IDs (AC-Px-nn) are defined with their exact checks in testing.md section 6.

### P0 — Foundations and de-risking

Scope:
- Solution skeleton, CI, analyzers (banned APIs), test harnesses (integration, component, Playwright), architecture tests, dev-only identity, health endpoint.
- **IaC and pipeline**: environments as code, promotion, migration bundle, Key Vault (F-24).
- **Threat model (STRIDE) and privacy screening (DPIA screening) of the application itself**, retention values for audit/import/soft-deleted, named Privacy and Security reviewers (F-10).
- **Spikes decided as ADRs** (F-09, F-25): key strategy and collation; 100 000-row server-paged MudBlazor grid with axe scan; two-instance scale-out with SignalR; Blazor Server CSP.
- Tooling question (.NET 10, Docker or agreed alternative) resolved; ADRs for Q1–Q7 and V1–V8.
Exit: AC-P0-01..13. Demo: green pipeline, deploy to Test via IaC, threat model walkthrough, spike results.

**Re-cut 2026-12-03 (owner: harden infrastructure and security at the end; get core functionality working first).** P0 exits on AC-P0-01, 02, 04, 05, 06 (smoke), 07, 08 (register), 10, 11, 12 and the draft CI. These move to **Hardening (before any real data and before go-live)** and must be completed and signed off then:
- AC-P0-09: threat model (STRIDE), privacy screening, `docs/asvs.md`, agreed audit/import/soft-delete retention values, named Security and Privacy reviewers.
- AC-P0-13: validate and deploy the Bicep, promotion Test to UAT with approval, migration bundle, rollback; first real CI run on the organisation repository; coverage gate, licence scan, mutation tests.
- Shared Data Protection key store (ADR-0019), network isolation, backup/DR, alerts, availability and residency (ADR-0017), moving the repository to an organisation.
- Smaller: verify dependency licences (AC-P0-08), Playwright trace/video and headed run (AC-P0-06), unused-reference check (AT-ARCH-05), pin actions to commit SHAs.
Until hardening is done the application holds synthetic data only (ADR-0009).

### P1 — Catalogues and core dictionary

Scope:
- Catalogues: Platform, DataDomain, DataType, ClassificationLevel (placeholder seed), RetentionSchedule, GlossaryTerm.
- Objects and items with revisions (revision 1 Draft), ownership, all R-ITEM, R-OBJ, R-OWN, R-DOM, R-GLO, R-CAT rules; grid with server paging/sort/filter; item form with conditional fields; concurrency; soft delete/restore of never-approved records; synthetic seed.
- **Data profiling report of the existing data** (volume, duplicates, nulls, orphans, status values) to size R-NFR-01 and plan migration (F-23, F-26).
Exit: AC-P1-01..16.

### P2 — Security and audit

Scope: Entra login, app roles, permission matrix in services, route policy test, optional domain scoping, audit interceptor with hash chain and verification job, retention jobs, security headers and CSP, rate limiting, SBOM and supply-chain checks, break-glass and access-review procedure, user cache.
Exit: AC-P2-01..15.

### P3 — Lifecycle workflow

Scope: revisions (revise, propose, approve, reject, supersede, discard), four-eyes by contributor, deprecate/retire/reinstate with impact acknowledgement hook, review cycle and attestation, awaiting-approval and reviews-due queues, revision history and comparison, status history.
Exit: AC-P3-01..13.

### P4 — Structure and reference data

Scope: composition (cycle detection) and canonical view on approved revisions, reference lists/values, item notes, item rules (typed), ownership administration; **trial migration** of existing data into a throw-away environment to surface gaps early (F-26).
Exit: AC-P4-01..14.

### P5 — Sources and lineage

Scope: Database/API sources with full physical identity, multi-source mappings (ordinal, combine rule), item-to-item lineage, lineage views both ways, impact analysis for deprecation/retirement, mapping notes.
Exit: AC-P5-01..12.

### P6 — Import and export

Scope: pipeline (parse → validate → plan → apply); alias tables; dictionary and database/API import; CSV and xlsx; dry run; modes; templates; error report; ImportRun history; export CSV/JSON/Excel with safe neutralisation; API hardening (versioning, ETag, paging, rate limits, integration role); performance of large imports.
Exit: AC-P6-01..20.

### P7 — Search and reporting

Scope: global full-text search (with glossary synonyms); reports: PII and special-category inventory, critical data elements without owner or rule, mandatory without description, items without mapping, review-due, no-domain objects, unmapped data types, status summary; report export.
Exit: AC-P7-01..07.

### P8 — Migration, hardening, UAT, cut-over

Scope:
1. **Data migration** (Q5): extract from the previous database (context in CLAUDE.md section 8), transform into headers and revision 1 (approved items become an Approved revision; others Draft), map status values, generic flag, cardinality, classification (R-IMP-26 mapping, owner-approved), types (to catalogue or unmapped), owners (free text to External ownership with a clean-up list), load into Test via a re-runnable tool with reconciliation report (counts per table, rejected rows with reasons, checksums of key fields). Audit history archived.
2. Security review (ASVS L2 checklist completion, penetration test or equivalent by Security), Privacy review (final), performance, accessibility audit, backup/restore and DR rehearsal, monitoring/runbook.
3. UAT using testing.md section 7; cut-over and rollback rehearsal; go/no-go.
Exit: AC-P8-01..14.

---

## 7. Risk register

| # | Risk | Impact | Mitigation | Owner |
|---|---|---|---|---|
| 1 | Stack decisions change late | Rework | Spikes and ADRs in P0; thin UI layer over Application services | Owner |
| 2 | Behaviour the owner relies on is not captured in these files | Missing features | Owner reviews P0/P1 demos against working practice; add rules before building | Owner / Claude |
| 3 | Existing data quality (duplicates, nulls, orphans, free-text owners/types) blocks migration | Delay | Profiling in P1, trial migration in P4, cleansing rules agreed with owner | Owner |
| 4 | Entra app registration and roles delayed | P2 blocked | Request in P0; dev IdP until ready | Owner |
| 5 | Client or personal data enters the dictionary | Compliance breach | Synthetic data until Q7 lifted; privacy screening in P0; incident route: ESC Portal | Owner / Privacy |
| 6 | Scope creep (dashboards, notifications, Office integration, full glossary workflow) | Cost | Backlog (section 9); change note required | Owner |
| 7 | Large-import performance and lock escalation | NFR miss | Streaming parse, set-based lookups, staged apply, perf test | Claude |
| 8 | Classification scheme and retention schedules not supplied in time | P1 blocked or rework | Placeholder seed clearly labelled; Privacy/Security asked in P0 | Owner |
| 9 | Revision model complexity (copy rules, queries on current revision) | Defects | Revision rules tested first (UT-REV); single query helper for "current content" | Claude |
| 10 | Blazor Server scale and MudBlazor grid at volume | UX | P0 spike, ADR; fallback to different grid or rendering mode | Claude |
| 11 | Dependency licence or vulnerability findings | Delay | Scans and SBOM in CI; dependency register | Claude |
| 12 | Four-eyes slows small teams | Adoption | Owner confirmed Q6; monitor queue age in P3 demo | Owner |

## 8. Change control

Design changes are made in this file with a dated line below, an ADR if architectural, and the matching tests updated in the same change. The owner approves rule changes explicitly.

| Date | Change | Approved by |
|---|---|---|
| 2026-12-02 | Initial plan | owner (reviewed) |
| 2026-12-02 | Q1–Q7 defaults confirmed | owner (chat) |
| 2026-12-02 | P0 blocked on tooling: build machine has .NET SDK 9 only (plan assumes .NET 10 LTS) and no Docker | open |
| 2026-12-03 | P0 tooling: .NET 10 installed by owner (to be verified); SQL Server LocalDB replaces Docker/Testcontainers for local dev and integration tests (ADR-0002). Initial solution skeleton written, not yet built | owner (chat) |
| 2026-12-03 | ADR-KEY decided from the P0 spike: single sequential Guid clustered key everywhere, no public bigint id (ADR-0015). Section 2 "Keys" now reads as decided | owner (chat) |
| 2026-12-03 | Grid spike (AC-P0-11) passed: MudBlazor MudDataGrid kept, always with server-side data (ADR-0018). Real-schema volume check repeats in P1 (AC-P1-02) | owner (chat) |
| 2026-12-03 | Scale-out and CSP spike (AC-P0-12) passed: sticky sessions, shared Data Protection keys, strict CSP (ADR-0019). Production key store still to be chosen with Security | owner (chat) |
| 2026-12-03 | CI is GitHub Actions and IaC is Bicep (ADR-0020). Draft workflows and `infra/main.bicep` written, not yet run or validated; repository to move to an organisation later | owner (chat) |
| 2026-12-03 | Added `tests/DataDictionary.Architecture.Tests` (a sixth test project, not in CLAUDE.md section 3): architecture rules need to reference every layer. AT-ARCH-01, 03, 04, 05 (partly), 06, 08, 09, 11, 13 implemented; NuGet lock files now committed and restored in locked mode on CI | owner (chat: "start the architecture tests") |
| 2026-12-03 | P0 re-cut: security, privacy and infrastructure hardening (AC-P0-09, AC-P0-13 and related items, listed in section 6) deferred to a hardening step before real data and go-live; P0 exits on the core foundations. Clean-clone check passed (AC-P0-02) | owner (chat: "we can harden the infrastructure and security at the end") |
| 2026-12-03 | **P0 signed off** on the re-cut scope (see section 6); P1 started, catalogues first (P1a). `dotnet-ef` 10.0.0 installed as a repo-local tool (`dotnet-tools.json`) | owner (chat: "sign off P0 and go to P1") |
| 2026-12-03 | P1a catalogues built and committed locally. P1b started: objects, revisions and ownership (domain, tables, constraints). **Design change:** `DictionaryObject` has no `CurrentRevisionId` or `WorkingRevisionId` columns; current and working revisions are derived from revision state, and filtered unique indexes enforce one working and one current revision per object (IT-DB-06). This avoids circular foreign keys and pointers that can drift | owner (chat: "commit and start P1b"); design detail for the owner to confirm |
| 2026-12-03 | **Composition pulled forward from P4 into P1** (object contains object, R-COMP-01..06, canonical list on the object page) so users can see how objects fit together. Also added in P1: object summary panel, "used by" counts and links on catalogue entries, field-to-object links, reference-data versus field-specific labelling on the item form, a home page explaining how the pieces fit, and a lineage placeholder. Reference lists, notes, rules and typed item rules stay in P4; sources and lineage stay in P5 | owner (chat: "yes to all four, include composition now") |
| 2026-12-03 | P1 checks run: 100,000-field performance (all queries under 2 s at the 95th percentile after a two-stage list query, a covering index and a split search; results in `docs/evidence/p1/perf-p1.md`), grid and scale-out spike code removed (decisions stay in ADR-0018 and ADR-0019), accessibility scan on all main pages with fixes and a keyboard-operable tree replacing MudBlazor's (`docs/accessibility-p1.md`; manual checklist still to do), coverage gates met for Domain, Application and Infrastructure (`tests/coverage.ps1`). Coverage uses the collector built into the test SDK; no new package | owner (chat: "do items 1 to 4 now")
| 2026-12-03 | AC-P1-14 (owner review of the field screen) closed: the owner checked the screen against CLAUDE.md section 5 and found nothing missing. AC-P1-15 (data profiling of the existing data) cannot be done now: the owner has no access to run queries on the old database. It stays open and moves to the trial migration in P4 (F-26), with the risk that R-NFR-01 volumes and data clean-up needs stay unconfirmed until then | owner (chat)
| 2026-12-03 | **R-ITEM-21 added: a field can have a platform** (optional, reference data; a platform-specific data type must belong to the field's platform, logical types fit any). Owner asked for Edit and Delete buttons on the object and field lists, a platform column on both lists and the golden-record platform and retention on the object summary; all built. Browser tests found and fixed three real defects: the field list ignored `?objectId=` when it first loaded, the "N matching" count did not refresh, and a circuit threw when its database gate was disposed mid-operation | owner (chat: "yes, add those and also a platform on the field")
| 2026-12-02 | v2: requirements review applied (F-01 to F-28, recommended decisions V1–V8): revisions model, data type catalogue, source physical identity, ownership and domains, classification/protection/special category split, retention schedules, glossary link, Entra roles and domain scoping, CSV safety rework, key/collation ADR, shift-left privacy and security, API rules, lineage model, review cycle, NFR and delivery additions | owner (chat: "make the changes based on the recommendation") |

## 9. Backlog (recorded, not in scope for go-live)

- Full glossary lifecycle (status, owners, hierarchy), 11179-style value domains and data-element reuse beyond the `GlossaryTermId` link (F-07).
- Synonym management and external search service (F-29).
- JSON Schema / OpenAPI schema export of an object; data-contract and DCAT-style catalogue export (F-30).
- Bulk edit and bulk status actions with preview, saved filters, keyboard shortcuts (F-32).
- Additional UI languages (F-33); note threads/mentions (F-34).

## 10. Recommended Next Step

Resolve the P0 tooling question (.NET 10 SDK and Docker or an agreed alternative), send the privacy items (classification scheme, special-category list, retention schedules, audit retention) to Privacy and Legal and the identity/threat-model items to Security, then authorise P0.
