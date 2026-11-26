# Versioned test suites — Stage A design spec

Date: 2026-11-08 · Status: **Revision 4, awaiting board approval (short check OLY-14, R1 fixed in OLY-15)** · Stage A step 1 of 6

## Revision 4 changelog

The short check of Revision 3 (OLY-14) found one blocking item. Revision 4 (OLY-15) changes only what is
listed here; everything else is as in Revision 3.

| Item | What changed | Where |
|---|---|---|
| R1 (blocking) N2 must hold in code | Until Step 5, `DatabaseSchema.EnsureCreated(bool includeSuites)` defaults to **false**, so the existing callers (`App.axaml.cs:89`, `BackupService.cs:408`, `Models/EquipmentManager.cs:184` via `createTables` / `TestEnvironment.cs:96`) create no suite table and no marker. Step 2 tests and `TestDatabase` pass `true` explicitly. Step 5 flips the default to true and wires the hook. New Step 2 test for parameterless `EnsureCreated()` | §2.3, §9 Step 2, §11, §12 (Q8) |
| R2 status line | Status line now says Revision 4, awaiting board approval | Header |
| R3 duplicate heading | Empty duplicate "Revision 2 changelog" heading removed | Changelogs |
| R4 two details carried to Step 2 | (i) how **Try again** detects an existing before-upgrade backup after a restart; (ii) clearing the cached `SuiteSeedPending()` / `State.Pending` in the same run after Try again succeeds. Listed with N3 | Carried forward list |

## Revision 3 changelog

Revision 2 (OLY-8) was re-reviewed in OLY-9. Revision 3 (OLY-13) changes only what is listed here;
everything else is as in Revision 2.

| Item | What changed | Where |
|---|---|---|
| N1 (blocking) before-upgrade backup fails | How the app detects "seed pending/postponed" when the suite tables don't exist (`SuiteSeedPending()` cached at start-up, `DatabaseSchema.IsMissingTable`); every suite/pin read and write treats missing tables as "not set up yet"; the postponed reason is kept in memory and shown in the admin banner; **Try again** takes the before-upgrade backup first when none exists and stops if it fails | §2.3 ("Postponed state", "Seed failure") |
| N2 (blocking) start-up seed wiring | Board decision: Step 2 builds and tests `SuiteSeeder` on `TestDatabase` only and does **not** wire the `App` hook; Step 5 wires it, only after the Step 3 differential test is green. "Step 2 can seed formulas before the engine exists" sentence removed | §2.3, §9, §11, §12 (Q8) |
| N3 before-upgrade backup shown as "Manual"; copies pile up | Carried forward to Step 2 | Carried forward list |
| N4 seed cost in `TestDatabase.Create()` | Carried forward to Step 2 | Carried forward list |
| N5 propagated vs. marked "Not performed" | Rule written here (propagated E307 never sets `NotPerformed`); test and wording carried to Step 3/5 | Carried forward list |
| N6 wrong issue references | Status line corrected (re-review is OLY-9; the old text said OLY-5) | Header |

## Revision 2 changelog

Revision 1 (OLY-2, `4299050`) was reviewed in OLY-3 (changes requested). Revision 2 (OLY-8) applies
every finding and the board's answers to Q1–Q7. Nothing is dropped; the two items left to a later
step are in the "Carried forward" list below.

| Item | What changed | Where |
|---|---|---|
| OLY-3 #1 (blocking) migration ordering and failure | Exact start-up hook (`DatabaseSchema.SuiteSeedPending()` → backup → `EnsureCreated`), backup failure postpones the seed, seed failure behaviour (marker unset, retry, `[ERROR]`, admin banner, what users see), restore re-seeds | §2.3, §2.4 |
| OLY-3 #2 (blocking) rounding and stored precision | Stored at `decimals+2` (0–8), compared at `decimals` (0–6), ±1e-9 boundary, `MidpointRounding.ToEven`, `decimals` default 2, `{result}` = compared value, self-check at stored precision | §4.4, §2.3 step 7 |
| OLY-3 #3 (blocking) "Start from last" | Fresh assignment, readings matched by (test id, input id), nothing evaluated is copied, limits never copied, version-change notice; edge-case row | §6.1, §6 table |
| OLY-3 #4 back-fill gaps | Unknown modality, null `ReleaseID`/`ReportTemplate`, older `ProtocolVersion` | §2.3 step 4, §2.4 |
| OLY-3 #5 seed fallback | Cases where mapping can fail; warning shown on the admin page and in `Source` | §2.3 step 5 |
| OLY-3 #6 missing callers | `SaveSeriesViewModel`, `SiteViewModels` (and every other `TestProtocolService.For` caller) listed | §9 Step 5 |
| OLY-3 #7 units in formulas | Formulas carry no units; unit fields are labels; limits are in the result unit | §4.4 |
| OLY-3 #8 unreferenced inputs | Every input still required (today); validator warning W502 for an unreferenced input | §4.4, §4.5 |
| OLY-3 #9 behaviour differences | `cov` near-zero mean, `value`/`linearity` detail texts | §8.3 |
| OLY-3 #10 glossary collisions | "suite constant", "release pin", "suite assignment", "override layer", "suite" | §1, §10 |
| OLY-3 #11 schema hardening | Partial unique index for one draft, pins deleted with the user, hash over the stored definition | §2.1, §5 |
| OLY-3 #12 JSON schema | Full property table with types, required flags, defaults, ranges | §8.1.1 |
| OLY-3 #13 override details | `add` … `after` across sections is an error; info when a base test under a `remove` changes | §3.1, §3.2 |
| OLY-3 #14 plan departure | Recorded as an accepted departure (board Q2) | §11 |
| OLY-3 #15 shipped protocol updates stop | Recorded as a departure and a risk | §11, §12 |
| OLY-3 #16 default release coverage | Warning on "Set as practice default" listing uncovered modalities | §5 |
| Board Q1: cross-test results in Stage A | `{test.<id>.result}`: syntax, scope, dependency order, cycle detection, states, rounding, codes, diff, JSON, retest, estimates | §4.3, §4.4, §4.5, §4.8, §6, §7, §8.1, §9 |
| Board Q2–Q7 | Recorded as decided | §11, §12 |

**Carried forward** (specified here, settled in the step named):

| Item | Step | Why later |
|---|---|---|
| Exact admin-banner wording and placement for seed failure / fallback (§2.3) | Step 6 (admin screens); Step 2 stores the state it reads | Needs the admin page layout |
| JSON Schema file (`docs/specs/olympus-suite.schema.json`) generated from the §8.1.1 table | Step 4 | Written with `SuiteJson`, and tested against it |
| N3: the before-upgrade backup is listed as "Manual" in Admin › Backups; copies pile up while the seed keeps failing (one per start). Show it as "Before upgrade" and keep at most one unpruned copy per pending upgrade (reuse the existing one instead of taking another) | Step 2 | Belongs with `SuiteSeeder.TryBackupBeforeUpgrade` and its tests |
| R4 (i): how **Try again** detects an existing before-upgrade backup after an app restart (the in-memory state is gone; for example, find the newest `"Olympus before upgrade "` backup file newer than the pending upgrade). Settle together with N3 | Step 2 | Belongs with `SuiteSeeder.TryBackupBeforeUpgrade` and its tests |
| R4 (ii): after **Try again** succeeds, clear the cached `SuiteSeedPending()` result and `State.Pending` in the same run, so the banner and the disabled suite actions update without a restart. Settle together with N3 | Step 2 | Belongs with `SuiteSeeder` state and its tests |
| N4: seed cost in `TestDatabase.Create()` (14 mapped suites per test database). Measure it; if the suite slows noticeably, seed once into a template database file and copy it, or let tests opt in | Step 2 | Needs the real seeder to measure |
| N5: a test that is only *propagated* Incomplete (E307, an upstream test failed) versus one the physicist marked "Not performed". **Rule:** a propagated E307 never sets the physicist's `NotPerformed` flag and is never stored as "Not performed"; it is shown and stored as Incomplete with its reason. Wording of the dialog text and the retest/report display | Step 3 (rule tests), Step 5 (display) | Needs the evaluator and the dialog |

---

Stage A replaces the sample test protocols (`TestProtocols/*.json`, placeholder limits) with
versioned, administrator-defined **test suites** stored in the database: a model, a formula engine,
a version lifecycle, releases, suite assignment, version diff and JSON import/export, plus the
minimum admin screens to drive them. The designer UI (Stage B), walkthrough editor (C) and report
designer (D) are out of scope.

This spec is the Stage A cut of the wider design in
`docs/superpowers/specs/2026-11-07-test-suite-designer-design.md` (sub-projects S1 and S2) and of
`docs/formula-language.md`. Where Stage A narrows or departs from them, or from the OLY-1 plan, it
says so (§11). Nothing here is built yet; glossary and architecture changes land with the code (§10).

> Wording: "test" means one check in a suite (kVp accuracy). The xUnit project is "unit tests".
> "Draft" is qualified every time: *Draft test session* (existing) vs *draft suite version* vs
> *draft release*. "Override" always means an *override layer* (not an interval override).

---

## 1. Entities

| Entity | What it is | Code (proposed) | Storage |
|---|---|---|---|
| **Test suite** | The tests for one unit modality. Exactly one per modality (14). Replaces *test protocol*. | `TestSuite` | `TestSuites` |
| **Suite version** | One revision of a suite: draft, published (immutable) or retired. Holds a complete **suite definition**. | `SuiteVersion` | `TestSuiteVersions` |
| **Suite definition** | The JSON document of a version: header (name, description, equipment, general notes, suite constants), ordered tests, override layers. | `SuiteDefinition` | `TestSuiteVersions.Definition` |
| **Test** | One check: stable `id`, name, section, kind (`numeric` / `checklist`), inputs, formula, result unit, decimals, limits, criteria, reference, walkthrough, demo sample. | `SuiteTest` | inside the definition |
| **Input** | One reading slot of a test: `id`, label, unit, nominal (target). One reading per input in Stage A (§4.7). | `SuiteInput` | inside the test |
| **Limits** | `min` and/or `max` as numeric formulas, *or* a boolean `pass` formula. | `SuiteLimits` | inside the test |
| **Suite constant** | A suite-level named number (`{const.mmAlPerMmCu}`). Not a *shielding constant* or *dose rate constant*. | `SuiteConstant` | inside the definition |
| **Cross-test result** | A formula's use of another test's result in the same session (`{test.hvl.result}`, §4.8). Derived from formulas, never stored separately. | `FormulaScope`, `SuiteDependencyGraph` | — |
| **Override layer** | Changes for one make, or one make + model, as delta ops over the base tests. | `OverrideLayer`, `OverrideOp` | inside the definition (versioned with the base) |
| **Resolved suite** | The tests a given unit actually gets: base → make layer → make + model layer. Never stored; re-derivable because versions are immutable. | `ResolvedSuite`, `SuiteResolver` | — |
| **Release** | A bundle: per modality, one published suite version, plus one report-template reference. Draft / published / retired. | `Release`, `ReleaseItem` | `Releases`, `ReleaseItems` |
| **Practice default release** | The release every user gets unless they have a release pin. Exactly one, always published. | `ReleaseManager.DefaultRelease` | `AppSettings['DefaultReleaseID']` |
| **Release pin** | A published release assigned to one user, overriding the default. Not a floorplan marker. | `UserReleasePin` | `UserReleasePins` |
| **Suite assignment** | The outcome of resolving which suite version and layers a new test session runs on (§6). Not an *assigned site*. | `SuiteAssignment` | stamped on `TestSessions` |
| **Report-template reference** | Text naming the report layout a release uses. Stage A has one value, `standard` (today's fixed PDF); Stage D adds real templates. | `Release.ReportTemplate` | `Releases.ReportTemplate` |

**Stable test ids.** A test's `id` is its identity across every version of its suite: results,
history charts, statistics, follow-ups, cross-test results and diffs join on it. Rules:
`^[a-z][A-Za-z0-9]*$`, ≤ 40 chars, unique within the definition (case-insensitive); once a version
containing it is published the id can never be changed. Removing a test and later re-adding the same
id means *the same test returns* (the validator warns, W503). Renaming with `previousIds` is deferred
to Stage B. All 87 shipped test ids and 174 input ids already satisfy the pattern, and none is a
reserved word (checked).

---

## 2. SQLite schema and migration

### 2.1 New tables (additive, `CREATE TABLE IF NOT EXISTS`, no foreign keys — architecture D3/D4)

| Table | Owner | Columns |
|---|---|---|
| `TestSuites` | `SuiteManager` | ID, Modality TEXT UNIQUE (canonical `Modalities` name), Name, Description, CreatedDate, CreatedBy |
| `TestSuiteVersions` | `SuiteManager` | ID, SuiteID, VersionNumber INTEGER NULL (assigned at publish; NULL while draft), State TEXT (`Draft`/`Published`/`Retired`), SchemaVersion INTEGER, Definition TEXT (JSON), ContentHash TEXT (set at publish, §5), BasedOnVersionID INTEGER NULL, ChangeNote, Source TEXT (e.g. `Imported from ct.json (protocol version 1)`), CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy. Unique index (SuiteID, VersionNumber). **Partial unique index `ON TestSuiteVersions(SuiteID) WHERE State = 'Draft'`** — the database enforces one draft per suite, not only `SuiteManager`. |
| `Releases` | `ReleaseManager` | ID, Name TEXT UNIQUE, State, Notes, ReportTemplate TEXT NOT NULL DEFAULT 'standard', CreatedDate, CreatedBy, PublishedDate, PublishedBy, RetiredDate, RetiredBy |
| `ReleaseItems` | `ReleaseManager` | ReleaseID, Modality, SuiteVersionID — PK (ReleaseID, Modality) |
| `UserReleasePins` | `ReleaseManager` | UserID PK, ReleaseID, PinnedDate, PinnedBy |
| `AppSettings` | `Data/AppSettings.cs` (new, created from `DatabaseSchema`) | Key TEXT PK, Value TEXT — `DefaultReleaseID`, `SuiteSeedCompleted`, `SuiteSeedLastError`, `SuiteSeedFallbacks` |

A separate pin table (rather than `Users.ReleaseID`) keeps `Users` owned by `UserManager` and
records who pinned whom and when. With no foreign keys (D4), **`UserManager.DeleteUser` deletes the
user's `UserReleasePins` row** in the same transaction (enforced in code, covered by a unit test).

### 2.2 Added columns (`Db.HasColumn` + `ALTER TABLE`)

| Table | Columns | Meaning |
|---|---|---|
| `TestSessions` | SuiteVersionID INTEGER, ReleaseID INTEGER, OverrideMake TEXT, OverrideModel TEXT, AssignmentSource TEXT, ReportTemplate TEXT | What the session was run against: version, release, the override layers that matched (so a later make/model edit on the unit doesn't change it), and how it was chosen: `pin`, `default`, `pinFallback`, `retest`, `legacy`. |

`ProtocolName` / `ProtocolVersion` keep being written (suite name, version number) so existing lists,
CSV exports and search keep working. `TestResults` is unchanged: it already snapshots name, unit,
decimals and the *evaluated* limits (D7); new rows write `Method` = `formula` or `checklist`. No
formula-text snapshot is needed because a session's version is immutable and never deleted.

**Nulls.** `ReleaseID` is null on legacy (back-filled) sessions — they predate releases.
`ReportTemplate` null means `standard`. `SuiteVersionID` null means the session could not be linked
(§2.3 step 4); it is read with the legacy reader.

### 2.3 Migration and seed (first start-up after upgrade)

**Wiring (board Q8):** this hook is wired in **Step 5**, not Step 2, and only after the Step 3
differential test is green (§9). Step 2 builds `SuiteSeeder` and tests it against `TestDatabase`
only, so no real database is seeded before the engine is proven.

**Start-up order** (`App.axaml.cs`, replacing today's single `DatabaseSchema.EnsureCreated()` call at
the top of the storage `try`):

```csharp
GlobalConfig.EnsureFolders();
var includeSuites = true;   // Step 5 only; until then the call below is EnsureCreated(false), see "Default until Step 5"
if (desktopLifetime is not null && DatabaseSchema.SuiteSeedPending())   // result cached for this run
    includeSuites = SuiteSeeder.TryBackupBeforeUpgrade(DateTime.Now);   // false when the backup failed
DatabaseSchema.EnsureCreated(includeSuites);
CalendarTaskRepository.EnsureTables();
```

* **`DatabaseSchema.SuiteSeedPending()`** is read-only (opens the database, creates nothing): true
  when the database file exists, has a `TestSessions` table with at least one row, and either has no
  `AppSettings` table or no `SuiteSeedCompleted` row. A brand-new or empty database returns false
  (nothing to protect), so a fresh install takes no backup. The first call caches its answer for the
  run (`SuiteSeedPending()` is the single source of "seed pending or postponed" until the seed
  succeeds); it treats a missing `AppSettings` table as "no marker", using
  `DatabaseSchema.IsMissingTable` (`DatabaseSchema.cs:190`).
* **`SuiteSeeder.TryBackupBeforeUpgrade`** calls `BackupService.CreateBackup(BeforeUpgradePrefix, now)`
  with a new prefix `"Olympus before upgrade "`. `Prune()` only removes automatic and before-restore
  backups, so this copy is kept until the user deletes it; Admin › Backups lists it. On failure it
  logs `[ERROR] Backup before the test-suite upgrade failed; the upgrade is postponed` and returns
  false.
* The backup therefore runs **before any schema change**, and only in the desktop lifetime (D10).
  Headless runs and unit tests (from Step 5) call `EnsureCreated()` (`includeSuites` defaults to true
  then) and seed without a backup. `TestDatabase.Create()` gets seeded suites like a real first start;
  until Step 5 it passes `true` explicitly.
* **`DatabaseSchema.EnsureCreated(bool includeSuites)`** (default `false` until Step 5, see below) runs today's steps unchanged, then,
  only when `includeSuites` is true, the suite steps below as its **last** step, inside
  `SuiteSeeder.Run()`. When false, no suite table or column is created; the database is as before
  the upgrade plus today's migrations, and the next start tries again. See "Postponed state" below.

**Default until Step 5 (board Q8; makes N2 hold in code).** Until Step 5, `includeSuites` defaults to
**`false`**, so every existing caller seeds nothing and creates no suite table or `SuiteSeedCompleted`
marker: `App.axaml.cs:89` (start-up; the Step 5 hook is not written yet), `BackupService.cs:408`
(`Restore`) and `Models/EquipmentManager.cs:184` (`createTables`, also used by `TestEnvironment.cs:96`).
Only Step 2's tests and `TestDatabase` pass `true` explicitly. **Step 5** flips the default to `true`
(or passes `true` at each caller) and wires the start-up hook behind the `SuiteSeedPending` →
`TryBackupBeforeUpgrade` gate, so no caller can seed without the backup gate in a real run.

**Postponed state (backup failed, suite tables don't exist).** While the seed is postponed there is
no suite table and, to keep the database exactly as before, no `AppSettings` table either, so nothing
can be read from the database. The state therefore lives in memory:
`SuiteSeeder.State { Pending, PostponedReason }`, set at start-up from the cached
`SuiteSeedPending()` and the backup result (`PostponedReason` = the backup exception message).

* **Missing tables mean "not set up yet".** Every suite or pin read and write checks
  `DatabaseSchema.IsMissingTable` (or, cheaper, `SuiteSeeder.State.Pending`) and answers as if no
  suite exists, never throwing: New Test and Start from last (disabled, same tooltip as under "Seed
  failure"), `ResolveFor` (returns "not set up"), the Testing tab and Test Suites page (empty, with the
  banner), and `UserManager.DeleteUser` (the pin delete is skipped when `UserReleasePins` is missing;
  there can be no pins yet).
* **Admin banner:** "The backup before the test-suite upgrade failed: <message>. Test suites are not set
  up. Olympus will try again at the next start." with **Try again** (below). The message is also in the
  `[ERROR]` log line. After a restart the reason is recomputed (the backup is attempted again), so
  nothing needs storing.

**Suite steps** (idempotent, guarded by `AppSettings['SuiteSeedCompleted']`):

1. Create the tables, indexes and columns above (outside the seed transaction; additive and
   harmless if the seed later fails).
2. If `SuiteSeedCompleted` is set → stop.
3. **One transaction:** for each of the 14 modalities take the *effective* protocol exactly as the
   app uses it today (`TestProtocolService.For`: the data-folder copy if valid, else the embedded
   default), map it (§8.3), and insert the suite and its **published version 1** (`PublishedBy` =
   `system`, change note and `Source` = `Imported from <file> (protocol version N)`). Create the
   published release **"Imported protocols"** with all 14 v1 items and `ReportTemplate = standard`,
   and set it as the practice default (board Q7). Back-fill sessions (step 4). Write audit entries
   (user `system`). Set the marker and clear `SuiteSeedLastError`.
4. **Back-fill.** Every `TestSessions` row with `SuiteVersionID IS NULL` whose
   `Modalities.Normalize(UnitType)` is one of the 14 canonical modalities gets v1 of that modality,
   `AssignmentSource = legacy`, `ReleaseID` and `ReportTemplate` null. `Normalize` returns unknown
   values unchanged, so a row whose `UnitType` is empty or not a known spelling **stays unlinked**
   (`SuiteVersionID` null, `AssignmentSource = legacy`): it is viewed and reported with the legacy
   reader exactly as today (where `TestProtocolService.For` also returns null for it), and re-opening
   or amending it shows "This test session's unit type '<value>' has no test suite." One `[WARN]`
   line gives the count and session ids.
5. **Fallback when a local file can't be mapped.** `TestProtocolService.For` already returns a parsed,
   validated protocol, so mapping fails only on things today's loader accepts but suites don't: a test
   or input id that breaks the id pattern or is a reserved word (§4.3); test ids or input ids that
   differ only by case; an unknown `method` (today it falls through to `value`); `decimals` outside
   0–6 (today clamped silently — the mapper clamps too and warns, so this one isn't a failure); a
   non-finite limit; `linearity` or `cov` with fewer than two inputs. Then the seed uses the embedded
   default for that modality, writes `[WARN] <file>: <reason>; the built-in protocol was imported
   instead`, puts the reason in that v1's `Source`
   (`Built-in default; ct.json could not be imported: <reason>`) and adds the modality to
   `AppSettings['SuiteSeedFallbacks']`. Administrators see it on the Test Suites page and in the
   admin banner (Step 6), because that v1 won't match sessions run on the local file. A modality is
   never left without a suite.
6. The data-folder `TestProtocols/` files are **left untouched** but no longer read at run time
   (they can still be imported, §8.2). `TestProtocolService` survives only as the legacy reader and
   seed source.
7. **Self-check (no data change, after the commit):** every Complete test session linked to v1 is
   re-evaluated against v1 at **stored precision** (§4.4: the stored value `s` against
   `TestResults.ResultValue`, and the status). Each difference is logged as
   `[WARN] Suite self-check: session <id> (protocol version <stored>, imported version <N>) test <testId>: stored <value> <status>, v1 gives <value> <status>`,
   then one `[INFO]` summary line. Sessions recorded under an older `ProtocolVersion` than the
   imported one (a local file edited later, or a newer embedded default shipped since) are expected
   to differ; the version numbers in the line make that visible so the warnings aren't read as engine
   bugs.

**Seed failure.** `SuiteSeeder.Run()` catches its own exceptions, so a seed failure never reaches
`App`'s storage `catch` (which only writes to the console) and never stops today's migrations:

* the transaction rolls back; the suite tables exist but are empty; the marker stays unset;
* `LogService.Error("[ERROR] Test suites could not be set up", e)` and the message is stored in
  `AppSettings['SuiteSeedLastError']` (written outside the rolled-back transaction);
* **the next start retries** (it takes another before-upgrade backup first, since the seed is still
  pending; N3 in "Carried forward" limits the copies);
* **administrators** see a banner on Home and the Admin page: "Test suites could not be set up:
  <message>. Olympus will try again at the next start. The log has details." with an
  administrator-only **Try again** button that runs `SuiteSeeder.Run()` immediately. Before the schema
  change, **Try again** checks for a before-upgrade backup taken in this pending upgrade: if one exists
  (seed failed after a successful backup) it runs the seed directly; if none exists (the start-up backup
  failed, so the database is still un-upgraded) it **takes one first** and **stops**, leaving the
  postponed state and showing "The backup before the test-suite upgrade failed: <message>", when that
  backup fails. Only a successful backup lets `EnsureCreated(true)` and the seed run;
* **everyone** else: New Test, Start from last, Retest, re-opening a Draft test session and Amend
  are disabled with the tooltip "Test suites aren't set up yet. Ask an administrator." Viewing
  existing sessions, history, statistics and reports keep working through the legacy reader (stored
  results are unaffected).

**Restore.** `BackupService.Restore` calls `EnsureCreated()` after copying the backup in, and keeps
doing so. Restoring a **pre-upgrade** backup has no marker, so the seed runs again against the
data-folder protocols *as they are now* (normally unchanged, since nothing writes them after the
upgrade). That is accepted: the restore already took a before-restore safety copy, so no
before-upgrade backup is taken, and a seed failure there is handled as above (the restore itself
still completes). Restoring a post-upgrade backup finds the marker and changes nothing.

### 2.4 Existing data (board Q2: decided)

* **Completed sessions keep their placeholder results exactly as stored.** Results are never
  recomputed or migrated to a later suite version; display, statistics, reports and follow-ups use
  the stored rows as today. They are linked to the imported v1, which *is* the placeholder protocol,
  so labels and criteria on the report don't change.
* **Amendments stay allowed** (D14): an amendment re-opens the session on its own stamped version.
  This is an accepted departure from the plan's "as-is, read-only" default (§11). The golden and
  self-check tests (§2.3 step 7, §9 Step 3) make sure v1 formulas reproduce the stored values.
* **Draft test sessions** created before the upgrade finish on v1 (identical tests); new sessions get
  the assigned version (§6). This too departs from the plan's "existing test sessions switch to the
  assigned suite version" wording (§11).
* Unlinked sessions (unknown `UnitType`, §2.3 step 4) stay readable through the legacy reader.
* Units, reference models, intervals, follow-ups: unchanged.

---

## 3. Override merge rules (delta-style)

An override layer stores only what it changes. Layers live inside the suite definition, so they are
versioned, published and diffed with the base.

```json
{ "make": "Siemens", "model": null,       "note": "All Siemens rooms", "ops": [ … ] }
{ "make": "Siemens", "model": "Ysio Max", "note": "",                  "ops": [ … ] }
```

* `make` is required; `model` null means every model of the make. (make, model) is unique per
  definition. Matching against the unit's `Make` / `Model` text is trimmed, whitespace-collapsed
  and case-insensitive (the unit text, not the reference-model link — board Q6).
* **Order:** base → the make layer (if any) → the make + model layer (if any). Within a layer ops
  apply in order; **one op per test id per layer**.

### 3.1 Ops

| Op | Shape | Effect |
|---|---|---|
| `add` | `{ "op": "add", "test": { …full test… }, "after": "<testId>" \| null }` | Adds a test. Its id must not exist in the suite as resolved so far. `after` null → end of its section (end of the suite if the section is new). `after` must name a test **in the same section** as the added test (S407 otherwise: "'after' names a test in section X; the added test is in Y"). |
| `replace` | `{ "op": "replace", "id": "x", "test": { …full test, same id… } }` | Replaces the whole test. |
| `remove` | `{ "op": "remove", "id": "x" }` | Leaves the test out for this scope. |
| `patch` | `{ "op": "patch", "id": "x", "set": { … } }` | Field-level change, below. |

**`patch` semantics** — a JSON Merge Patch (RFC 7396) over the test object:

* A value **replaces** that field (`"decimals": 2`, `"limits": { "max": "4" }` — objects merge
  recursively, so this keeps `limits.min`).
* `null` **removes** the field (it reverts to absent / its default): `"limits": { "min": null }`
  opens the lower limit.
* `id` and `kind` can't be patched (use `replace`).
* **`inputs` is keyed by input id** in a patch, not an array:
  `"inputs": { "kv80": { "nominal": 81 }, "kv150": { "label": "At 150 kVp set", "unit": "kVp", "nominal": 150 }, "kv60": null }`
  merges into `kv80`, appends new input `kv150`, removes `kv60`. Optional `"inputOrder": [ids]`
  reorders. Every other array (`equipment`, `walkthrough.steps`, `walkthrough.notes`,
  `manufacturerNotes`) is replaced whole.
* The patched test must still be a valid test (e.g. a new input needs a label; a formula may only
  use inputs that still exist).

### 3.2 Validation and conflicts

Validated on every draft save (shown as problems) and again on publish (errors block). Codes are
listed in §4.5.

* **Every scope is resolved and validated as a whole suite**: the base, each make layer, and each
  make + model layer on top of its make layer (or the base when there's no make layer). This
  includes cross-test results (§4.8): a layer that removes a test another test references, or that
  creates a cycle, is an error *in that scope*.
* **Errors:** an op whose target doesn't exist (in the base, or after the make layer — e.g. the make
  layer removed it) (S401); two ops on one id in a layer (S402); an `add` whose id already exists,
  including one the base gained in this draft (S403); a resolved test that fails test validation —
  unknown variable after an input was removed, missing label, dangling cross-test reference… (the
  F2xx code, prefixed with the scope); a duplicate (make, model) (S404); `add` … `after` in another
  section (S407).
* **When the base changes.** Because layers are copied into each new draft with the base, a conflict
  can only arise inside a draft. The validator compares the draft's base with the version it was
  based on (`BasedOnVersionID`):
  * base test removed or renamed under an op → **error** S401 (dangling target); fix by deleting or
    retargeting the op;
  * base gains the id an `add` introduces → **error** S403; drop the `add` or rename;
  * base changed a field that a `patch` also sets (e.g. base `limits.max` 5 → 4, Siemens patch sets
    6) → **warning W504 "shadowed base change"**; the override still wins (delta semantics), and the
    administrator must acknowledge it at publish;
  * base changed any field of a test that a `replace` covers → **warning W505 "replace is stale"**,
    same acknowledgement;
  * base changed any field of a test that a layer `remove`s → **info I506** "The base changed
    <test>, which <layer> removes" (no acknowledgement; it makes the hidden change visible).
* Acknowledged warnings are written into the publish audit entry.

---

## 4. Formula language (Stage A subset)

Every numeric result and limit is a formula: **Typst math syntax** (the inside of `$ … $`) with
variables in braces. Stage A evaluates formulas and shows them as text; typeset rendering is Stage B.
Every Stage A formula is valid Typst after a mechanical rewrite (`{x}` → its symbol, helper names →
`op("mean")`, `{test.hvl.result}` → the referenced test's symbol), so Stage B can typeset what Stage A
stores.

### 4.1 Grammar (lowest precedence first)

```
formula  := or
or       := and ( "or" and )*
and      := not ( "and" not )*
not      := "not" not | cmp
cmp      := add ( cmpop add )?             // non-associative: a < b < c is an error
add      := mul ( ("+" | "-") mul )*
mul      := unary ( ("times" | "dot" | "*" | "/") unary | unary )*   // juxtaposition multiplies
unary    := ("-" | "+") unary | pow
pow      := primary ( "^" unary )?         // right-associative; -2^2 = -4
primary  := number | variable | "(" formula ")" | func "(" args ")"
cmpop    := "<" | ">" | "<=" | ">=" | "=" | "!=" | "lt" | "gt" | "lt.eq" | "gt.eq" | "eq" | "eq.not" | "≤" | "≥" | "≠"
number   := digits ( "." digits )?          // invariant culture; no 1e-3 (write 1 times 10^(-3))
variable := "{" name ( "." prop )? "}"      // or "{" "test" "." testId "." "result" "}" (§4.8)
```

* `/` is a fraction; `times`, `dot` and `*` multiply; juxtaposition multiplies values
  (`2 {x}`, `{a} ({b} + 1)`), but two bare numbers (`2 3`) are an error. Because `×` and `/` are
  evaluated left to right, `a b / c` and Typst's `a (b/c)` give the same value.
* A function name must be followed directly by `(` (`sqrt(2)`, not `sqrt 2`).
* Comparison tolerances: `=` / `!=` treat |a − b| ≤ 1e-9 × max(1, |a|, |b|) as equal; `<=` / `>=`
  allow 1e-9 at the boundary, like `min`/`max` limits (§4.4), so `{result} <= 5` and `max: "5"`
  always agree; `<` / `>` are exact.

### 4.2 Functions

| Function | Meaning |
|---|---|
| `frac(a, b)` | a ÷ b (same as `a / b`) |
| `sqrt(a)`, `root(n, a)` | square root, nth root (Typst argument order) |
| `abs(a)` | absolute value |
| `exp(a)`, `ln(a)`, `log(a)` | eˣ, natural log, log₁₀ (needed for HVL by log interpolation) |
| `min(a, b, …)`, `max(a, b, …)` | smallest / largest argument (≥ 1) |
| `mean(a, b, …)` | arithmetic mean (≥ 1) |
| `sd(a, b, …)` | sample standard deviation (≥ 2) |
| `worst(a, b, …)` | the argument of largest magnitude, sign kept (≥ 1) |

`sd`, `worst`, `exp`, `ln`, `log` and `and`/`or`/`not` go beyond the plan's list (arithmetic,
fractions, powers/roots, abs, min/max, mean, comparisons) because the seed mapping of today's
`cov`, `percentError` and `deviation` methods needs `sd` and `worst`, and HVL/CTDI calculations need
logs. They are small and pure.

### 4.3 Variables, naming and scope

| Variable | Value | Where allowed |
|---|---|---|
| `{kv80}` | the reading entered for input `kv80` of **this test** | formula, limits |
| `{kv80.average}` | mean of the input's readings — in Stage A the single reading (forward-compatible with multi-reading inputs; `.mean` is accepted as a synonym, as in `docs/formula-language.md`) | formula, limits |
| `{kv80.target}` | the target: the value the physicist changed it to in this session (`kv80:target`, as today), else the input's nominal | formula, limits |
| `{const.name}` | a suite constant | formula, limits |
| `{test.hvl.result}` | the **stored** result of numeric test `hvl` in the same session (§4.8) | formula, limits |
| `{result}` | this test's result as compared (rounded to its decimals, §4.4) | limits only |

* Names: `^[a-z][A-Za-z0-9]*$`, ≤ 40 chars, case-sensitive in formulas but unique case-insensitively
  within their scope. Input ids are scoped to their test (two tests may both have `dose`). Suite
  constant ids are scoped to the suite. Test ids in `{test.<id>.result}` are scoped to the resolved
  suite. Reserved, never an input or suite constant id: `const`, `result`, `test`, `unit`, `session`,
  `suite`, `i`, `n`.
* **Bare words are never variables**: `kv80` without braces is an error ("variables need braces:
  `{kv80}`"). Greek letters and other symbols aren't values in Stage A.

### 4.4 Types, units, rounding and limits

Values are numbers or booleans. The validator checks statically: the test formula and `min`/`max`
are numbers, `pass` is boolean; operands of arithmetic are numbers, of `and`/`or`/`not` booleans;
`{test.<id>.result}` is a number.

**Units.** Formulas carry no units: no dimensional checking and no conversion. A test's `resultUnit`
and each input's `unit` are display labels only. Limits are numbers in the test's result unit. A
formula that mixes units (mAs with mA·s) is the author's responsibility; Typst unit text such as
`"mm"` is deferred with strings (§4.7).

**Inputs.** As today, a numeric test is **Incomplete until every input has a reading**, whether or not
a formula uses it ("2 of 5 readings still to enter."). An input that no formula or limit of its test
references is allowed but gets warning **W502** ("Input 'kv60' isn't used by the formula or limits")
so stray inputs surface; it doesn't need acknowledgement at publish. Checklist items are inputs that
formulas never reference, so W502 doesn't apply to checklist tests.

**Evaluation of a numeric test** (matches `TestEvaluator`, `TestFormat.WithinLimits` and
`TestSessionEditorViewModel.cs:667` today):

1. `d` = the test's `decimals`: integer 0–6, **default 2** when absent (as `TestDefinition.Decimals`).
   The validator refuses values outside 0–6 (F211); the legacy mapper clamps and warns (§2.3 step 5).
2. Evaluate the formula → raw result *r* (must be finite, else Incomplete with E305).
3. **Compared value** `c = Math.Round(r, clamp(d, 0, 6), MidpointRounding.ToEven)`.
4. **Stored value** `s = Math.Round(r, clamp(d + 2, 0, 8), MidpointRounding.ToEven)` — what goes into
   `TestResults.ResultValue`. `ToEven` (banker's rounding) is today's `Math.Round` default; the code
   passes it explicitly.
5. Either `min`/`max` (each a numeric formula, either may be absent = open; evaluated **unrounded**):
   pass when `(min absent or c ≥ min − 1e-9) and (max absent or c ≤ max + 1e-9)` — **or** `pass` (a
   boolean formula over `{result}` (= `c`), inputs, suite constants and cross-test results; `min`/`max`
   must then be absent).
6. Store `s`, the status, and the *evaluated* `LimitMin`/`LimitMax` numbers on the test result (D7).
   A `pass` test stores null limits and shows its `criteria` text.

Displayed values keep using `TestFormat.Number(value, d)`. A cross-test result (§4.8) sees `s`, the
stored value, never `c`.

A numeric test with neither limits nor `pass` passes once it has a result (today's behaviour);
an *Informational* kind is deferred. Checklist tests have items (inputs with labels, answers
Pass/Fail/N/A) and pass when no item is Fail, exactly as today; they have no numeric result.

### 4.5 Error reporting

| Stage | When | Codes and examples | Effect |
|---|---|---|---|
| **Parse** | every save / keystroke later | `F101 Unexpected ")" at 14` · `F102 Unclosed "{"` · `F103 "sum" is not supported in this version` · `F104 Write sqrt(2), not sqrt 2` | Draft saves with problems; publish blocked |
| **Validate (formula)** | save and publish | `F201 Unknown variable {kv08} — did you mean {kv80}?` · `F202 Unknown property .avg — did you mean .average?` · `F203 {result} is only allowed in limits` · `F204 max needs at least 1 argument` · `F205 A limit must be a number, this is a comparison` · `F206 Unknown test {test.hvll.result} — did you mean hvl?` · `F207 "Light field" is a checklist and has no numeric result` · `F208 A test can't use its own result; use {result} in its limits` · `F209 Circular reference: hvl → kvpAccuracy → hvl` · `F210 Only .result is supported for another test in this version` · `F211 decimals must be a whole number from 0 to 6` | Same |
| **Validate (suite)** | save and publish | `S401 Override target 'x' doesn't exist in this scope` · `S402 Two ops on 'x' in layer Siemens` · `S403 'x' already exists` · `S404 Duplicate layer Siemens / Ysio Max` · `S407 'after' is in another section` · `W502 Input not used` · `W503 'x' was removed in v2 and returns` · `W504 Shadowed base change` · `W505 Replace is stale` · `I506 Base changed a removed test` | S = error (publish blocked); W = warning (W504/W505 need acknowledgement at publish); I = info |
| **Evaluate** | in the testing dialog | `E301 Reading "Measured at 80 kVp set" is empty` · `E302 Division by zero` · `E303 No target for "At 80 kVp"` · `E304 sd needs at least 2 values` · `E305 Result is not a finite number` · `E306 Needs the result of "HVL" first` · `E307 Not performed: needs "HVL", which was not performed` | E301–E306: test is **Incomplete** with this detail; E307: **Not performed** (§4.8) |

Each error carries a code, message, start position, length and an optional suggestion
(Levenshtein ≤ 2 against names in scope). The lexer, parser and evaluator are total: they never
throw to the UI, never loop and never silently return 0 (fuzz test). `worst()` remembers which
argument won; when that argument uses exactly one input, the detail reads "Worst: <input label>", as
today.

### 4.6 Code

`Models/Testing/Formulas/`: `FormulaLexer`, `FormulaParser` (→ AST), `FormulaValidator`,
`FormulaEvaluator`, `FormulaFunctions`, `FormulaError`, `FormulaScope`, `SuiteDependencyGraph`.
Pure, no UI or database (architecture §13 "A calculation").

### 4.7 Deferred to later stages

Multi-reading inputs and list properties (`.sd .min .max .count .first .last .median .range .cov
.worst .sum .1 .i`) · `sum`/`product` with an index · `cases(…)` · conditional tests (`when`) ·
other tests' status or properties other than `.result` (`{test.x.passed}`, `{test.x.kv80}`) and
references to another session · `{unit.<attribute>}` (overrides cover model-specific values in
Stage A) · strings and unit text, `//` comments, scientific `1e-3` · `floor`, `ceil`, `round` ·
physics helpers (`percenterror`, `deviation`, `linearity`, `interpolate`, `halfvalue`, `linfit`) ·
Greek letters as values · `[ ]` grouping · typesetting (`MathBlock`), colour highlighting and
autocomplete (`FormulaEditor`). `docs/formula-language.md` stays the target language; Step 6 marks
which parts Stage A implements.

### 4.8 Cross-test results (board Q1)

One test may use another test's result: CTDIvol from CTDIw (`{test.ctdiW.result} / {pitch}`), an
HVL-dependent filtration check, a ratio of two measured outputs.

**Syntax and scope.**

* `{test.<testId>.result}` — exactly this shape; `<testId>` follows the test-id rule (§1).
* Allowed in a test's formula and in its `min`, `max` and `pass` limits.
* **Same session only**, and only tests in the **resolved suite** of that session (base + the
  matching override layers). Validated per scope (§3.2), so a layer that removes `hvl` while another
  test still references it is F206 in that scope.
* The referenced test must be **numeric** (F207 for a checklist). Only its **numeric result**:
  pass/fail status and other properties are deferred (F210).
* **Self-reference** is F208 (a test's limits use `{result}` for their own result).

**Evaluation order.** `SuiteDependencyGraph` is built per resolved suite from every formula and limit:
an edge A → B when A references B. Validation runs a depth-first search; any cycle (including through
limits) is **F209**, whose message lists the cycle path in suite order. Evaluation uses a topological
order (Kahn's algorithm, ties broken by suite position, so it is deterministic). In the testing
dialog, changing a reading re-evaluates that test and then its transitive dependants in topological
order; the session's overall status is computed after them. A published version can't contain a
cycle or dangling reference, so evaluation never meets one; it still guards against both (E306) and
never loops (fuzz test).

**State of the referenced test** (B is referenced by A):

| B is… | A sees | A's status |
|---|---|---|
| Pass or Fail with a result | B's stored value `s` (§4.4) — a failed result is still a measurement | evaluated normally |
| Incomplete (no result yet, or an evaluation error) | nothing | **Incomplete**, E306 "Needs the result of "<B name>" first" |
| Not performed (marked by the physicist, or propagated) | nothing | **Not performed**, E307 — propagated automatically so a session can still complete; it clears when B gets a result. Shown in the dialog and report with the detail text |
| A checklist (any answer, incl. N/A) | — | can't happen: F207 blocks it at validation |
| Removed by an override layer in this scope | — | can't happen: F206 in that scope blocks publish |
| Missing in a later version | — | a session uses one version only, so references never cross versions. A later version that removes B must also change or remove A (F206). For carried readings see §6.1; for retests see §6 |

**Rounding.** A dependant sees B's **stored** value `s = round(r, d+2)`, the same number that is
persisted in `TestResults.ResultValue`. That makes re-evaluation from stored rows reproducible
(self-check, amendments, retests) and avoids compounding the coarser compare rounding. B's own limits
still compare `c`.

**Diff, JSON and storage.** References live inside formula strings: **no new JSON property** and no
schema-version change. `SuiteDiff` reports a formula or limit change as today and additionally a
derived `dependsOn` field change per test (`dependsOn: [ctdiW] → [ctdiW, pitchCheck]`), counted in
`Summary()` as "references N". The publish audit therefore records dependency changes.

**Legacy seed.** The mapper never writes cross-test references, so the Step 3 differential test is
unaffected; cross-test behaviour has its own tests (§9).

---

## 5. Lifecycle

```
           create / copy from any version                publish (validate, change note,
 (none) ───────────────────────────────► Draft ─────────── number, hash, audit) ───► Published ── retire ──► Retired
                                          │ delete                                     │ copy into new draft
                                          ▼                                            ▼
                                        (gone)                                       Draft
```

* **Draft suite version** — administrators only. **At most one draft per suite** (board Q4; also a
  partial unique index, §2.1). Created empty (new suite) or as a copy of any published or retired
  version (`BasedOnVersionID`). Editable and deletable. No test session can reference a draft
  (suite assignment only returns published versions).
* **Publish** — atomic, one transaction: run the suite validator (errors block, warnings need
  acknowledgement), require a change note, set `VersionNumber` = highest + 1, compute the canonical
  JSON (`SuiteJson.Canonical`: schema property order, no whitespace, invariant round-trip numbers)
  and its SHA-256 `ContentHash`, set `PublishedDate/By`, audit with the diff summary against the
  previous published version.
* **The hash covers the stored definition at its own `SchemaVersion`**: the canonical form of the
  `Definition` text as stored, before any in-memory upgrade to a newer schema. Verification
  canonicalises the stored text the same way, so a future schema upgrade never makes old versions
  look tampered with.
* **Published is immutable.** `SuiteManager` refuses any change to `Definition`, `VersionNumber`,
  `SchemaVersion` or the state except Published → Retired. On load the hash is verified; a mismatch
  is logged as `[ERROR]`, shown on the admin page, and blocks putting the version into a new
  release (sessions already on it still open — clinical work isn't blocked).
* **Retire** — refused while any *published* release includes the version. Retired versions stay
  readable and usable by sessions already stamped with them (drafts, retests, amendments); they are
  never offered for new releases. No un-retire: copy it into a new draft instead.
* A suite can be deleted only while it has no published version. Published versions are never
  deleted.
* **Releases** have the same three states. A draft release is editable (name, notes, items,
  template). Publish requires ≥ 1 item, every item a *published* (not retired) version with a valid
  hash, and freezes it. Retire is refused while it is the practice default; retiring a release that
  users have pinned asks for confirmation listing those users (they fall back, §6). Releases are
  never deleted once published.
* **Set as practice default** checks coverage: if the release has no item for a modality that has
  at least one active unit, it asks for confirmation: "This release has no suite for Mammography
  (3 units) and Fluoroscopy (1 unit). New tests for those units will be disabled. Set it as the
  practice default anyway?" The answer is written into the audit entry.
* Audit entities: `TestSuiteVersion` (publish, retire, import), `Release` (publish, retire),
  `PracticeDefaultRelease` (change), `UserReleasePin` (set, clear; also cleared with a deleted user).
  Draft edits aren't audited.
* Access: every write calls `ClientAccess.EnsureAdministrator(…)` (D18). Physicists read published
  versions (they run them); clients see nothing new.

---

## 6. Suite assignment rules

Resolution runs once, when a test session is created (New Test or Start from last), and its outcome
is stamped on the session (§2.2). `ReleaseManager.ResolveFor(user, unit)` →
`SuiteAssignment(SuiteVersion, Release, Source, OverrideMake, OverrideModel, Notice?)` or a
*not testable* problem.

1. **Release.** If the signed-in user has a release pin to a **published** release → that release
   (`pin`). If the pinned release is **retired** → the practice default (`pinFallback`), with the
   notice "Your pinned release 'X' was retired; the practice default is used."
2. **Suite version.** The release's item for the unit's normalised modality. If the *pinned*
   release has no item for it → the practice default's item (`pinFallback`, notice "'X' has no
   <modality> suite; the practice default is used."). If the default has none either, or no default
   is set → **not testable**: New Test is disabled with "No test suite is released for <modality>.
   Ask an administrator." (While the seed is pending or failed, the message is the one in §2.3.)
3. **Overrides.** `SuiteResolver.Resolve(version, unit.Make, unit.Model)` applies the matching
   layers (§3). A unit with no make/model gets the base. The matched layer keys are stamped.
4. **Stamp** `SuiteVersionID`, `ReleaseID`, `OverrideMake/Model`, `AssignmentSource`,
   `ReportTemplate`, and the legacy `ProtocolName/Version`.

### 6.1 Start from last

`TestSessionFactory.StartFromLast(unitId, testDate, physicist, SuiteAssignment)` — the usual way a
session starts. Today it copies `ProtocolName/Version`, every result row, its inputs, its value and
its `LimitMin/LimitMax` from the unit's last completed session. In Stage A:

* **Version:** resolved fresh with `ResolveFor` (rules 1–4; source `pin`, `default` or
  `pinFallback`), **not** the last session's stamped version. The new session's tests, order, names,
  sections, units and decimals come from the newly resolved suite, not from the last session's rows.
* **Where readings come from (finding A09-01, 2026-11-26):** a retest holds only some tests, so the
  last session alone is not the source. The *root* is the unit's newest Complete full test session
  (not a retest; a retest whose original was deleted still counts as a retest when it holds fewer
  tests than its suite). Each test of the new resolved suite takes its newest stored result among
  the root and the Complete test sessions of the unit dated after it, matched through the test's id
  history (`ResolvedSuite.IdsOf`), so a test renamed between them still matches. Draft test sessions
  are never a source, and a result that is Not performed, has no readings or is of the other kind
  (checklist or numeric) is passed over for an older one. "The last session" below means, for each test, that result
  (`LatestResults`). An input page owned by a test is copied from that test's session; a shared page
  cell by cell from the newest session of the walk that holds any of its readers and has a value for
  that cell. Copy previous readings in the testing dialog uses the same walk (on or before the test's
  date, and only tests before it by date then id, so never its own later retest).
* **Readings:** for each test in the new resolved suite that has a result in the last session with
  the same test id and kind, copy each reading whose input id exists in both (case-insensitive, as
  today), plus its `<input>:target` change when that input exists. Checklist answers are copied by
  item id the same way. Readings for inputs or tests that no longer exist are dropped; new tests and
  new inputs start empty (the test is Incomplete until they're entered).
* **Never copied:** `ResultValue`, status and `LimitMin/LimitMax`. When the editor opens, every
  test is evaluated from the copied readings against the new version, in dependency order (§4.8), as
  it already evaluates every result on load. Limits therefore always come from the new version.
* **Previous value:** `PreviousValue` is the last session's stored result when the test id matches
  and its `resultUnit` is unchanged; otherwise null, so the drift flag (`IsSharpChange`) doesn't
  compare unlike quantities.
* **Notice** when the version or the matched layers differ from the root (full) session's: "Started from
  the 12 March 2027 test (CT annual survey v2). This test uses v3: 2 added, 1 removed, 3 changed.
  Readings were copied where the test and reading still exist." (`SuiteDiff.Summary`, §7).
* The last session may be a legacy (v1) session; nothing changes in the rules.

Edge cases:

| Case | Behaviour |
|---|---|
| Re-opening a draft test session, completing it, amending a signed one | Always its stamped version and layers, even if retired or the user's assignment changed since. Amendments are allowed on legacy sessions too (board Q2) |
| Start from last | Fresh suite assignment; readings matched by (test id, input id); results and limits re-evaluated, never copied; notice when the version differs (§6.1) |
| Start from last or Copy previous readings after a retest | Each test from its newest stored result in the last full test session and the Complete sessions after it; the retested tests from the retest, the others from the full session (§6.1) |
| A retest of a retest; two retests of one session | Each test from the newest session that holds it |
| A full test session newer than a retest | The full session wins for every test; the older retest is not read |
| A retest of an older session, completed after a newer full session | It adds only its own tests on top of the newer full session |
| A retest whose original was deleted | Still a retest when it holds fewer tests than its suite: it adds only its own tests |
| A test session saved back to Draft | Never a source |
| A test renamed between the full session and a retest | Matched through its previous ids; the retest's result is used |
| Previous values and the report's Previous and Change columns | Unchanged (the unit's newest other Complete test session; decision Q11 (b)) |
| Retest Failed | The original session's version and layers (`retest`) so results compare like for like. The retest holds the failed tests (empty, as today) **plus their transitive dependants** (§4.8), pre-filled with the original readings so they re-evaluate from the new values. Tests a retested test references but that aren't in the retest are read from the original session's stored results (read-only, labelled "from the <date> test") |
| Unit make/model edited after a session | That session keeps its stamped layers |
| Another physicist opens someone's draft test session | Stamped version; their own pin doesn't apply |
| Pinned user is an administrator trying a new release | Same rules; a release pin is how a release is trialled in Stage A |
| Practice default changed while sessions are in draft | Drafts keep their version; new sessions get the new default |
| Unit modality stored in a legacy spelling | `Modalities.Normalize` before lookup; an unknown value is not testable |
| Pin to a release that is later retired | Pin row kept (history), inactive; falls back as in 1 |
| User deleted | Their pin row is deleted with them (§2.1) |
| Seed pending or failed | Session-creating and editing actions disabled; viewing works (§2.3) |

The unit's Testing tab shows the suite assignment: "CT annual survey v3 · release 'Spring 2027'
(pinned) · overrides: Siemens, Siemens Ysio Max" (replacing today's "Protocol: … (v1) · file").

---

## 7. Version diff

`SuiteDiff.Compare(SuiteDefinition a, SuiteDefinition b)` — any two versions of the same suite,
drafts included, either order. Tests are matched by id.

* **Header:** name, description, equipment, general notes, suite constants (added / removed /
  changed by id).
* **Tests added and removed** (id, name, section).
* **Tests changed**, field by field with old → new: name, section, position (moved within or across
  sections), kind, reference, criteria, result unit, decimals, **formula**, **limits** (`min`, `max`,
  `pass`), **dependsOn** (derived cross-test references, §4.8), inputs (keyed:
  `inputs[kv80].nominal`, input added / removed / reordered), walkthrough fields, manufacturer
  notes, sample.
* **Formulas and limits** are compared on their token streams: a whitespace-only edit is reported as
  "formatting only" and not counted; `5` vs `5.0` is equal.
* **Overrides:** layers matched by (make, model): added / removed layers, and within a layer ops
  matched by target id (added, removed, changed — with the field paths a patch sets).
* Output: a `SuiteDiff` record (`HeaderChanges`, `Added`, `Removed`, `Changed[TestChange(Id, Name,
  FieldChanges[(Path, Old, New)])]`, `OverrideChanges`) and `Summary()` text such as
  "2 added, 1 removed, 3 changed (formula 1, limits 2, references 1); overrides: Siemens changed".
  The summary is the publish audit value and the Start-from-last notice. `ReleaseDiff` lists
  per-modality version changes between two releases.

---

## 8. JSON import / export

### 8.1 File format (`*.olympus-suite.json`, one suite version)

```json
{
  "format": "olympus-test-suite",
  "schemaVersion": 1,
  "exportedAt": "2026-11-08T14:02:11Z", "exportedBy": "Admin", "app": "Olympus 2.x",
  "suite":   { "modality": "X-Ray (Room)", "name": "Radiographic room annual survey", "description": "…" },
  "version": { "number": 3, "state": "Published", "publishedDate": "…", "changeNote": "…", "contentHash": "…" },
  "definition": {
    "equipment": ["…"], "generalNotes": ["…"],
    "constants": [ { "id": "mmAlPerMmCu", "value": 30.5, "unit": "", "label": "mm Al per mm Cu" } ],
    "tests": [
      {
        "id": "kvpAccuracy", "name": "kVp accuracy", "section": "Generator", "kind": "numeric",
        "reference": "AAPM Report 74", "criteria": "Within ±5 % of the set value at every station.",
        "inputs": [ { "id": "kv80", "label": "Measured at 80 kVp set", "unit": "kVp", "nominal": 80 } ],
        "formula": "({kv80} - {kv80.target}) / {kv80.target} times 100",
        "resultUnit": "%", "decimals": 1,
        "limits": { "min": "-5", "max": "5" },
        "walkthrough": { "purpose": "…", "equipment": ["…"], "steps": ["…"], "notes": ["…"],
                         "manufacturerNotes": [ { "make": "Siemens", "model": "Ysio Max", "note": "…" } ] },
        "sample": { "spread": 0.012, "bias": 0.004, "absolute": false, "scale": 1, "style": null }
      }
    ],
    "overrides": [ { "make": "Siemens", "model": null, "note": "", "ops": [ { "op": "patch", "id": "kvpAccuracy", "set": { "limits": { "max": "4" } } } ] } ]
  }
}
```

* `limits` values are formula strings (`"5"`, `"0.1 times {kv80.target}"`,
  `"{test.ctdiW.result} times 1.1"`); `pass` is a boolean formula string. Checklist tests have
  `"kind": "checklist"`, `inputs` as items, and no formula/limits.
* `definition` is exactly what `TestSuiteVersions.Definition` stores; the envelope is export-only.
* **Versioning:** `schemaVersion` is the file format (not the suite's version number). A reader
  accepts its own and older schema versions (upgraded step by step in code) and refuses a newer one
  ("made by a newer Olympus"). Unknown properties are **errors**, with their JSON path — real tests
  will be hand-written as JSON until the Stage B designer, so typos must surface.
* **Import always creates a draft suite version** (never published), for the suite of
  `suite.modality` (created if missing). If that suite already has a draft, import asks to replace
  it. Then the normal validator runs; the administrator reviews, diffs and publishes. Audited.
* Export is available for any version state; a published export includes its hash, and import warns
  if the definition doesn't match it (edited by hand).

#### 8.1.1 Properties

Required = must be present (may still be empty where the type allows). Unknown properties anywhere
are errors. Strings are trimmed; empty optional strings are stored as absent.

| Path | Type | Req. | Default / range |
|---|---|---|---|
| `format` | `"olympus-test-suite"` | yes (file) | — |
| `schemaVersion` | integer | yes (file) | 1; ≤ the reader's version |
| `exportedAt`, `exportedBy`, `app` | string | no | informational, ignored on import |
| `suite.modality` | string | yes | normalised to one of the 14 canonical modalities, else error |
| `suite.name` | string | yes | non-empty, ≤ 200 |
| `suite.description` | string | no | — |
| `version.number`, `.state`, `.publishedDate`, `.changeNote`, `.contentHash` | int, string, ISO-8601, string, hex | no | informational; `contentHash` checked as above |
| `definition.equipment`, `.generalNotes` | string[] | no | `[]` |
| `definition.constants[]` | object[] | no | `[]` |
| `…constants[].id` | string | yes | name rule, not reserved, unique (case-insensitive) |
| `…constants[].value` | number | yes | finite |
| `…constants[].label`, `.unit` | string | no | — |
| `definition.tests[]` | object[] | yes | ≥ 1 test |
| `…tests[].id` | string | yes | test-id rule (§1), unique |
| `…tests[].name` | string | yes | non-empty, ≤ 200 |
| `…tests[].section` | string | no | `"General"` |
| `…tests[].kind` | `"numeric"` \| `"checklist"` | no | `"numeric"` |
| `…tests[].reference`, `.criteria` | string | no | — |
| `…tests[].inputs[]` | object[] | yes | ≥ 1; for checklist the items |
| `…inputs[].id` | string | yes | name rule, not reserved, unique in the test |
| `…inputs[].label` | string | yes | non-empty |
| `…inputs[].unit` | string | no | display label (§4.4) |
| `…inputs[].nominal` | number | no | finite; absent = no target (E303 if `.target` is used) |
| `…tests[].formula` | string | numeric: yes; checklist: forbidden | §4 |
| `…tests[].resultUnit` | string | no | display label |
| `…tests[].decimals` | integer | no | 2; 0–6 |
| `…tests[].limits` | object | no | absent = no limits; checklist: forbidden |
| `…limits.min`, `.max` | string (numeric formula) | no | absent = open; not with `pass` |
| `…limits.pass` | string (boolean formula) | no | not with `min`/`max` |
| `…tests[].walkthrough` | object | no | empty walkthrough |
| `…walkthrough.purpose` | string | no | — |
| `…walkthrough.equipment`, `.steps`, `.notes` | string[] | no | `[]` |
| `…walkthrough.manufacturerNotes[]` | `{ make: string (req.), model: string\|null, note: string (req.) }` | no | `[]` |
| `…tests[].sample` | object | no | absent = demo data uses the defaults below |
| `…sample.spread` | number | no | 0.05; ≥ 0 |
| `…sample.bias` | number | no | 0 |
| `…sample.absolute` | boolean | no | false |
| `…sample.scale` | number | no | 1; > 0 |
| `…sample.style` | `null` \| `"linearity"` \| `"repeat"` | no | null (§8.3) |
| `definition.overrides[]` | object[] | no | `[]` |
| `…overrides[].make` | string | yes | non-empty |
| `…overrides[].model` | string \| null | no | null = every model |
| `…overrides[].note` | string | no | — |
| `…overrides[].ops[]` | object[] | yes | ≥ 1; shapes in §3.1 |

### 8.2 Legacy protocol import

A file with `unitType` and `tests[].method` and no `format` is a **legacy protocol** (today's
`TestProtocols/*.json` shape). Import maps it with the seed mapper (§8.3) into a new draft. This is
also how the practice's real tests can arrive in the old format.

### 8.3 Mapping from `TestProtocols/*.json` to seed v1

| Legacy | Suite definition |
|---|---|
| `unitType` | `suite.modality` (normalised) |
| `name`, `description`, `equipment`, `generalNotes` | header, unchanged |
| `version` | recorded in `Source` / change note only |
| test `id`, `name`, `section`, `reference`, `criteria`, `resultUnit`, `walkthrough` (incl. `manufacturerNotes`) | unchanged |
| test `decimals` | unchanged; clamped to 0–6 with a warning if outside (today's compare clamps the same way) |
| test `sample` (`spread`, `bias`, `absolute`, `scale`) | unchanged, plus `style` (below) |
| test `inputs` (`id`, `label`, `nominal`, `unit`) | unchanged (one reading each) |
| `limits.min` / `limits.max` numbers | formula strings of the same numbers (invariant, round-trip) |
| no `overrides` | `[]` (manufacturer notes stay walkthrough content in Stage A — board Q5) |

Methods become formulas over the test's inputs `a, b, …` (today each method works across all of a
test's inputs):

| Method (count in shipped files) | Formula |
|---|---|
| `value` (49) | one input: `{a}`; several: `mean({a}, {b}, …)` |
| `percentError` (13) | `worst(({a} - {a.target}) / {a.target} times 100, …)` (one input: no `worst`) |
| `deviation` (5) | `worst({a} - {a.target}, …)` |
| `cov` (2) | `sd({a}, {b}, …) / mean({a}, {b}, …)` |
| `linearity` (2) | with `p = {a} / {a.target}` per input: `(max(p…) - min(p…)) / (max(p…) + min(p…))` written out |
| `checklist` (16) | `"kind": "checklist"`, inputs become items |

`sample.style` is set to `linearity` / `repeat` for the two methods whose demo readings
`DemoDataService` generates differently today, so demonstration data doesn't depend on `method`.

**Known behaviour differences**, all outside realistic data:

* `linearity` with a negative target is computed instead of Incomplete ("At least two readings with
  positive targets are needed.");
* `linearity` with max + min = 0 becomes Incomplete (E302 division by zero) instead of 0;
* `cov` with a mean that is near zero but not exactly zero (|mean| < 1e-12): today Incomplete
  ("The readings average to zero."); the formula gives a very large finite value, so the test Fails;
  an exact zero is E302 (Incomplete) as before;
* **detail texts** change: `cov`'s "Mean …, SD …", `value`'s "Average of N readings" and
  `linearity`'s "Per unit: <min> – <max>" become empty (the formula engine has no method-specific
  details); `percentError`/`deviation` keep "Worst: <input label>" (§4.5).

Values and statuses are otherwise identical — proven by the differential test in Step 3, which lists
the first three differences as expected exceptions.

---

## 9. Steps 2–6 against this spec

Each step is its own branch and PR, 0 errors / 0 warnings, full `dotnet test` green, board OK before
the next. Estimated new unit tests in brackets (suite today: 529).

| Step | Delivers | Spec | Tests |
|---|---|---|---|
| **2. Model and persistence** | `Models/Testing/Suites/` (`TestSuite`, `SuiteVersion`, `SuiteDefinition`, `SuiteTest`, `SuiteInput`, `SuiteLimits`, `SuiteConstant`, `OverrideLayer`, `OverrideOp`, `Release`, `ReleaseItem`, `UserReleasePin`); `SuiteManager`, `ReleaseManager`, `Data/AppSettings.cs` with their tables, indexes and columns; `LegacyProtocolMapper` (incl. fallback reasons); `SuiteSeeder` (`SuiteSeedPending`, `TryBackupBeforeUpgrade`, `EnsureCreated(includeSuites)` as callable functions, seed failure and postponed state, back-fill), **tested against `TestDatabase` only (passing `includeSuites: true` explicitly); `EnsureCreated(includeSuites)` defaults to `false` and every existing caller (`App.axaml.cs:89`, `BackupService.cs:408`, `EquipmentManager.cs:184`) keeps today's behaviour; the `App` start-up hook is not wired in this step, so no real database is seeded**; pin deletion in `UserManager.DeleteUser`; glossary rows and architecture decision rows for the new concepts. Nothing in the UI changes yet. | §1, §2, §8.3 | migration (fresh, old DB, idempotent, re-run), **parameterless `EnsureCreated()` on an old database creates no suite table and no `SuiteSeedCompleted` marker**, `SuiteSeedPending` cases, backup failure postpones, seed failure rolls back and retries, restore of a pre-upgrade DB re-seeds, seed of all 14 files, back-fill incl. unknown `UnitType`, mapper per method, each fallback reason, one-draft index, pin deleted with user (~35) |
| **3. Formula engine** | §4 in `Models/Testing/Formulas/` incl. `SuiteDependencyGraph` and cross-test results; `SuiteTestEvaluator` returning today's `TestEvaluation` and evaluating a resolved suite in dependency order. | §4 | lexer/parser/validator/evaluator per construct and error code; rounding (compare at `d`, store at `d+2`, ToEven midpoints, 1e-9 boundary, default 2); known QC values: kVp accuracy, HVL by log interpolation, CTDIw/CTDIvol (CTDIvol via `{test.ctdiW.result}`), CT noise, timer, reproducibility; **cross-test**: order, cycles (direct, indirect, through limits), self-reference, checklist target, Incomplete/Failed/Not performed propagation, stored-value rounding; **differential test**: every shipped test × seeded random readings, old `TestEvaluator` vs mapped formula, equal value (1e-9) and status, plus a cross-test differential (generated suites where B uses `{test.a.result}`, checked against direct computation); parser/validator **fuzz** with random reference graphs incl. cycles: never throws, never loops, every cycle reported (~90) |
| **4. Versioning, diff, import/export** | Lifecycle and immutability in `SuiteManager` (one draft, publish, retire, hash over stored definition); `SuiteValidator` incl. override conflicts and cross-test checks per scope (§3.2); `SuiteResolver`; `SuiteDiff` (incl. `dependsOn`), `ReleaseDiff`; `SuiteJson` import/export + legacy import; JSON Schema file from §8.1.1. | §3, §5, §7, §8 | state transitions and refusals, published-is-immutable, hash (incl. schema-upgrade stability), each override op and conflict incl. S407 and I506, layer removing a referenced test, diff categories, JSON round-trip (export → import → diff empty), schema-version refusal, unknown-property errors, every §8.1.1 default (~40) |
| **5. Releases and assignment** | Release lifecycle, practice default (coverage warning), pins, `ResolveFor`; Start from last (§6.1), retest with dependants; testing dialog (dependants re-evaluate), report, previous-readings copy, demo data and `UnitTestingViewModel` on `ResolvedSuite`; session stamping; migration self-check; **flips the `EnsureCreated` default to `true` and wires the `App` start-up hook (§2.3: backup → `EnsureCreated` → seed), only after the Step 3 differential test is green (board Q8)**; every `TestProtocolService.For` caller moved to the session's stamped version or the suite assignment: `UnitTestingViewModel` (lines 80, 221, 314, 336), `DemoDataService.cs:287`, **`SaveSeriesViewModel.cs:294`** (image-series test picker), **`SiteViewModels.cs:253`** (site batch reports); `TestEvaluator`/`TestProtocolService` left only as legacy mapper/reader. | §5 (releases), §6, §2.3 step 7 | every row of §6's edge-case table; Start from last across versions (removed test, removed/added input, changed limits, changed unit); retest with dependants; golden: demo-data sessions re-evaluate identically; self-check at stored precision; existing `TestingTests` moved onto suites (~40) |
| **6. Admin screens and docs** | Admin-only **Test Suites** page (tabs Suites, Releases): versions list, new draft from…, a simple form-based draft editor (header, tests list with add/remove/move, test form incl. inputs grid, formula and limit text boxes, live problems list), override layers (pick make/model, then per test remove / replace / patch selected fields with base values shown), publish (problems, warnings to acknowledge, diff, change note), retire, diff dialog, import/export; Releases tab (items per modality, template "Standard", publish, retire, set as practice default with coverage warning); Admin › Users release pin; seed failure / fallback banner with Try again. `PageOpeningTests`; glossary, architecture, CODEBASE §8 rewrite, `formula-language.md` Stage A markers; final `--no-incremental` build and full test run. | all | view-model tests for the done walkthrough (create suite → add tests incl. a cross-test result → override → publish → release → default → pin → diff → export/import), banner states (~18) |

Step 2 builds the seeder and the mapper but never runs them on a real database; Step 3's
differential test proves the mapped formulas, and only then does Step 5 connect the start-up seed
(board Q8). Cross-test results add about a day to Step 3 (graph, order,
propagation, tests) and half a day to Step 5 (dialog re-evaluation, retest dependants).

---

## 10. Documentation changes (made with the code, not in this step)

* **glossary.md** (Step 2, rows appended): test suite, suite version, suite definition, draft /
  published / retired (suite version and release), override layer, override op, resolved suite,
  formula, formula variable (not "reference" — already overloaded: test `reference`, reference
  model, reference comparison), **suite constant**, **cross-test result**, release, practice default
  release, **release pin**, report-template reference, **suite assignment**. "Overloaded words"
  gains:
  * **version** (suite version · release · test session version (amendment) · protocol version
    (legacy) · `schemaVersion`);
  * **draft** (test session · suite version · release);
  * **retired** (suite version · release · test instrument);
  * **override** (override layer · interval override · radionuclide data-folder overrides; a changed
    target is not an override);
  * **constant** (suite constant · shielding constants · dose rate constant);
  * **pin** (release pin; floorplan markers are never "pins");
  * **assignment / assigned** (suite assignment · assigned site);
  * the existing **test** row gains "test suite (the tests for a modality); the xUnit project is the
    unit-test project, never a suite".

  "Known drift": `TestProtocol` / "Protocol:" label → test suite, until the legacy names go;
  `TestSessions.ProtocolName/ProtocolVersion` columns hold the suite name and version number.
* **architecture.md**: D6 marked *superseded by D31*; D31 versioned suites as JSON snapshots in the
  database (publish = immutable, hash over the stored definition); D32 formula language (Typst-math
  subset, pure engine, Incomplete on error, cross-test results in dependency order); D33 releases,
  practice default, release pins, stamped sessions; D34 overrides as delta layers inside the
  version; D35 seed before-upgrade backup in `App` before `EnsureCreated` (D10 kept). §5.1, §5.4
  (session stamping), §5.6 and §13 ("Real tests for a unit modality" → Test Suites page or import)
  updated.
* **CODEBASE.md** §3.3 tables, §8.1–8.5 rewritten, new §8.18 Test suites; §14.2 recipes; §14.3 gains
  the seed-in-tests note (`TestDatabase.Create()` seeds 14 suites).

---

## 11. Departures from the plan and the 2026-11-07 design (S1 + S2)

| Plan / 2026-11-07 design | Stage A | Why |
|---|---|---|
| Typesetting, `MathBlock`, `FormulaEditor` in S1 | Text only; Stage B | Designer UI is Stage B; formulas stay Typst-valid |
| Full language (cases, sum, physics helpers, `{test.*}`, `{unit.*}`, `when`, multi-reading inputs) | Subset §4 **plus `{test.<id>.result}`** (board Q1); rest deferred (§4.7) | The plan's subset, what the seed mapping needs, and cross-test results the board asked for now |
| `readings: "1" \| "3" \| "n"` | One reading per input | Today's dialog and data are one reading per input |
| Many drafts per suite; number at creation | One draft; number at publish (board Q4) | No draft-vs-draft conflicts; no gaps in numbering |
| `Users.ReleaseID` pin; draft releases pinnable | `UserReleasePins`; published releases only; pin to a whole release (board Q3) | Ownership of `Users`; who/when pinned; nothing unpublished reaches a session |
| Report template version per release item | One `ReportTemplate` text per release (`standard`) | Templates are Stage D |
| Manufacturer notes → `patch` ops | Kept as walkthrough content (board Q5) | Behaviour identical today; Stage C revisits |
| Override match (design open) | Unit make/model text (board Q6) | Always present; reference-model renames already rename units |
| Seed release needs an administrator | "Imported protocols" published and made default automatically (board Q7) | Reproduces today exactly; the first real release is an admin action |
| Rename data-folder `TestProtocols/` | Leave files untouched | Never alter user files in a migration |
| **Plan Step 5:** "existing test sessions switch from placeholder tests to the assigned suite version"; completed sessions "as-is, **read-only**" | Completed sessions keep stored results, linked to v1, never re-evaluated; **amendments stay allowed**; pre-upgrade Draft test sessions finish on v1 (board Q2, OLY-3 #14) | D14 amendments are a clinical need; v1 is identical to today's protocols, so nothing changes for those sessions |
| Today: a newer embedded protocol shipped with the app replaces the data-folder copy | **App updates no longer change tests.** After the seed, test changes arrive only as a new suite version (import or editor) and a release (OLY-3 #15) | Published versions are immutable and sessions are stamped; silent test changes on update would break both. New sample protocols ship as importable files |
| Plan: seed on first start-up as soon as the model exists (Step 2) | Step 2 builds and tests the seeder on `TestDatabase` only (`EnsureCreated` defaults to `false` until then); **Step 5** flips the default and wires the `App` start-up hook, after the Step 3 differential test is green (board Q8, OLY-13) | No real database is seeded with formulas the engine hasn't proven; no versioned seed marker needed |
| `previousIds` rename, test library, release notes panel, sandbox try, images | Deferred to B/C | Designer features |

---

## 12. Board decisions and risks

**Decisions** (board, OLY-8; Q8 added in OLY-13):

| # | Question | Decision |
|---|---|---|
| Q1 | How much Typst syntax in Stage A? | §4 subset, **with cross-test results `{test.<id>.result}` added now** (§4.8). `{unit.*}`, `cases` and the rest of §4.7 stay deferred. |
| Q2 | Completed sessions keep placeholder results? | Yes: kept as stored, linked to the imported v1, never re-evaluated; **amendments stay allowed**. Accepted departure from the plan's "read-only" default (§11). |
| Q3 | Pin a user to a release or a per-modality suite version? | A whole release. Per-modality pins could be added later as a second table without changing the rules' order. |
| Q4 | One draft per suite at a time? | Yes. |
| Q5 | Manufacturer notes: walkthrough content or override ops at seed? | Keep as walkthrough content; revisit in Stage C. |
| Q6 | Match overrides on make/model text or reference-model link? | The unit's make/model text. |
| Q7 | Seed publishes "Imported protocols" and makes it the default automatically? | Yes. |
| Q8 | When is the start-up seed connected (OLY-9 N2)? | **Step 5**, after the Step 3 differential test is green. Step 2 builds and tests `SuiteSeeder` on `TestDatabase` only and does not wire the `App` hook; until then `EnsureCreated` defaults to `false` for all existing callers (OLY-14 R1). The versioned-seed-marker alternative was not chosen (board, OLY-13). |

**Risks**

| Risk | Mitigation |
|---|---|
| New evaluator disagrees with the old one on real data | Differential test over every shipped test (Step 3), golden demo-data test (Step 5), migration self-check at stored precision on the user's database (§2.3) |
| Migration on the user's database | Before-upgrade backup ahead of any schema change (postponed if it fails), additive only, one seed transaction, idempotent marker, visible failure with retry, user files untouched |
| Seed falls back to a built-in protocol and hides a physicist's local edits | Fallback reasons listed (§2.3 step 5), shown on the admin page and in `Source`; the local file stays importable |
| App updates no longer deliver test changes (§11) | Release notes say so; new sample protocols ship as importable files; Stage B designer |
| Cross-test results create hidden coupling between tests | Cycles and dangling references are validation errors per scope; `dependsOn` in the diff and publish audit; dependants re-evaluate live; retest includes dependants |
| Hand-written suite JSON before the designer exists | Strict import (full property table, unknown properties, schema version), full validator, import only to draft |
| Override conflicts confuse administrators | Every scope resolved and validated; errors name the layer, test and field; shadowed changes need acknowledgement; hidden changes under `remove` reported |
| A practice default without a suite for some modality disables testing | Coverage confirmation on "Set as practice default" (§5) |
| `TestSessionEditorViewModel` (~0.8 k lines) grows in Step 5 | Feed it a `ResolvedSuite`; dependency ordering lives in `SuiteTestEvaluator`, not the view model |
| Step 6 "minimal" screens creep toward the Stage B designer | Forms and text boxes only; no drag/drop, typesetting or wizard |
| Typst fidelity expectations | Documented subset; anything else is an explicit "not supported in this version" error |
