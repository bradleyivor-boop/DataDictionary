# testing.md — Test strategy, acceptance criteria and end-to-end tests

Internal draft for the owner's review. Companion to [plan.md](plan.md) (rules R-xx, phases P0–P8) and [CLAUDE.md](CLAUDE.md) (pitfall register D-xx). Version 2: updated for the requirements review ([requirements-review.md](requirements-review.md)). All test data is **synthetic**.

Nothing in a phase is "done" until (a) its acceptance criteria in section 6 are met with the evidence listed, (b) its end-to-end tests in section 7 pass in the Test environment, and (c) the owner signs off using section 9.

---

## 1. Principles

1. **Every rule has a test.** Each R-xx rule in plan.md maps to at least one test, named with the rule ID. The CI job `rule-coverage` (AT-ARCH-10) fails if a rule ID in plan.md has no test referencing it.
2. **Every known pitfall has a regression test** (D-01…D-22, CLAUDE.md section 4), tagged `[Regression-Dxx]`.
3. **Test first** for rules: failing test, then code.
4. **Real dependencies in integration and E2E**: real SQL Server, real EF migrations, real HTTP pipeline. No in-memory database substitutes.
5. **Deterministic**: injected clock and identity; no dependence on wall-clock time, order or shared state. Each test creates its own data.
6. **Tests are never weakened to pass.** A changed expectation needs an owner-approved change note in plan.md section 8.
7. **Evidence, not assertion**: each phase gate produces a test report, coverage report, accessibility report and E2E videos/traces as CI artefacts.
8. **Security, privacy and accessibility are tested every phase**, not only at the end (checklist in section 9).

## 2. Pyramid, tools and thresholds

| Layer | Tools | Scope | Target share |
|---|---|---|---|
| Unit (UT) | xUnit, Shouldly, FsCheck (property-based for parsers) | Domain rules, validators, import parsing/planning, projections | ~60% |
| Integration (IT) | xUnit, Testcontainers SQL Server (or the agreed alternative), Respawn, WebApplicationFactory | EF mappings, constraints, migrations, services with a real DB, API contracts, security policies | ~25% |
| Component (CT) | bUnit | Razor components: conditional fields, validation messages, grids | ~5% |
| Architecture (AT) | NetArchTest or ArchUnitNET, Roslyn analyzers, CI scripts | Layering, banned APIs, route policies, secrets, SBOM | small, always on |
| End-to-end (E2E) | Playwright for .NET (Chromium; nightly also Firefox and Edge) | Full browser journeys through UI against the real stack | ~10% |
| Non-functional | NBomber or k6, axe-core via Playwright, ZAP baseline, dependency/secret scanners | NFRs R-NFR-xx, security hygiene | scheduled |

**Coverage gates** (CI fails below): Domain 95% line / 90% branch; Application 90% / 85%; Infrastructure 75% line; overall 85% line. Coverage is a floor, not evidence of quality: rule-coverage and E2E gates are the primary measures.

**Mutation testing** (Stryker.NET) nightly on Domain and Application; score ≥ 80% by P6. **Contract tests** snapshot the OpenAPI document (IT-API-01).

**Flakiness policy**: an E2E test that fails then passes on retry is quarantined and fixed within the phase; one retry is allowed in CI but is reported.

## 3. Environments, accounts and data

- **Authentication in E2E (F-27)**: Test uses an Entra test tenant with non-MFA test users carrying the app roles, or the test-only auth handler (enabled by configuration in Test only; IT-SEC-04 proves it cannot start in Release). MFA is never automated. UAT uses real sign-in and is run by humans.
- **Test accounts** (one per role, never shared with real people, no passwords in repo files): `reader.test` (DD.Reader), `steward.test`, `steward2.test` (DD.Steward), `approver.test`, `approver2.test` (DD.Approver), `admin.test` (DD.Admin), `integration.test` (DD.Integration, client credentials), `multi.test` (Steward and Approver), `unknown.test` (authenticated, no app role), and `domain.steward.test` (Steward assigned only to the Finance domain).
- **Seed data** (built by a test data builder): 3 platforms (SQLServer, Salesforce, SAP); data types (logical and platform-scoped, including tricky names such as `point`, `interval`, `datetime2`, `money`); placeholder classification levels; retention schedules; domains (Finance > Billing, HR); 5 objects (Customer, Account, Address, Order, Product) with Address composed into Customer and Account; owners; 200 items covering every logical type; 4 reference lists; 50 sources across two schemas and two environments; 80 mappings.
- **Import fixtures** in `tests/fixtures/import/`: `valid_small.csv`, `valid_aliases.csv` (all aliases in CLAUDE.md section 6), `bad_rows.csv`, `malformed.csv`, `duplicates.csv`, `duplicate_target_columns.csv`, `ambiguous_alias.csv`, `legacy_cardinality.csv`, `legacy_sensitivity.csv`, `formula_injection.csv`, `neutralised_export.csv`, `database_valid.csv`, `database_multi_schema.csv`, `database_bad.csv`, `valid.xlsx`, `xlsx_with_formula.xlsx`, `macro.xlsm`, `large_10k.csv` (generated), `bom_utf8.csv`, `wrong_encoding.csv`.
- **Large-scale data set** for performance: generated 100 000 items, 5 000 objects, 200 000 mappings (or the real volumes found by P1 data profiling, whichever is larger).
- Each integration/E2E test runs in its own transaction scope or resets with Respawn; E2E tests create uniquely named data (`-e2e-<runid>`).

---

## 4. Test catalogue

IDs are stable; each row lists the rules covered and the minimum cases. "Reg" marks a known-pitfall regression.

### 4.1 Unit tests (UT)

| ID | Rule / Reg | Minimum cases |
|---|---|---|
| UT-ITEM-01 | R-ITEM-01 | Each required field missing (object, name, label, data type) ⇒ error with rule ID; trimming; max lengths (128/129 for FieldName) |
| UT-ITEM-02 | R-ITEM-02 | Duplicate name same object error; same name other object ok; case-insensitive; deleted ignored; rename re-checks |
| UT-ITEM-03 | R-ITEM-03, D-14 | Full requirement matrix: Mandatory forces non-nullable and Min ≥ 1, raises Max; Optional forces Min 0, non-nullable only with a DefaultValue; Suppressed forces nullable and Min 0; idempotent; one method (AT-ARCH-02) |
| UT-ITEM-04 | R-ITEM-04 | Defaults on a new item |
| UT-ITEM-05 | R-ITEM-05, D-09 | Scale > precision error; equal ok; precision 0 and 39 error; negative scale error |
| UT-ITEM-06 | R-ITEM-06, D-09 | Max < Min error; Max null ok; Min 0 Max 0 error; Min negative error |
| UT-ITEM-07 | R-ITEM-07, D-09 | PII false clears PII and special category; masking rule kept only when protection treatment set |
| UT-ITEM-08 | R-ITEM-08, D-09 | PII true with both categories None error; either set ok |
| UT-ITEM-09 | R-ITEM-09 | Masking rule required when PII or treatment ≠ None; not otherwise |
| UT-ITEM-10 | R-ITEM-10 | External false clears unique |
| UT-ITEM-11 | R-ITEM-11 | DotNet/Ecma invalid regex error; catastrophic regex times out cleanly; Sql/Other not validated; example not matching is a warning |
| UT-ITEM-12 | R-ITEM-12, D-08 | Blank schedule inherits object's current revision schedule at creation; explicit kept; later object change does not overwrite; none ⇒ null |
| UT-ITEM-13 | R-ITEM-13 | Length only when type HasLength; precision/scale only when HasPrecisionScale; min/max/unit only for Integer/Decimal; names like `point`, `interval`, `datetime2` never misclassified; unmapped type permits fields with warning and blocks approval; changing type with inapplicable values flags error |
| UT-ITEM-14 | R-ITEM-14 | LastReviewedOn today ok, tomorrow error (IClock) |
| UT-ITEM-15 | R-ITEM-15 | Min ≤ Max numeric incl. decimals/negatives; non-numeric text error |
| UT-ITEM-16 | R-ITEM-16 | Move item: conflict in target error |
| UT-ITEM-17 | R-ITEM-17 | Edit rejected in Proposed, on Approved current revision, on Superseded, on Deprecated/Retired record; allowed on Draft working revision |
| UT-ITEM-18 | R-ITEM-18 | Special category ≠ None forces PII true; approval blocked without approval reference; present ⇒ ok; items flagged |
| UT-ITEM-19 | R-ITEM-19 | Classification required to propose; inactive level rejected |
| UT-ITEM-20 | R-ITEM-20 | Inactive retention schedule rejected; review frequency bounds 1..60 |
| UT-ITEM-21 | R-ITEM-21 | Platform optional; inactive or missing platform rejected; platform-specific data type must match the field's platform; logical types fit any platform |
| UT-OBJ-01..05 | R-OBJ-01..05 | Name required/unique/case-insens.; type set; schedule active and frequency bounds; delete only never-approved and cascade list; display name never throws with null relations (D-13) |
| UT-OWN-01..02 | R-OWN-01/02 | Approve blocked without Owner; steward missing is warning; External requires name and email; duplicate principal rejected |
| UT-DOM-01 | R-DOM-01 | Sibling uniqueness, cycle, depth 6 rejected, delete with objects blocked |
| UT-GLO-01 | R-GLO-01 | Unique name; in use ⇒ deactivate only |
| UT-CAT-01 | R-CAT-01 | In-use catalogue entries cannot be deleted; classification/retention change requires approval reference; change note required |
| UT-REV-01 | R-LIFE-07 | Revise copies content and item rules; current stays Approved; new revision number monotonic |
| UT-REV-02 | R-LIFE-07 | Second Revise while a working revision exists rejected |
| UT-REV-03 | R-LIFE-07 | Approving revision N+1 supersedes N (retained, SupersededUtc set); only one current |
| UT-REV-04 | R-VIEW-01 | "Current content" query returns Approved revision, never the Draft; never-approved record has no current content |
| UT-REV-05 | R-LIFE-02 | Direct update of an Approved or Superseded revision rejected at domain level (and see AT-ARCH-12) |
| UT-REV-06 | R-VIEW-02 | Revision comparison returns changed fields between any two revisions |
| UT-LIFE-01 | R-LIFE-01 | Full transition table for revision states and lifecycle status: allowed pass, every other pair rejected |
| UT-LIFE-02 | R-LIFE-02, D-10 | Editability per state |
| UT-LIFE-03 | R-LIFE-03 | Reason required/not required per transition (reject, deprecate, retire, reinstate, revise summary) |
| UT-LIFE-04 | R-LIFE-04 | Propose blocked when the revision fails validation; retire object retires items |
| UT-LIFE-05 | R-LIFE-05 | Approver who contributed (any edit, at any time) rejected; different user ok; user with Steward+Approver roles who edited rejected; three-editor case |
| UT-LIFE-06 | R-LIFE-06 | Every transition produces StatusChange |
| UT-LIFE-07 | R-LIFE-07 | See UT-REV-01..03 |
| UT-LIFE-08 | R-LIFE-08 | Item approval blocked when object Deprecated/Retired |
| UT-LIFE-09 | R-LIFE-09 | Review due = approval date + frequency; attestation updates LastReviewedOn and due date without a new revision; overdue detection |
| UT-LIFE-10 | R-LIFE-10 | Deprecate/Retire blocked with a Proposed revision pending |
| UT-COMP-01 | R-COMP-01 | Self-composition rejected |
| UT-COMP-02 | R-COMP-02, D-11 | Direct, 2-step, 5-step cycles rejected with path; diamond allowed |
| UT-COMP-03 | R-COMP-03/04 | Role unique per parent; Min/Max rules |
| UT-COMP-04 | R-COMP-05, D-11 | Canonical list built from current Approved revisions, path tags, depth 10, no mutation (repeat call identical, entities unchanged), retired flagged, working projection substitutes Drafts |
| UT-COMP-05 | R-COMP-06 | Composition edits per object revision state |
| UT-REF-01 | R-REF-01/02 | List and key uniqueness incl. per-platform keys |
| UT-REF-02 | R-REF-03, D-12 | Generic with platform rejected; non-generic without platform rejected; flag change never silently clears fields |
| UT-REF-03 | R-REF-04 | Parent in another list, self, cycles rejected |
| UT-REF-04 | R-REF-05, D-12 | SelectionItems with null keys, empty list, ordering; never throws |
| UT-REF-05 | R-REF-06 | Delete blocked while in use |
| UT-DS-01 | R-DS-01, D-07 | Same table/column in two schemas, two environments, two platforms allowed; exact duplicate rejected; case-insensitive; empty string equals null |
| UT-DS-02 | R-DS-02 | API URL rules; database must not carry URL/method |
| UT-DS-03 | R-DS-03 | Size rules |
| UT-DS-04 | R-DS-04, D-13 | Null-safe display text |
| UT-MAP-01 | R-MAP-01/03 | Required fields; at least one source; default transformation; combine rule required for several sources |
| UT-MAP-02 | R-MAP-02 | Same source twice for same item/direction rejected; inbound and outbound to same source allowed |
| UT-MAP-03 | R-MAP-06 | Item-to-item lineage cycles rejected with path |
| UT-MAP-04 | R-MAP-04 | Corrections on approved items by Approver create note and audit; Steward rejected |
| UT-MAP-05 | R-MAP-07 | Impact analysis lists downstream dependents; deprecate without acknowledgement rejected |
| UT-MAP-06 | R-MAP-08 | Direction semantics Inbound/Outbound; lineage naming helper |
| UT-NOTE-01 | R-NOTE-01..03, D-22 | Length; author/time from services; client-supplied author ignored; immutability |
| UT-CLK-01 | R-AUD-05, D-21 | All timestamps use `IClock` |
| UT-DISP-01 | R-OBJ-05, D-13 | Display-name helpers with every null combination |
| UT-IMP-01 | R-IMP-01 | Each missing required header ⇒ header error before rows |
| UT-IMP-02 | R-IMP-03/04/08/11, D-03 | ReferenceTable, Status, SubObjectName applied or reported; unknown columns warned; catalogue names never auto-created |
| UT-IMP-03 | R-IMP-02/03, D-04 | 10 bad rows ⇒ 10 errors; nothing applied; SkipInvalidRows applies valid rows; malformed and missing-field rows are errors |
| UT-IMP-04 | R-IMP-05 | Duplicate keys; case/whitespace collapse |
| UT-IMP-05 | R-IMP-06, D-02 | CreateOnly existing error; Upsert updates; blank unchanged; `[clear]` nulls; no change ⇒ Unchanged |
| UT-IMP-06 | R-IMP-07 | Missing object error vs created when option on |
| UT-IMP-07 | R-IMP-09 | Status Draft ok, Approved error; Upsert on Approved item creates Draft revision with summary; Proposed pending ⇒ error; never approves |
| UT-IMP-08 | R-IMP-10 | Alias values: M/O/S, Y/N/true/false/1/0, unbounded/n/many/*; invalid lists allowed values |
| UT-IMP-09 | R-IMP-12 | Legacy cardinality forms; conflicting columns warning |
| UT-IMP-10 | R-IMP-18 | BOM/no BOM; delimiter `,` `;` tab; header off; invariant culture; ISO date |
| UT-IMP-11 | R-IMP-17, D-06 | Database rows incl. Description and environment/system/database/schema (defaults and per-row override); platform required; line numbers match |
| UT-IMP-12 | R-IMP-20 | Two columns mapping to one field error (for example `Type` and `Data Type`) |
| UT-IMP-13 | R-IMP-21 | Alias `Required` with Yes/No ⇒ Mandatory/Optional |
| UT-IMP-14 | R-IMP-22 | xlsx: first sheet/chosen sheet; formula cell error; `.xlsm` rejected; typed cells read correctly |
| UT-IMP-15 | R-IMP-04 | Ambiguous aliases (`Type`, `Key`, `Description`, `Object`, `Required`) produce warnings; table-driven over all aliases in CLAUDE.md section 6 |
| UT-IMP-16 | R-IMP-25 | Leading `'` before `= + - @ tab CR` removed and counted; other apostrophes untouched |
| UT-IMP-17 | R-IMP-26 | Legacy sensitivity mapping with warning; unknown level error |
| UT-IMP-18 | R-IMP-27/08 | Retention schedule by name; unknown error; days mismatch warning |
| UT-IMP-19 | R-IMP-08 | Data type resolution: catalogue name, platform-scoped name, ambiguity error, unmapped with option |
| UT-IMP-20 | R-IMP-24 | Same file hash previously imported ⇒ warning |
| UT-IMP-21 | FsCheck | Property: parse(export(rows)) = rows for random text including quotes, commas, newlines, leading `=+-@`, unicode |
| UT-EXP-01 | R-SEC-06, R-EXP-02 | CSV text cells starting `= + - @ tab CR` prefixed; plain numbers in numeric/date columns raw; xlsx writes strings as typed strings without prefix; round-trip with UT-IMP-16 |
| UT-API-01 | R-API-02/03 | ETag from row version; If-Match mismatch ⇒ 412; paging bounds (page size ≤ 200) |

### 4.2 Integration tests (IT)

| ID | Rule / Reg | Minimum cases |
|---|---|---|
| IT-DB-01 | Schema | Migrations apply to empty DB and upgrade previous release; no pending model changes; collation as specified |
| IT-DB-02 | R-DS-01, D-07 | Identity-hash unique index: exact duplicate rejected by DB; soft-deleted duplicate allowed; different schema/environment/platform allowed |
| IT-DB-03 | R-ITEM-05..10, 18 | CHECK constraints reject direct SQL inserts that violate rules |
| IT-DB-04 | Concurrency | Stale `RowVersion` update fails with conflict |
| IT-DB-05 | Soft delete | Query filter hides deleted; restore; cascade; uniqueness on restore |
| IT-DB-06 | R-LIFE-07 | Filtered unique index: one working revision per header; one current revision |
| IT-DB-07 | ADR-KEY | Key strategy ADR benchmark: insert 1M rows, fragmentation within agreed threshold (P0) |
| IT-REV-01 | R-VIEW-01 | Queries for lists, search, canonical view and API use current Approved revision; Draft changes invisible to Reader until approved |
| IT-VIEW-01 | R-VIEW-01, R-EXP-02 | Never-approved records excluded from Reader/Integration/consumer exports; shown to Steward with badge |
| IT-AUD-01 | R-AUD-01/02 | Insert/update/delete/restore each write one audit row with field-level old/new for headers, revisions, notes, rules, mappings, ownership, catalogues; no-op save writes none; rollback writes none |
| IT-AUD-02 | R-AUD-03 | App DB login cannot update/delete `AuditLog` |
| IT-AUD-03 | R-AUD-04 | Import changes carry ImportRunId; transitions carry reason |
| IT-AUD-04 | R-AUD-07 | Hash chain verifies; tampering with a row or deleting a row is detected by the verification job and raises an alert |
| IT-AUD-05 | R-AUD-06 | Retention job purges soft-deleted rows and pseudonymises actors after configured periods; job audited; no data purged earlier |
| IT-IMP-01 | R-IMP-06/16, D-02 | Upsert twice ⇒ second run all Unchanged; update path changes only supplied columns |
| IT-IMP-02 | R-IMP-01..11, D-03 | Full file with every column ⇒ DB state matches, incl. reference list, glossary term, classification, retention schedule |
| IT-IMP-03 | R-IMP-19, D-01 | Two concurrent imports with different files ⇒ independent counts/errors; third run starts at zero |
| IT-IMP-04 | R-IMP-13, D-05 | Dry run: row counts in all tables unchanged, no audit rows, report identical to real run; ImportRun DryRunOnly |
| IT-IMP-05 | R-IMP-17, D-06 | Database import upsert; second run Unchanged; Description stored; same table in second schema/platform creates new rows |
| IT-IMP-06 | R-IMP-14 | Forced failure at row N rolls back all prior rows |
| IT-IMP-07 | R-IMP-15 | Result report CSV content and line numbers |
| IT-IMP-08 | R-SEC-07 | Oversize, wrong extension, binary content, macro workbook rejected; nothing written under web root |
| IT-IMP-09 | R-NFR-02 | 10k-row import within threshold; log growth recorded (performance category) |
| IT-IMP-10 | R-IMP-09 | Import creating Draft revision on approved item leaves current revision visible and unchanged |
| IT-SEC-01 | R-SEC-03 | Matrix: for every service command and role (Reader, Steward, Approver, Admin, Integration, multi-role) assert allowed/denied exactly per plan.md 4.2 |
| IT-SEC-02 | R-SEC-01 | API contract: unauthenticated ⇒ 401, wrong role ⇒ 403 for every endpoint |
| IT-SEC-03 | R-SEC-02, D-16 | Principal without app role: 403, no cache row created, nothing readable; role removed in token ⇒ access lost on next request |
| IT-SEC-04 | R-SEC-04, D-15 | Release with dev identity or test auth handler enabled fails at startup; seed has no credentials |
| IT-SEC-05 | R-SEC-05, D-17 | Security headers; HTTP→HTTPS; disallowed Host rejected; anti-forgery enforced |
| IT-SEC-06 | R-SEC-08 | Role at sign-in and denials logged/audited |
| IT-SEC-07 | R-SEC-09 | Domain scoping on: steward outside the domain cannot edit/approve; descendants allowed; no-domain objects editable by any steward; off ⇒ not applied |
| IT-SEC-08 | R-SEC-10 | CSP header present, nonce-based, no `unsafe-eval`; Blazor pages still function (smoke) |
| IT-SEC-09 | R-SEC-12 | Rate limits trigger 429 on uploads/import/API at configured thresholds |
| IT-SEC-10 | R-SEC-01 | Admin cannot approve or edit content; Integration role read-only |
| IT-NOTE-01 | R-NOTE-02, D-22 | API ignores client-sent author/time |
| IT-LIFE-01 | R-LIFE-05/06 | Service flow with two users incl. contributor check and StatusChange/audit rows |
| IT-LIFE-02 | R-LIFE-09 | Attestation and review-due queue with fake clock |
| IT-API-01 | R-API-01 | OpenAPI snapshot; versioned routes |
| IT-API-02 | R-API-02 | ETag/If-Match round trip; stale ⇒ 412 problem details |
| IT-API-03 | R-API-03 | Paging/sort/filter contract on every collection |
| IT-API-04 | R-API-04 | RFC 9457 shape with rule ID |
| IT-API-05 | R-API-05 | Client-credentials token with DD.Integration reads; writes ⇒ 403; rate limited |
| IT-SRCH-01 | P7 | Full-text search incl. glossary synonyms; respects soft delete, role, current revision |
| IT-RPT-01..07 | P7 | PII/special-category inventory; CDE without owner or rule; mandatory without description; items without mapping; review due; no-domain objects; unmapped types |
| IT-MIG-01..03 | P8 | Counts reconcile; rejected rows reported; idempotent re-run; full automated field-checksum comparison against the source |

### 4.3 Architecture and hygiene tests (AT)

| ID | Check | Reg |
|---|---|---|
| AT-ARCH-01 | No `static` mutable fields/properties in any layer (allow-list for constants/loggers) | D-01 |
| AT-ARCH-02 | Requirement alignment logic exists in exactly one method | D-14 |
| AT-ARCH-03 | No code path creates users with default or empty passwords; no password fields in schema; no in-app role assignment | D-15 |
| AT-ARCH-04 | Secret scan (gitleaks or equivalent) clean; `appsettings*.json` contain no keys | D-17 |
| AT-ARCH-05 | No unused project references/packages; no commented-out code blocks over 5 lines; no DevExpress or other commercial UI package | D-19 |
| AT-ARCH-06 | `DateTime.Now/UtcNow`, `DateTimeOffset.Now/UtcNow` banned outside `SystemClock` | D-21 |
| AT-ARCH-07 | Every Blazor page and API endpoint has an authorization policy; allow-anonymous list is exactly [health, login callback] | R-SEC-01 |
| AT-ARCH-08 | Layering: Domain has no references; Application references Domain only; Web uses Infrastructure only in the composition root | — |
| AT-ARCH-09 | One key strategy throughout, matching ADR-KEY (no mixed key types) | D-14 |
| AT-ARCH-10 | Rule-coverage: every R-xx ID in plan.md appears in at least one test name or trait | Principle 1 |
| AT-ARCH-11 | SBOM generated per build; dependency lock files present; vulnerability scan configured to fail on high/critical | R-SEC-11 |
| AT-ARCH-12 | No repository/EF code path updates an Approved or Superseded revision row (analyzer plus integration probe) | R-LIFE-02 |
| AT-ARCH-13 | No `AppUserRole`-style table or role-assignment endpoint exists | R-SEC-02 |

### 4.4 Component tests (CT)

| ID | Check |
|---|---|
| CT-ITEM-01 | Item form shows/hides length vs precision/scale vs min/max/unit by the selected data type (R-ITEM-13) |
| CT-ITEM-02 | PII toggle shows categories and masking rule; special category shows approval reference; messages (R-ITEM-08/09/18) |
| CT-ITEM-03 | Changing Requirement updates nullable/min/max immediately per the matrix (R-ITEM-03) |
| CT-ITEM-04 | External identifier toggle enables/disables unique flag (R-ITEM-10) |
| CT-ITEM-05 | Rule errors display rule ID and field-level message; form keeps entered values |
| CT-GRID-01 | Grid requests server paging/sort/filter; loading, empty, error states |
| CT-LIFE-01 | Action buttons per role and state; reason dialog required where specified; "Not yet approved" badge; working revision banner |
| CT-REV-01 | Revision history and comparison view |
| CT-IMP-01 | Import wizard options (including xlsx, environment/schema defaults), dry-run default on, report rendering, error download |

### 4.5 Rules covered under grouped IDs or by non-code evidence

Rules referenced above only through ranges or acceptance evidence. Each must still carry its own rule-ID trait in the named test (AT-ARCH-10 enforces this).

| Rule | Covered by |
|---|---|
| R-AUD-02 | IT-AUD-01 |
| R-COMP-04 | UT-COMP-03 |
| R-EXP-01 | UT-EXP-01, UT-IMP-21, E2E-13 |
| R-IMP-11 | UT-IMP-02 |
| R-IMP-16 | IT-IMP-01, E2E-04 |
| R-IMP-23 | E2E-23 |
| R-MAP-03 | UT-MAP-01 |
| R-MAP-05 | E2E-12 |
| R-NFR-08, R-NFR-10 | NF-OBS-01, AC-P8-10, owner confirmation of service levels (V8) |
| R-OBJ-02, R-OBJ-03 | UT-OBJ-01..05 |
| R-OWN-02 | UT-OWN-01..02 |
| R-REF-02 | UT-REF-01 |
| R-SEC-13 | AC-P2-14 (documents and sign-off) |

---

## 5. Non-functional tests

| ID | Requirement | Method | Pass |
|---|---|---|---|
| NF-PERF-01 | R-NFR-01 | k6/NBomber on the large data set, 50 concurrent users, list/sort/filter | p95 < 2 s, errors < 0.1% |
| NF-PERF-02 | R-NFR-02, R-IMP-14 | Import 10 000 rows; record lock escalation and log growth | < 60 s, bounded memory |
| NF-PERF-03 | R-NFR-03 | Item detail load | p95 < 1 s |
| NF-A11Y-01 | R-NFR-04 | axe-core scan of every page in each role | Zero serious/critical |
| NF-A11Y-02 | R-NFR-04 | **Manual per-phase checklist**: keyboard-only walkthrough of the phase's E2E scenarios, screen-reader spot-check of new pages, focus order, error announcements, zoom 200% | Checklist signed in the phase record |
| NF-SEC-01 | R-SEC-xx | OWASP ZAP baseline; dependency vulnerability scan; header check | No high/critical; medium triaged by owner |
| NF-SEC-02 | ASVS L2 | `docs/asvs.md` reviewed **each phase** for the items relevant to the phase | All applicable items pass or accepted risk |
| NF-SEC-03 | R-SEC-10 | CSP regression and Blazor function test | Pass |
| NF-SEC-04 | P0 | Threat model (STRIDE) reviewed by Security; mitigations mapped to tests | Review recorded |
| NF-PRV-01 | F-10 | Privacy screening of the application itself reviewed by Privacy; retention values agreed (R-AUD-06) | Written outcome |
| NF-RES-01 | R-NFR-07 | Force server error and DB outage | Friendly page with correlation id; recovery without restart |
| NF-BCK-01 | R-NFR-06 | Backup/restore rehearsal | Restored copy passes smoke E2E; timings recorded |
| NF-DR-01 | R-NFR-09 | Disaster recovery rehearsal against RPO/RTO | Targets met or owner accepts variance |
| NF-BRW-01 | R-NFR-05 | Nightly E2E on Chromium, Firefox, Edge | Pass |
| NF-OBS-01 | R-NFR-07/10 | Correlation id UI → API → DB; no personal data in logs | Log scan clean |
| NF-SCL-01 | P0 spike | Two app instances behind a load balancer with SignalR (Azure SignalR Service or sticky sessions): circuits survive, no cross-user leakage | Pass; ADR recorded |

---

## 6. Acceptance criteria per phase

Each criterion has an ID, a statement the owner can verify, and the **evidence** that proves it.

### P0 — Foundations and de-risking

| ID | Criterion | Evidence |
|---|---|---|
| AC-P0-01 | Q1–Q7 and V1–V8 recorded as ADRs | `docs/adr` |
| AC-P0-02 | A fresh clone builds and tests with `dotnet build` and `dotnet test` with no manual steps | CI run + README executed by owner |
| AC-P0-03 | CI runs all stages in plan.md section 2 and fails when a stage fails (deliberate failure shown) | CI log |
| AC-P0-04 | Architecture tests AT-ARCH-01, 03, 04, 06, 08, 09, 11, 13 exist and pass, each shown failing against a deliberate violation | Test report + demo |
| AC-P0-05 | Integration harness starts SQL Server, applies migrations, resets data between tests | IT-DB-01 |
| AC-P0-06 | Playwright harness runs login-and-home smoke headless in CI, headed locally, with trace/video | E2E-00 artefacts |
| AC-P0-07 | Release start with dev identity or test auth handler enabled refuses to run | IT-SEC-04 |
| AC-P0-08 | Dependency register lists every package with licence; no commercial UI kit | `docs/dependencies.md`, AT-ARCH-05 |
| AC-P0-09 | Threat model (STRIDE) and privacy screening completed and reviewed by Security and Privacy; audit/import/soft-delete retention values agreed | NF-SEC-04, NF-PRV-01 |
| AC-P0-10 | Key strategy and collation decided from a benchmark (ADR-KEY) | IT-DB-07 |
| AC-P0-11 | Grid spike: 100 000-row server-paged MudBlazor grid meets NF-PERF-01 targets and passes axe; decision recorded (keep or replace) | ADR + report |
| AC-P0-12 | Scale-out spike passes; CSP works with Blazor Server | NF-SCL-01, IT-SEC-08 |
| AC-P0-13 | IaC deploys an empty environment from scratch; pipeline promotes Test → UAT with approval; migration bundle runs; rollback shown | Pipeline run + demo |

### P1 — Catalogues and core dictionary

| ID | Criterion | Evidence |
|---|---|---|
| AC-P1-01 | Platforms, domains, data types, classification levels, retention schedules, glossary terms, objects and items can be created, viewed, edited, listed and (where allowed) deactivated/soft-deleted through UI and API | E2E-02, E2E-15, E2E-22 |
| AC-P1-02 | Lists page server-side with sort, filter, search; 100 000-item data set stays responsive | NF-PERF-01 (preview run) |
| AC-P1-03 | All R-ITEM-01..20, R-OBJ, R-OWN, R-DOM, R-GLO, R-CAT rules pass their unit tests | UT-ITEM, UT-OBJ, UT-OWN, UT-DOM, UT-GLO, UT-CAT reports |
| AC-P1-04 | Same rules enforced by API and by DB constraints | IT-DB-02/03, IT-API-04 |
| AC-P1-05 | Item form shows/hides fields by data type and PII/special-category/external/requirement logic with immediate feedback | CT-ITEM-01..04, E2E-02 |
| AC-P1-06 | Rule errors show the rule ID and clear message beside the field | CT-ITEM-05, E2E-02 |
| AC-P1-07 | Two users editing the same record: second save refused with a clear conflict message, no data loss | IT-DB-04, E2E-07 |
| AC-P1-08 | Retention inheritance works (regression D-08) | UT-ITEM-12 |
| AC-P1-09 | Requirement alignment single-sourced with the documented matrix (D-14) | UT-ITEM-03, AT-ARCH-02 |
| AC-P1-10 | Display names never throw (D-13) | UT-DISP-01 |
| AC-P1-11 | Deleting a never-approved object soft-deletes items; restore re-checks uniqueness | UT-OBJ-04, IT-DB-05, E2E-15 |
| AC-P1-12 | Coverage gates met for Domain and Application | Coverage report |
| AC-P1-13 | Automated and manual accessibility checks pass | NF-A11Y-01/02 |
| AC-P1-14 | Owner reviews the item screen against CLAUDE.md section 5 and confirms no field or behaviour is missing (gaps logged and resolved) | Gap list in sign-off record |
| AC-P1-15 | Data profiling report of the existing data delivered (volumes, duplicates, nulls, orphans, status/owner/type/retention value inventories) and R-NFR-01 volume confirmed or updated | Report reviewed by owner |
| AC-P1-16 | Classification levels and retention schedules in use are either supplied by Security/Privacy or clearly labelled placeholders blocking non-synthetic data | Seed review, sign-off note |

### P2 — Security and audit

| ID | Criterion | Evidence |
|---|---|---|
| AC-P2-01 | Users sign in with Entra ID; roles come from app roles in the token; no passwords and no role-assignment screens exist | E2E-01, AT-ARCH-03/13 |
| AC-P2-02 | Roles Reader/Steward/Approver/Admin/Integration behave exactly per plan.md 4.2; Admin cannot approve or edit content | IT-SEC-01/10, E2E-08 |
| AC-P2-03 | No-role users get an access-denied page and no cache row (D-16); removing a role removes access on next request | IT-SEC-03, E2E-08 |
| AC-P2-04 | Every route/endpoint declares a policy | AT-ARCH-07, IT-SEC-02 |
| AC-P2-05 | Domain scoping works when enabled and has no effect when disabled | IT-SEC-07, E2E-08 |
| AC-P2-06 | Every create/update/delete/restore of any entity produces a field-level audit entry in the same transaction | IT-AUD-01, E2E-09 |
| AC-P2-07 | Audit page shows who/when/what changed, filterable; visible to Steward+ only | E2E-09 |
| AC-P2-08 | Audit rows cannot be altered by the app login; hash chain verification detects tampering | IT-AUD-02/04 |
| AC-P2-09 | No secrets in repo; Release refuses dev identity (D-15, D-17) | AT-ARCH-04, IT-SEC-04/05 |
| AC-P2-10 | Security headers, HTTPS/HSTS, anti-forgery, CSP, rate limiting, explicit allowed hosts verified | IT-SEC-05/08/09, NF-SEC-01 |
| AC-P2-11 | Timestamps UTC from the clock service (D-21) | UT-CLK-01, AT-ARCH-06 |
| AC-P2-12 | Server errors show a correlation id, not a stack trace | NF-RES-01, E2E-21 |
| AC-P2-13 | Retention jobs (soft-deleted purge, audit pseudonymisation) work and are audited | IT-AUD-05 |
| AC-P2-14 | Break-glass procedure and access-review procedure documented and agreed with Security | Documents + sign-off |
| AC-P2-15 | SBOM, lockfiles and vulnerability gate active; ASVS checklist for P0–P2 recorded | AT-ARCH-11, NF-SEC-02 |

### P3 — Lifecycle workflow

| ID | Criterion | Evidence |
|---|---|---|
| AC-P3-01 | Only the transitions in plan.md 4.1 are possible; others are refused with a rule message | UT-LIFE-01 |
| AC-P3-02 | Steward revises and proposes; Approver approves or rejects with a reason; each action recorded | E2E-03 |
| AC-P3-03 | An approver who contributed to a revision cannot approve it, whatever roles they hold | UT-LIFE-05, E2E-03 |
| AC-P3-04 | The approved revision stays visible and unchanged while a new Draft revision is prepared; approving supersedes it and keeps it in history | UT-REV-01..04, IT-REV-01, E2E-03 |
| AC-P3-05 | Approved and Superseded revisions cannot be modified by any route (D-10) | UT-REV-05, AT-ARCH-12 |
| AC-P3-06 | Revision history and comparison between any two revisions | UT-REV-06, CT-REV-01, E2E-03 |
| AC-P3-07 | Deprecate/retire/reinstate with reasons; blocked with a pending Proposed revision; retiring an object retires items; items cannot be approved under a deprecated/retired object | UT-LIFE-04/08/10, E2E-03 |
| AC-P3-08 | Status history (who, when, from→to, reason) on every record | IT-LIFE-01, E2E-03 |
| AC-P3-09 | Awaiting-approval queue lists Proposed revisions for Approvers only; reviews-due queue and attestation work | UT-LIFE-09, IT-LIFE-02, E2E-03 |
| AC-P3-10 | Never-approved records are marked "Not yet approved" and excluded from consumer views and exports | IT-VIEW-01, E2E-03 |
| AC-P3-11 | Special-category items cannot be approved without Privacy approval reference | UT-ITEM-18, E2E-03 |
| AC-P3-12 | Only one lifecycle model exists (no parallel status concept) | AT-ARCH review, UT-LIFE-02 |
| AC-P3-13 | Accessibility (automated and manual), coverage and ASVS checks met | NF-A11Y-01/02, NF-SEC-02 |

### P4 — Structure and reference data

| ID | Criterion | Evidence |
|---|---|---|
| AC-P4-01 | Compositions can be created/edited; cycles rejected showing the path (D-11) | UT-COMP-02, E2E-10 |
| AC-P4-02 | Canonical list built from approved revisions shows own and child items with path tags, without altering data; working projection available to Steward+ | UT-COMP-04, E2E-10 |
| AC-P4-03 | Reference lists and values managed; generic vs platform-specific rules enforced; no silent field clearing (D-12) | UT-REF-02, E2E-11 |
| AC-P4-04 | SelectionItems never throws | UT-REF-04 |
| AC-P4-05 | In-use lists/values cannot be deleted | UT-REF-05, E2E-11 |
| AC-P4-06 | Items link to a reference list; values appear when viewing the item | E2E-11 |
| AC-P4-07 | Item notes author/time from the system; immutable; Admin delete audited | UT-NOTE-01, IT-NOTE-01, E2E-16 |
| AC-P4-08 | Item rules with controlled rule types (quality dimensions) added/edited on Draft revisions and copied on revise | E2E-16, UT-REV-01 |
| AC-P4-09 | Ownership (users, groups, external) managed; object cannot be approved without an Owner | UT-OWN-01/02, E2E-22 |
| AC-P4-10 | Audit covers compositions, lists, values, notes, rules, ownership | IT-AUD-01 |
| AC-P4-11 | Role matrix holds for new screens | IT-SEC-01 |
| AC-P4-12 | Owner confirms R-REF-03/04 semantics match intent | Sign-off note |
| AC-P4-13 | Trial migration into a throw-away environment executed; gaps and rejected-row categories reviewed with owner; resulting rule changes logged | Trial reconciliation report |
| AC-P4-14 | Accessibility, coverage and ASVS checks met | NF-A11Y-01/02, NF-SEC-02 |

### P5 — Sources and lineage

| ID | Criterion | Evidence |
|---|---|---|
| AC-P5-01 | Database and API sources can be created/edited with environment, system, database, schema; API requires a valid URL | UT-DS-02, E2E-12 |
| AC-P5-02 | The same table/column may exist in two schemas, environments or platforms; an exact duplicate is rejected (D-07) | UT-DS-01, IT-DB-02, E2E-12 |
| AC-P5-03 | Mappings link an item to one or more ordered sources with direction, transformation (default applied) and combine rule | UT-MAP-01, E2E-12 |
| AC-P5-04 | Duplicate source link for the same item and direction rejected | UT-MAP-02 |
| AC-P5-05 | Lineage view from item and from source, paged, upstream and downstream to depth 10 | E2E-12 |
| AC-P5-06 | Field-to-field lineage works and cycles are rejected | UT-MAP-03, E2E-12 |
| AC-P5-07 | Mapping notes behave as item notes | UT-NOTE-01 |
| AC-P5-08 | Corrections on approved items allowed for Approver only, audited, with a note | UT-MAP-04, E2E-12 |
| AC-P5-09 | Deprecating or retiring shows impact analysis and requires acknowledgement and reason | UT-MAP-05, E2E-24 |
| AC-P5-10 | Display text null-safe | UT-DS-04 |
| AC-P5-11 | Audit and roles hold for all new screens | IT-AUD-01, IT-SEC-01 |
| AC-P5-12 | Accessibility, coverage and ASVS checks met | NF-A11Y-01/02, NF-SEC-02 |

### P6 — Import and export

| ID | Criterion | Evidence |
|---|---|---|
| AC-P6-01 | Every header alias in CLAUDE.md section 6 is accepted (table-driven) and ambiguous aliases warn | UT-IMP-15, `valid_aliases.csv` |
| AC-P6-02 | Required header columns checked before rows | UT-IMP-01 |
| AC-P6-03 | A file with many bad rows reports **all** errors with file line numbers and applies nothing (D-04) | UT-IMP-03, E2E-05 |
| AC-P6-04 | Malformed/missing-field rows are errors; two columns for one field is an error | UT-IMP-03/12 |
| AC-P6-05 | Upsert updates; CreateOnly refuses existing; blank vs `[clear]` semantics (D-02) | UT-IMP-05, IT-IMP-01, E2E-04 |
| AC-P6-06 | Re-importing the same file changes nothing and warns that the file was imported before | IT-IMP-01, UT-IMP-20, E2E-04 |
| AC-P6-07 | ReferenceTable, Status, SubObjectName, glossary, classification, retention, type columns applied or reported (D-03) | UT-IMP-02/17/18/19, IT-IMP-02 |
| AC-P6-08 | Dry run changes nothing and shows the same report as a real run (D-05) | IT-IMP-04, E2E-05 |
| AC-P6-09 | Result messages truthful; no crash with zero errors (D-06) | E2E-05, E2E-06 |
| AC-P6-10 | Database/API import upserts, stores Description, supports same table in different schemas/environments/platforms (D-06/D-07) | IT-IMP-05, E2E-06 |
| AC-P6-11 | Simultaneous imports do not interfere (D-01) | IT-IMP-03, E2E-20, AT-ARCH-01 |
| AC-P6-12 | Run failure rolls back everything | IT-IMP-06 |
| AC-P6-13 | Import history lists runs with counts; error report downloadable as CSV | E2E-05 |
| AC-P6-14 | Export CSV/JSON/Excel honours filters, round-trips, and neutralises formula injection without altering negative numbers | UT-EXP-01, UT-IMP-16/21, E2E-13 |
| AC-P6-15 | 10 000-row import under 60 s | NF-PERF-02 |
| AC-P6-16 | Upload limits, type checks (including macro workbooks) enforced; no files stored | IT-IMP-08 |
| AC-P6-17 | Excel import and downloadable template (CSV and xlsx) work; formula cells rejected | UT-IMP-14, E2E-23 |
| AC-P6-18 | Import never approves; on an approved item it creates a Draft revision while the current revision stays visible | UT-IMP-07, IT-IMP-10, E2E-04 |
| AC-P6-19 | API versioning, ETag/If-Match, paging contract, problem details, rate limits and integration role verified | IT-API-01..05, IT-SEC-09 |
| AC-P6-20 | Accessibility, coverage, ASVS checks met; mutation score ≥ 80% on Domain/Application | NF-A11Y-01/02, NF-SEC-02, Stryker report |

### P7 — Search and reporting

| ID | Criterion | Evidence |
|---|---|---|
| AC-P7-01 | Global search finds objects and items by name, label, canonical name, description and glossary synonyms; exact matches first; current revision only; respects role | IT-SRCH-01, E2E-14 |
| AC-P7-02 | PII and special-category inventory lists items with classification, treatment, retention | IT-RPT-01, E2E-14 |
| AC-P7-03 | Critical data elements without owner or rule; mandatory without description; items without mapping; objects without domain; unmapped types | IT-RPT-02..04, IT-RPT-06/07 |
| AC-P7-04 | Review-due report uses next-review dates | IT-RPT-05, E2E-14 |
| AC-P7-05 | Reports export safely | UT-EXP-01 |
| AC-P7-06 | Performance and accessibility gates met | NF-PERF-01, NF-A11Y-01/02 |
| AC-P7-07 | ASVS checklist for P3–P7 recorded | NF-SEC-02 |

### P8 — Migration, hardening, UAT, cut-over

| ID | Criterion | Evidence |
|---|---|---|
| AC-P8-01 | Migration tool loads existing data into Test; reconciliation report shows source vs target counts per table and every rejected row with reason | IT-MIG-01..03, E2E-18 |
| AC-P8-02 | Soft-deleted rows excluded; values mapped as documented (status, generic flag, cardinality, classification, owners, types, retention, direction) | Reconciliation review by owner |
| AC-P8-03 | Migration is re-runnable without duplicates | IT-MIG-03 |
| AC-P8-04 | Automated field-checksum comparison passes for all migrated records; owner additionally spot-checks 25 risk-weighted items | Checksum report + signed sheet |
| AC-P8-05 | Full E2E suite (E2E-00…E2E-24) passes on Chromium, Firefox, Edge | Nightly report |
| AC-P8-06 | Performance targets met on the large data set | NF-PERF-01..03 |
| AC-P8-07 | Security review: ZAP baseline, dependency scan, ASVS complete, penetration test or equivalent by Security; no high/critical open | NF-SEC-01/02 |
| AC-P8-08 | Final Privacy review; confirmation of what data may be held (Q7) and of classification/retention contents | Written confirmation |
| AC-P8-09 | Accessibility audit passes (automated + manual) | NF-A11Y-01/02 |
| AC-P8-10 | Backup/restore and disaster-recovery rehearsals succeed against agreed RPO/RTO | NF-BCK-01, NF-DR-01 |
| AC-P8-11 | Monitoring, alerts and runbook exercised once; audit-chain verification alert tested | Runbook + alert test |
| AC-P8-12 | UAT: owner and nominated users execute section 7 scripts with zero open Sev1/Sev2 and an agreed Sev3 list | UAT record |
| AC-P8-13 | Cut-over and rollback rehearsals completed; go/no-go recorded | Rehearsal log |
| AC-P8-14 | Earlier application set read-only/retained per agreed period; no DevExpress packages or licences in the new solution | AT-ARCH-05 |

---

## 7. End-to-end tests

Executed automatically with Playwright against the Test environment and **also used as the manual UAT script**. Each scenario creates uniquely named data. Role shorthand: **R**eader, **S**teward (`steward.test`, `steward2.test`), **A**pprover (`approver.test`, `approver2.test`), **Ad**min.

| ID | Phase | Scenario |
|---|---|---|
| E2E-00 | P0 | Smoke |
| E2E-01 | P2 | Sign-in with Entra roles |
| E2E-02 | P1 | Create object and field with conditional rules |
| E2E-03 | P3 | Revisions, four-eyes and lifecycle |
| E2E-04 | P6 | Dictionary import: create, idempotent upsert, revision on approved item |
| E2E-05 | P6 | Dry run and error report |
| E2E-06 | P6 | Database import and lineage |
| E2E-07 | P1 | Concurrency conflict |
| E2E-08 | P2 | Roles, domain scoping and access control |
| E2E-09 | P2 | Audit history and integrity |
| E2E-10 | P4 | Composition, cycle protection, canonical view |
| E2E-11 | P4 | Reference lists and values |
| E2E-12 | P5 | Sources, mappings, lineage |
| E2E-13 | P6 | Export, round trip, formula safety |
| E2E-14 | P7 | Search and reports |
| E2E-15 | P1 | Soft delete and restore |
| E2E-16 | P4 | Notes and item rules |
| E2E-17 | all | Accessibility sweep |
| E2E-18 | P8 | Migration reconciliation |
| E2E-19 | P8 | Golden path (full journey) |
| E2E-20 | P6 | Concurrent imports isolation |
| E2E-21 | P2 | Error handling |
| E2E-22 | P1/P4 | Catalogues, domains, glossary and ownership |
| E2E-23 | P6 | Excel import and template |
| E2E-24 | P5 | Impact analysis before deprecation |

### E2E-00 Smoke (P0)
1. Open the app as `steward.test`. Expect: home loads, user name shown, health endpoint Healthy, no console errors.

### E2E-01 Sign-in with Entra roles (P2)
1. Open the app unauthenticated. Expect: redirect to Entra sign-in (test tenant or test handler); no local password form.
2. Sign in as `steward.test`. Expect: landing page shows display name and role "Steward" (from the token).
3. Sign out. Expect: session ended; Back does not show protected data.

### E2E-02 Create object and field with conditional rules (P1)
Given S is signed in and catalogues exist (data types, placeholder classification, retention schedule "CustomerData-7Years").
1. Create platform "SQLServer-e2e". Expect: in list.
2. Create object "Customer-e2e", type MasterData, domain Finance, retention schedule "CustomerData-7Years". Expect: revision 1 Draft.
3. Add item `BillingCity`, label "Billing City", type `nvarchar`. Expect: FieldLength visible; precision, scale, min, max, unit hidden. Retention schedule pre-filled from the object (R-ITEM-12).
4. Change type to `decimal`. Expect: length hidden; precision/scale/min/max/unit shown. Change type to `point`. Expect: not treated as numeric.
5. Precision 5, Scale 6, save. Expect: R-ITEM-05 error beside Scale; nothing saved. Fix scale to 2.
6. Requirement Mandatory. Expect immediately: Nullable off, Min Occurs ≥ 1. Max Occurs 0 ⇒ R-ITEM-06 error. Requirement Optional with Nullable off and no default ⇒ matrix error; add a default value ⇒ ok. Requirement Suppressed ⇒ nullable forced on.
7. Tick Contains PII with category None, save ⇒ R-ITEM-08. Choose Address, masking blank ⇒ R-ITEM-09. Enter "Hash", set protection treatment Hashed, save OK.
8. Untick PII. Expect: category reset to None; masking rule retained only if treatment is not None.
9. Choose special category Health. Expect: PII forced on; approval reference field appears (needed before approval).
10. Create second item `BillingCity` in the same object ⇒ R-ITEM-02. Same name in another object succeeds.
11. Pattern `[` with dialect Ecma ⇒ R-ITEM-11 error; dialect Other ⇒ saved. Example not matching a valid pattern ⇒ warning only.
12. Tick External Identifier ⇒ "External Id Unique" enabled; untick ⇒ disabled and cleared.
13. Enter unmapped type text. Expect: allowed with warning; "needs mapping" flag shown.

### E2E-03 Revisions, four-eyes and lifecycle (P3)
Given S1=`steward.test`, A1=`approver.test`, A2=`approver2.test`, M=`multi.test` (Steward+Approver); item revision 1 Draft last edited by S1 with classification set and an object Owner present.
1. S1 proposes. Expect: Proposed; read-only; StatusChange visible; item shows "Not yet approved" to Steward, invisible to Reader.
2. S1 tries to approve. Expect: no Approve action; API returns 403.
3. A1 opens "Awaiting approval", rejects with empty reason ⇒ error; with reason ⇒ back to Draft, reason shown.
4. M edits the Draft then proposes; M tries to approve ⇒ refused (contributor, R-LIFE-05) even though M holds Approver.
5. A2 approves. Expect: revision 1 Approved and current; Reader now sees the item; fields read-only for everyone (Admin included).
6. S1 clicks Revise with empty change summary ⇒ error; with summary ⇒ Draft revision 2 created. Expect: Reader and consumers still see revision 1 unchanged; S1 edits the label; A1 attempts a second Revise ⇒ refused (one working revision).
7. S1 proposes revision 2; A1 approves (A1 never edited). Expect: revision 2 current, revision 1 Superseded and visible in history; comparison view shows the label change.
8. Special category: set Health without approval reference, propose, A1 approves ⇒ refused (R-ITEM-18); add reference ⇒ approved.
9. Set review frequency 6 months, approve; fake clock +7 months. Expect: item in "Reviews due"; S attests ⇒ LastReviewedOn updated, next due recomputed, no new revision.
10. A1 deprecates with empty reason ⇒ error; with reason ⇒ Deprecated (revision unchanged). Attempt Revise on Deprecated ⇒ refused. A1 reinstates with reason ⇒ Active. Deprecate again, then retire with reason ⇒ terminal.
11. Retire an object ⇒ all its items become Retired in the same action. Attempt to approve an item whose object is Deprecated ⇒ R-LIFE-08.
12. Item history shows every transition (user, UTC time shown local, reason) and every revision.
13. Attempt to PUT directly to the API against the Approved revision ⇒ refused (R-LIFE-02).

### E2E-04 Dictionary import: create, upsert, revision on approved item (P6)
Given S signed in; file `valid_aliases.csv` (30 rows, 3 objects, aliases from CLAUDE.md section 6).
1. Import CreateOnly, CreateMissingObjects on, dry run on. Expect: "30 would be created, 0 errors"; counts unchanged.
2. Run for real. Expect: "30 created"; items Draft revision 1; objects created Draft; reference list, glossary term, classification, retention schedule links applied.
3. Same file again CreateOnly. Expect: 30 errors "already exists"; warning that the same file was imported before; nothing changed.
4. Upsert. Expect: 30 unchanged.
5. Change a label, blank another cell, put `[clear]` in a third. Upsert. Expect: 1 updated; blank unchanged; `[clear]` nulls.
6. Approve one imported item (A, with S not contributor ⇒ use another steward's import). Upsert a changed label for it. Expect: new Draft revision created "Import <run id>", current revision still visible unchanged; propose it as Proposed then re-import ⇒ row error.
7. File with `Status=Approved` ⇒ row error R-IMP-09.
8. Import history shows runs, counts, file hash; audit rows carry the run id.

### E2E-05 Dry run and error report (P6)
Given `bad_rows.csv` (missing FieldName, invalid Requirement, invalid enum, scale > precision, duplicate key, unknown object, unknown retention schedule, unknown data type, bad boolean, malformed quote, extra columns, unknown header, duplicate target columns, ambiguous alias).
1. Upload with dry run on. Expect: **every** problem listed with file line number; summary Failed; nothing applied.
2. Download error report CSV. Expect: same rows; formula-neutralised.
3. Run for real without SkipInvalidRows ⇒ failure, zero rows written.
4. With SkipInvalidRows ⇒ valid rows applied; invalid reported Skipped; outcome says "completed with errors".
5. `malformed.csv` ⇒ errors reported, not ignored.
6. Zero-error file dry run ⇒ no crash; "0 errors".
7. 25 MB file, `.exe` renamed `.csv`, `.xlsm` ⇒ rejected.

### E2E-06 Database import and lineage (P6, needs P5)
1. Import `database_valid.csv` for SQLServer-e2e, environment Production, database Sales, schema dbo (dry run then real). Expect: sources created with Description, sizes.
2. Import for schema `reporting`. Expect: new rows (same table/column names allowed). Import for platform SAP-e2e likewise.
3. Re-import SQLServer dbo file ⇒ all Unchanged.
4. `database_bad.csv` ⇒ all errors listed; no crash on zero- or multi-error reports.
5. Map an item to an imported source; open lineage from the source ⇒ item shown with environment and schema.

### E2E-07 Concurrency conflict (P1)
1. S1 and S2 open the same Draft item. S1 saves a label change; S2 saves a description change.
2. Expect: S2 refused with conflict message offering reload; nothing lost; after reload S2's re-edit saves. Repeat through the API with a stale ETag ⇒ 412.

### E2E-08 Roles, domain scoping and access control (P2)
For `reader.test`, `steward.test`, `approver.test`, `admin.test`, `integration.test`, `multi.test`, `unknown.test`:
1. Open each main area and attempt one create, edit, approve, import, export, catalogue change. Expect: allowed/denied exactly per plan.md 4.2; denied actions hidden in the UI and refused when the API is called directly. Admin cannot approve or edit content; Integration can only read through the API.
2. `unknown.test`: access-denied page; no cache row created (Admin sees no new user).
3. Remove a role in the Entra test group; the user loses access on next request. Role changes are done only in Entra: the app has no role screen.
4. Switch domain scoping on. `domain.steward.test` edits a Finance object (allowed), tries an HR object (refused), edits an object with no domain (allowed) and sees it in the "no domain" report. Switch off ⇒ HR allowed.
5. Role at sign-in and denials appear in audit/logs.

### E2E-09 Audit history and integrity (P2)
1. S edits three fields in two saves. Expect: two audit entries with field-level old→new, user, UTC time.
2. A save with no change ⇒ no audit entry. Soft delete and restore ⇒ separate entries.
3. Reader opens audit ⇒ denied; Steward allowed; filters by entity, user, date work.
4. Test-only fault injection alters an audit row in the database; run the verification job. Expect: mismatch alert naming the sequence.

### E2E-10 Composition, cycle protection, canonical view (P4)
1. Objects Customer, Address, Country (all with approved revisions and items). Compose Customer→Address (role "Billing", 0..1), Address→Country (role "Country", 1..1).
2. Customer canonical list shows own items, Address items tagged "Customer.Billing", Country items "Customer.Billing.Country".
3. Country→Customer ⇒ rejected with path "Customer → Address → Country → Customer". Customer→Customer ⇒ R-COMP-01.
4. Second composition Customer→Address role "Shipping" ⇒ both tagged; page opened twice gives identical results; no writes in audit.
5. Edit an Address item to Draft revision (unapproved): Reader's canonical list still shows the approved content; Steward's "working" projection shows the Draft.

### E2E-11 Reference lists and values (P4)
1. Create list "Country-e2e"; generic values GB, US; platform-specific "UK" for Salesforce with parent GB.
2. Non-generic without platform ⇒ R-REF-03; generic with platform ⇒ error.
3. Parent in another list; self-parent ⇒ R-REF-04.
4. API call with a null key ⇒ rejected; list page and `SelectionItems` never error.
5. Link an item to the list; values visible on the item. Delete the list ⇒ blocked (R-REF-06).

### E2E-12 Sources, mappings, lineage (P5)
1. Source `Customers.City` on SQLServer-e2e Production dbo, then same table/column in schema `reporting` and in environment UAT and on Salesforce-e2e ⇒ all accepted. Exact duplicate ⇒ R-DS-01.
2. API source with URL `ftp://x` ⇒ R-DS-02; `https://api.example.test/customers` ok.
3. Inbound mapping for `BillingCity` with two ordered sources and a combine rule; with two sources and no combine rule ⇒ error. Default transformation text shown. Same source twice ⇒ R-MAP-02; same source Outbound ⇒ allowed.
4. Item-to-item lineage from `Account.City` to `BillingCity`; reverse link ⇒ cycle rejected with path.
5. Lineage from item: both directions listed; from source: item listed; 60 mappings page correctly; upstream/downstream traversal to depth 10.
6. Approver adds a correction mapping on an Approved item ⇒ allowed, audited, note added; Steward refused.

### E2E-13 Export, round trip, formula safety (P6)
1. Create items: label `=HYPERLINK("http://x","click")`, a text MinValue "-5", a text description "-- note", and a numeric item with MinValue -5. Export CSV. Expect: the formula label begins with `'`; "-5" in numeric context raw; "-- note" prefixed.
2. Filter by object; export CSV, JSON, Excel. Expect: only filtered rows; same rows in all three; xlsx stores the formula label as a string cell.
3. Re-import the CSV with Upsert. Expect: all rows Unchanged; report notes the count of un-neutralised cells.
4. Reader exports ⇒ allowed; only approved content.

### E2E-14 Search and reports (P7)
1. Search for a term in a label, canonical name, description and a glossary synonym. Expect: matches with highlighted fields; exact name first.
2. Soft-deleted and never-approved items excluded for Reader; Steward sees never-approved flagged.
3. PII/special-category inventory shows exactly the PII items created, with classification, treatment, retention.
4. Review-due (fake clock), items without mapping, mandatory without description, CDE without owner or rule, objects without domain, unmapped data types: seeded cases appear.

### E2E-15 Soft delete and restore (P1)
1. Delete a never-approved object with 3 items. Expect: object and items disappear; audit shows deletes.
2. Delete an object with an approved revision ⇒ refused (R-OBJ-04); deprecate/retire is the route.
3. Create a new object with the deleted name ⇒ allowed. Restore the old one ⇒ refused with name conflict; rename resolves.

### E2E-16 Notes and item rules (P4)
1. Add a note. Expect: author = signed-in user, time now; no author field on the form.
2. Edit/delete note as Steward ⇒ no controls; API refuses. Admin deletes ⇒ allowed, audited.
3. Add item rule with a quality-dimension type; edit on Draft. Revise the item ⇒ the rule is copied to the new revision; on an Approved revision the rule is read-only.
4. Add a note on a Retired item ⇒ refused (R-NOTE-03).

### E2E-17 Accessibility sweep (all phases, nightly + manual per phase)
1. axe-core on every page in every role ⇒ zero serious/critical.
2. Keyboard-only run of the phase's scenarios; screen-reader spot-check of new pages; 200% zoom; error announcements. Record in the phase record (NF-A11Y-02).

### E2E-18 Migration reconciliation (P8)
1. Run the migration tool on a copy of the previous database into Test. Expect: counts match excluding soft-deleted; each approved item has an Approved revision 1.
2. Re-run ⇒ no duplicates, all Unchanged.
3. Automated field-checksum comparison passes; owner spot-checks 25 risk-weighted items against the mapping document.
4. Rejected-rows and clean-up lists (free-text owners, unmapped types, unmatched retention) reviewed; each has an approved resolution.

### E2E-19 Golden path (P8)
One uninterrupted journey: 1. Entra roles granted for Steward and Approver. 2. Steward creates platforms, domain, object with owners; imports 200 fields (dry run first), fixes reported errors, imports for real. 3. Steward creates reference lists, links fields, composition; imports database metadata; maps fields. 4. Steward proposes object and items. 5. Approver (not a contributor) approves after reading notes and lineage. 6. Reader searches, views lineage and canonical list, exports CSV. 7. Steward revises a field; Reader still sees the approved version until Approver approves. 8. Approver deprecates a field after reviewing impact analysis. 9. Steward views audit; Admin runs integrity verification. Expect: every step succeeds with the documented messages, no console errors, everything audited.

### E2E-20 Concurrent imports isolation (P6)
1. S1 imports `bad_rows.csv` (dry run) and S2 imports `valid_small.csv` (real) at the same time.
2. Expect: S1's report shows only S1's errors; S2's shows only S2's counts; a third import starts from zero.

### E2E-21 Error handling (P2)
1. Trigger the test-only fault endpoint and a simulated DB outage. Expect: friendly error with correlation id; no stack trace; id finds the log entry; recovery when the DB returns.
2. Open a record deleted by another user ⇒ "not found" page.
3. Lose connectivity briefly (Blazor circuit). Expect: reconnect banner; form values preserved or user warned.

### E2E-22 Catalogues, domains, glossary and ownership (P1/P4)
1. Admin creates a data type `Currency-e2e` (Salesforce, Decimal, HasPrecisionScale), a domain "Finance > Billing", a retention schedule (needs approval reference), and a classification level change (needs approval reference). Without the reference ⇒ refused. Each change audited with a change note.
2. Steward creates glossary term "Billing City" and links it to an item; deleting an in-use term ⇒ blocked, deactivate works.
3. Steward adds ownership: Owner (Entra user), Steward (Entra group), Custodian (External with name and email). External without email ⇒ error; duplicate ⇒ error.
4. Deactivate an in-use data type ⇒ allowed; selecting it for new items ⇒ not offered; existing items keep it.
5. Domain tree: sibling duplicate ⇒ error; cycle ⇒ error; deleting a domain with objects ⇒ blocked.

### E2E-23 Excel import and template (P6)
1. Download the template. Expect: canonical headers, allowed-values sheet, example rows (CSV and xlsx).
2. Import `valid.xlsx` (dry run then real). Expect: same results as the CSV equivalent.
3. Import `xlsx_with_formula.xlsx` ⇒ row errors "formulas not allowed". Import `macro.xlsm` ⇒ rejected.
4. Import a sheet chosen by name; wrong sheet name ⇒ clear error.

### E2E-24 Impact analysis before deprecation (P5)
1. Item `BillingCity` has downstream lineage to two items and a source, and is referenced by a composition path. Approver starts Deprecate.
2. Expect: impact panel lists dependents; Deprecate disabled until the Approver acknowledges and gives a reason; after deprecation the dependents show a "depends on deprecated item" indicator.
3. Retire the object ⇒ impact panel lists all its items' dependents.

---

## 8. Defect handling and exit thresholds

| Severity | Definition | Gate rule |
|---|---|---|
| Sev1 | Data loss/corruption, security hole, cannot use a core function, audit missing or tamperable | Zero open to sign off any phase |
| Sev2 | Core function wrong or rule not enforced, workaround exists | Zero open at sign-off |
| Sev3 | Minor behaviour/usability defect | Listed and accepted by owner, fixed by next phase |
| Sev4 | Cosmetic | Backlog |

- Every defect gets a test that fails before the fix and passes after; it joins the regression suite.
- A defect in a signed-off phase reopens that phase's affected criteria.
- A data leak, security incident or harmful output must be reported to the ESC Portal immediately.

## 9. Sign-off protocol

At the end of each phase Claude provides: test report (unit/integration/component/architecture/E2E), coverage report, E2E videos/traces, accessibility report **and manual checklist**, ASVS checklist update, threat-model delta, list of open defects by severity, updated plan.md change log, and a demo. The owner then completes the record. The next phase starts only after "Accepted" is recorded.

```
Phase:            P_
Build/commit:     ________
Date:             ________
Environment:      Test / UAT

Acceptance criteria (tick each from section 6):
  AC-P_-01 [ ]  AC-P_-02 [ ]  ...
E2E scenarios executed (IDs, pass/fail, run by): ________
Manual accessibility checklist (NF-A11Y-02) done: [ ] by ________
ASVS items reviewed for this phase (NF-SEC-02): [ ]
Privacy/Security review items outstanding: ________
Open defects:     Sev1 __  Sev2 __  Sev3 __ (listed and accepted: Y/N)
Changes to scope or rules approved during phase: ________

Decision:  [ ] Accepted   [ ] Accepted with conditions (list)   [ ] Rejected
Owner name / signature / date: ________
```

Conditions in "Accepted with conditions" become the first work items of the next phase and are re-tested at its gate.

## 10. Recommended Next Step

Review the E2E scenarios in section 7 with the people who will use the system day to day (they double as the UAT script), confirm the external inputs (classification scheme, retention schedules, special-category approval route), and authorise P0 once the tooling question is resolved.
