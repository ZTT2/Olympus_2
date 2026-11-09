# Technical debt elimination — design

Date: 2026-11-09 · Status: awaiting review · Profile: Desktop sessions on `master`

## 1. Goal and agreed constraints

Remove the technical debt found on 9 Nov 2026 so that the code is cleaner, the architecture has one way
of doing each thing, the app is faster and kinder to its user, and every current feature still works.

Decisions taken with the user before this plan was written:

| Question | Decision | Consequence |
|---|---|---|
| In-flight features (test suites Step 5 / Stage B, multi-user sync) | Work around them | `Models/Testing/**`, `TestSessionEditorViewModel`, `Data/SyncStore.cs`, `Olympus.Sync*` are not restructured. Merging the two formula engines stays in Stage B. |
| Databases that must survive | Only the dev database | Schema changes still upgrade in place, but need proving only on the dev database and the test fixtures. |
| Pain points | Start-up and page switches · hidden or confusing errors · build and test cycle time · risky large files | All four are in scope, ranked by measured cost. |
| Who does the work | Desktop sessions, sequential, committing to `master` | Steps are ordered, not parallel; one full build and test run per step. |
| Structure | A: foundations first, then one pass per module | Each file is opened once and retested once. |

**Behaviour contract.** No step may change what a feature does. The proof for each step is: the full
test suite passes, `PageOpeningTests` passes, and for steps that touch a page, a short manual check of
that page in the running app (CLAUDE.md §5). Before code is moved out of a large class, every public
command of that class must have at least one test; a missing one is written first.

## 2. Baseline (measured 9 Nov 2026, this branch)

| Measure | Value |
|---|---|
| History | 156 commits since 1 Nov 2026 |
| App code | 68,100 lines (`.cs` + `.axaml`, tests excluded); tests 29,600 lines |
| Clean build, 5 projects | 9 s, 0 warnings, 0 errors |
| Full test run | 1,884 tests pass (1,842 app + 42 sync service) in **5 min 33 s** |
| Where test time goes | 300 of 322 s in the five folders whose tests build a database (`ViewModels`, `Integration`, `Imaging`, `Sync`, `Suites`: 921 tests, about 0.3 s each); the 708 pure tests (`Calculation`, `Floorplan`, `Formulas`, `SuiteFormulas`) take 3 s in total |
| Slowest test class | `Sync.FixtureMigrationTests`, 43 s for 20 tests |
| **After wave 0** (template test database) | 1,893 tests pass (1,851 app + 42 sync service) in **2 min 1 s**; clean build 7 s |
| **After wave 1** (file splits, shared read-only fixtures) | 1,893 tests pass in **1 min 43 s**; clean build 8 s; largest app `.cs` file 864 lines (`TestSessionEditorViewModel.cs`, left for test suites Step 5), next 786 |
| **After wave 2** (foundations, two fix rounds) | 1,934 tests pass in 1 min 38 s; clean build 8 s; raw connections outside `Db.Open`: 0 files (was 6) |
| **After wave 3** (static managers) | 1,934 tests pass; test time not comparable (2 min 9 s while another checkout's test run shared the machine); clean build 11 s; instance managers: 2 (`SuiteManager`, `ReleaseManager`, left for test suites), was 8 |
| **After wave 4a** (pilot module pass: Test Equipment, Daily QC; one review fix round) | 1,945 tests pass in 1 min 45 s; clean build 10 s; `catch (Exception` under `ViewModels/`: 138 (was 148); files writing to the console: 42 (was 43); view models referencing SQLite: 19 (was 21) |
| **After waves 4b and 4c** (every remaining page; one review fix round) | 2,020 tests pass in 1 min 56 s; clean build 7 s; `catch (Exception` under `ViewModels/`: 41 (was 138); files writing to the console: 3, all in the in-flight test suites area (was 42); view models referencing SQLite: 5 (was 19) |
| **After wave 5** (structure: Equipment Manager unit tabs, shielding design editor children) | 2,056 tests pass in 1 min 56 s; clean build 10 s; on the stress database, selecting a unit 17 ms → 15 ms and opening the Equipment Manager 15 ms → 11 ms; `EquipmentManagerViewModel` 862 lines over four files (was 1,075) with two more unit tab view models; `ShieldingDesignEditorViewModel` 1,526 lines over six files (was about 1,670) with two child view models |
| **Final** (wave 6: documents, master merged in, whole-branch review) | 2,205 tests pass (2,163 app + 42 sync service; 149 came with master) in 2 min 2 s; clean build 10 s, 0 warnings; on the stress database the schema check takes 4–6 ms, selecting a unit 20–27 ms, and the Equipment Manager, Dashboard and Follow-ups pages open in 53, 57–72 and 29–31 ms (two idle runs; the same range as the baseline); largest app `.cs` file 864 lines (`TestSessionEditorViewModel.cs`, in-flight area), next 735; `catch (Exception` under `ViewModels/`: 41 (was 148); console writes: 4 lines in 3 in-flight files (was 90 in 37 files); view models referencing SQLite: 5 (was 21); raw connections outside `Db.Open`: 0 (was 6). Start-up to window in the real app: not measured (Rider is open on the main checkout). |
| Schema check at start (`DatabaseSchema.EnsureCreated` on an existing database) | 5 ms on the stress database, 6 ms on a small one: a schema-version fast path is not worth building |
| Page loads on the stress database (3,000 units, 30,000 test sessions; view model and queries only) | Dashboard 47 ms · Equipment Manager 11 ms · Follow-ups 36 ms · select a site and a unit 14 ms |

A simple database test (`WindowPresetManagerTests`: 20 tests, 7.1 s) costs 0.35 s per test, nearly all of
it `DatabaseSchema.EnsureCreated`. The app pays the same schema cost at every start.

## 3. Debt register

Priority = (Impact + Risk) × (6 − Effort), each 1–5. Higher is sooner.

| # | Debt | Evidence | I | R | E | Score |
|---|---|---|---|---|---|---|
| 1 | Slow test loop | Every `TestDatabase.Create()` (396 call sites) builds and migrates a database from nothing | 4 | 2 | 1 | 30 |
| 2 | Failures hidden from the user | 148 `catch (Exception)` in view models; 47 only write to the console and show an empty list | 4 | 5 | 3 | 27 |
| 3 | Connections that bypass `Db.Open` | 6 private openers and `AdminViewModel` have no busy timeout; one builds its own connection string | 2 | 3 | 1 | 25 |
| 4 | No local build rules | Warnings fail only in CI; no `.editorconfig`; versions repeated in 5 project files | 2 | 3 | 1 | 25 |
| 5 | Documents that are no longer true | Decision numbers D31 ×4, D32 ×2, D33 ×2, D36 ×2; contradictory audit paragraph in architecture.md §6.2; stale §2.2 counts; duplicate line in CODEBASE.md §14.1 | 2 | 3 | 1 | 25 |
| 6 | Large classes, first stage (split into partial files) | 7 files over 800 lines | 3 | 2 | 1 | 25 |
| 7 | Slow start | No schema version: all `CreateTables`, a `quick_check` and the scheduled backup run before the window appears | 3 | 3 | 2 | 24 |
| 8 | Database work on the UI thread | Pages load in their constructors; selecting a unit runs about 6 queries and decodes a photo; sign-in hashes 600,000 rounds on the UI thread | 4 | 3 | 3 | 21 |
| 9 | Dead weight | EF Core referenced and unused; `Data/*.db`, `.idea/`, `*.DotSettings.user` tracked; stale project items | 2 | 2 | 1 | 20 |
| 10 | Large classes, second stage (extract child view models) | `ShieldingDesignEditorViewModel` 1,864 · `FloorplanCanvas` 1,878 · `EquipmentManagerViewModel` 1,013 · `AdminViewModels` 888 | 4 | 4 | 4 | 16 |
| 11 | Logging without levels | 91 `Console.WriteLine("[Olympus] …")` beside 62 `LogService` calls | 2 | 2 | 2 | 16 |
| 12 | Query plans | Two `CAST(SiteID …)` filters skip `IX_Units_Site`; hot lookups on `TestIssues`, `UnitReports`, `ClientSites`, `CalendarTasks`, `TestSessionInstruments` have no index | 2 | 2 | 2 | 16 |
| 13 | Two date formats | 44 `ToString("yyyy-MM-dd")`, `Db.Value` writes round-trip "O", the calendar has its own `IsoFormat` | 1 | 2 | 1 | 15 |
| 14 | Mixed manager styles | 6 stateless instance managers (68 `new XManager()` calls) beside static ones | 2 | 1 | 2 | 12 |
| 15 | Repeated view-model code | 42 copies of the grid-column options lambda; 32 hand-built toast chains; `AddSiteViewModel` and `EditSiteViewModel` | 2 | 1 | 2 | 12 |
| 16 | Label drift | About 12 rows in glossary.md "Known drift" are on-screen text | 2 | 1 | 2 | 12 |
| 17 | Naming | `Sites` / `Units` name one record; `Units.id`; `GlobalConfig.currentUser`, `appState = "Design"` | 2 | 1 | 3 | 9 |

Left in architecture.md §12, not in this plan: two formula engines (Stage B), verification photos repeated
in each backup ZIP (needs a restore design first).

## 4. Target shape

Six small shared pieces. Everything in Phase 2 is "apply these to one module".

**4.1 One way to reach the database.** `Db.Open` is the only place that creates a `SqliteConnection`
(exceptions: `BackupService` and `SuiteSeeder`, which open *other* files). The connection string is built
once per database path and carries `DefaultTimeout`, replacing the `PRAGMA busy_timeout` sent on every
open. `GlobalConfig.UseDatabase(path)` replaces `appState = "Design"` and `dbLocation_test`. Dates are
written and read through one `IsoDate` helper.

**4.2 A schema version.** `DatabaseSchema.Version` is stored in `PRAGMA user_version`. When the stored
number equals the code's number, start-up runs one query and skips every `CreateTables`. A guard test
compares the schema of a fresh database with a stored snapshot and fails with "raise
`DatabaseSchema.Version` and refresh the snapshot" when they differ, so the number cannot be forgotten.
The same rule covers the sync schema step: it changes with the version.

**4.3 Reads off the UI thread, behind one helper.** Managers stay synchronous (SQLite has no true async
I/O, and 1,400 tests call them directly). View models call them through `Loader`:

* in the desktop app it runs the read on the thread pool and applies the result on the UI thread;
* with no desktop lifetime (headless tests, design time) it runs inline, as decision D10 already does
  for logging and backups, so existing view-model tests keep working unchanged;
* a load superseded by a newer one is dropped (`LatestOnly<T>`, already used by the DICOM Viewer).

Only reads move. Writes stay where they are: short, single-transaction, on the calling thread, so
transactions, the audit trail and the crash handler's draft save behave exactly as now.

**4.4 One page lifecycle and one error path.** `PageViewModel` gains `IsLoading`, `LoadError` and a
`RetryCommand`. A failed load keeps the data already on screen, logs the exception with its stack through
`LogService.Error`, and shows a shared error banner with Retry. Commands run through one `RunCommand`
helper that maps exceptions to messages in one table (`UnauthorizedAccessException` → no permission;
`InvalidOperationException` / `ArgumentException` → the manager's own text; a busy database → try again;
anything else → a general message, logged). View models no longer name `SqliteException`.

**4.5 Small view-model helpers.** `GridColumns` (the read-only, resizable, sortable text column in one
call), `Notify` on the base class (one toast style; no toast for a cancelled dialog),
`BulkObservableCollection.ReplaceAll` (one change notification per reload instead of one per row),
`FilteredList<T>` (the "nothing at all" and "filter hides everything" states), a photo loader that
decodes to the displayed width on the pool with a small cache.

**4.6 Ratchets.** One test class, `DebtRatchetTests`, reads the source like `PageLayoutGuardTests` does.
Each rule has an allow-list of files still exempt. The test fails when an unlisted file breaks a rule
*and* when a listed file no longer does, so each list can only shrink. Rules: no `new SqliteConnection`
outside 4.1's exceptions; no `Console.WriteLine` outside `LogService` and `Program`; no
`using Microsoft.Data.Sqlite` under `ViewModels/` or `Views/`; no source file over 800 lines; the count of
`catch (Exception` under `ViewModels/` may only fall.

## 5. Phases

Every step ends with a commit `Area: one-line summary`. While iterating: incremental build and filtered
tests. One `--no-incremental` build and one full run per step.

### Phase 0 — a fast loop and true documents (2 sessions)

| Step | Change | Done when |
|---|---|---|
| 0.1 | `TestDatabase.Create()` copies a template built once per run (one per variant: plain, with suites) after a WAL checkpoint, instead of calling `EnsureCreated`. Migration tests that need a raw database keep calling it. | All tests pass; the new full-run time is recorded here. Estimate: the run falls by half or more. |
| 0.2 | Review the 35 tests over 1 s (list from the TRX file). Fix avoidable cost: demonstration data added once per class instead of per test; fixture migrations sharing one loaded fixture per schema file. | No test over 3 s without a comment saying why. |
| 0.3 | Remove the two EF Core packages and the csproj comment naming EF Core; remove stale `Folder` and `Compile Update` items; untrack `Data/*.db`, `.idea/`, `*.DotSettings.user` and ignore them. | Build 0/0; publish folder size before and after noted. |
| 0.4 | `Directory.Build.props` (nullable, warnings as errors, shared settings), `Directory.Packages.props` (one version per package), `.editorconfig` holding the conventions of CODEBASE.md §14.1. Count violations of CA1305 and CA1310 first; turn each on only if `dotnet format` can fix it or fewer than 100 remain. | Local build fails on a warning, as CI does. |
| 0.5 | Documents: renumber the six later duplicate decisions to D41–D46 and correct the 12 references outside architecture.md by topic; merge the two audit paragraphs in §6.2 against the `AuditTrail` calls in code; refresh §2.1 and §2.2 (two more projects; current counts); remove the duplicate size-token line in CODEBASE.md §14.1. | Each decision number appears once. |
| 0.6 | Measuring: `LogService.Time(name)` around each start-up step and each page load. A stress fixture for tests (300 sites, 3,000 units, 30,000 test sessions) and perf checks in a `Perf` category, outside the default run. | Start-up and page-open times for the dev database and the stress database recorded here. |
| 0.7 | `DebtRatchetTests` with allow-lists naming today's offenders. | Test passes; lists committed. |

### Phase 1 — foundations (5 sessions)

| Step | Change | Notes |
|---|---|---|
| 1.1 | 4.1: one opener; `UseDatabase`; `IsoDate`; record counts for Admin move from the view model to `Db`; `UnitLabel` moves from `ExportService` into Models (removes a layering row in §12). | Removes two §12 rows. |
| 1.2 | 4.2: schema version and snapshot test. Start-up order becomes: container → version check → theme → window. The integrity check, the scheduled backup and the protocol-file check run on the pool after the first frame; their results are logged as now, and a failed integrity check is also shown in Admin › Backups. Indexes for the hot lookups in row 12, each proven by a test asserting `EXPLAIN QUERY PLAN` uses it on the stress database; small tables get none. Remove the two `CAST(SiteID …)`. | `Units.SiteID` stays `TEXT`. By SQLite's affinity rules a bound integer is compared as text against a text column and can use the index; the plan test in this step confirms it. If it does not hold, the casts stay and an index on the cast expression is added instead. No table rebuild either way. Recorded in "Known drift". |
| 1.3 | Row 14: the six instance managers become static in one mechanical commit (`new X().M(` → `X.M(`, the compiler finds the rest). | Do it when no feature branch is open. Removes the composition row in §12. |
| 1.4 | 4.3 and 4.4: `Loader`, the page lifecycle, `RunCommand`, the message table, the shared error banner in `Styles/Controls.axaml`. First user: sign-in (password check on the pool, button shows progress). | `TestProtocolService`'s cache becomes thread-safe before any read leaves the UI thread. |
| 1.5 | 4.5: the view-model helpers, each with unit tests. No page changes yet. | — |

### Phase 2 — one pass per module (about 10 sessions)

The same five moves for each module, each its own commit, one full run at the end of the module:

1. Split files over 800 lines into partial files by responsibility (no behaviour change; the DICOM Viewer's `.Panels` / `.Saved` / `.Sync` files are the model).
2. Loads through `Loader` with the error banner; commands through `RunCommand`; `Console.WriteLine` → `LogService`.
3. Columns, toasts, lists and filters through the 4.5 helpers.
4. Child view models where the table below names one.
5. This module's label rows from glossary.md "Known drift"; remove its files from the ratchet allow-lists and its rows from §12.

| Order | Module | Specific work |
|---|---|---|
| M1 | Equipment Manager, Client Report Viewer | One `SiteEditorViewModel` replaces Add and Edit. The 20 `SelectedUnit*` copies become one `SelectedUnitDetails` object; the 15 modality counters become one list. Reports and Shielding Designs tabs become child view models, as `UnitTestingViewModel` is. A tab loads when first shown, so selecting a unit runs 2 queries instead of 6. Photos through the photo loader. `UnitTestingViewModel`: moves 2 and 3 only (Step 5 will change it). |
| M2 | Dashboard, Home | Follow-up and QC counts by `COUNT` queries instead of loading every row. The search index is built on the pool and rebuilt after a change. Labels: "Sites", "Due for Testing", "Sign out". |
| M3 | Admin | One file per tab view model (six classes share a file today). |
| M4 | Test Equipment, Daily QC, Dosimetry, Follow-ups, Resources | Two pages per session. Labels: "dose report", "Reference Models", "follow-up" in messages. |
| M5 | Shielding page, verification editor | Marker result brushes follow the theme (§12 row). "Survey" wording per the glossary. |
| M6 | Shielding design editor, `FloorplanCanvas` | Partial files first. Then child view models for sources, PDF import with Set Scale, and workload. Canvas split into input, hit-testing and drawing. `Recalculate()` has 19 callers: measure it with 0.6; if a burst of edits recalculates more than once, coalesce to one pass per burst. |
| M7 | DICOM Viewer, image series | Moves 2 and 3 only; it is already split and already loads off the UI thread. |

Not visited: `TestSessionEditorViewModel`, `Models/Testing/**`, sync code (section 1).

### Phase 3 — close (2 sessions)

| Step | Change |
|---|---|
| 3.1 | Empty allow-lists become fixed rules. architecture.md: rows removed from §12; new decision rows D47–D51 (schema version; reads off the UI thread through `Loader`; one error path; static managers; warnings as errors locally); §4.1, §5.3, §6.4, §6.8 and §13 updated. CODEBASE.md §14.1 and §14.2 gain the new conventions. |
| 3.2 | Naming, optional. `GlobalConfig` members to PascalCase by script (the names are unique). `Sites` → `Site`, `Units` → `Unit`, `id` → `Id` with Rider's rename by the user, because the same words are SQL table names inside strings and a text replace would damage them. |
| 3.3 | Measure again and report against section 2: test run, start-up, page open, unit selection, file sizes, ratchet counts. |

## 6. Stop points

The plan can pause after any step with the app fully working. Useful places to stop:

* **After Phase 0** — the test loop is faster and the documents are true. Nothing visible to the user.
* **After Phase 1** — faster start, sign-in no longer freezes, every load failure has a place to be shown.
* **After M1 and M2** — the two most-used screens are converted.
* **After M6** — no file over 800 lines outside the areas left for Step 5.

## 7. Risks

| Risk | Containment |
|---|---|
| A read on the pool races with the user | Only reads move; superseded loads are dropped; commands that need loaded data are disabled while `IsLoading`. |
| Static state read from the pool (`GlobalConfig.currentUser`, cached protocols) | The signed-in account is captured when a load starts; the protocol cache is made thread-safe in 1.4; pool work never writes. |
| The schema version is not raised with a schema change | The snapshot guard test fails until it is. |
| The background scheduled backup overlaps the first writes | SQLite's online backup copes with concurrent writers under WAL; the exit backup is unchanged. |
| Moving code breaks behaviour that no test covers | The behaviour contract in section 1: a test for every public command before the move; partial-file split before any extraction. |
| A mechanical change collides with a feature branch | 1.3 and 3.2 run only when no feature branch is open; the areas of section 1 are never touched. |
| The template database hides a migration bug | Migration and fixture tests still build their databases from nothing. |

## 8. Out of scope

Async managers; an ORM; dependency injection for managers and services; splitting the app into more
projects; rebuilding `Units` to change a column type; any layout redesign; new features. Each was
considered and dropped as cost without a matching gain for a single-user desktop app.

## 9. Iteration log

The first draft was reviewed 25 times for speed of the work, speed of the code, and things to drop.

| # | Change to the plan | Gain |
|---|---|---|
| 1 | Test-loop speed moved to the very first step | Every later step pays the full run once |
| 2 | Template database instead of tuning `EnsureCreated` | Removes about 0.3 s from each of 921 tests |
| 3 | Dropped "run pure tests in parallel" | They total 3 s; nothing to win |
| 4 | Schema version guarded by a snapshot test | The fast path cannot go stale silently |
| 5 | Window first; integrity check, backup, protocol files after the first frame | Start-up no longer grows with the database |
| 6 | Measure before optimising; stress fixture | The dev database (17 units) cannot show a slow query |
| 7 | Managers stay synchronous | Avoids rewriting every manager and 1,400 tests for no real async I/O |
| 8 | `Loader` runs inline in headless tests | About 26 view-model test files stay unchanged |
| 9 | Unit tabs load when first shown | 6 queries per selection become 2 |
| 10 | Photos decoded to display width on the pool, cached | Faster selection, less memory |
| 11 | One exception-to-message table | 148 catch blocks collapse to one path |
| 12 | Logging conversion folded into each module pass | No separate sweep across every file |
| 13 | Allow-list ratchets that must shrink | Progress is measured; pausing leaves no regression |
| 14 | Static managers in one early mechanical commit | Later module passes don't re-touch callers |
| 15 | Class renames left to Rider, last | A scripted rename would corrupt SQL table names in strings |
| 16 | `UseDatabase(path)` replaces the `"Design"` flag | Also what the template database needs |
| 17 | Indexes only where a plan test proves the gain | Fewer indexes to maintain; no guessing |
| 18 | `Units.SiteID` stays `TEXT`; remove two casts | Drops the riskiest schema change; same query plan |
| 19 | Large classes in two stages, partial files first | Stage one is mechanical and needs no test changes |
| 20 | Shielding recalculation: measure, then coalesce | No speculative change to calculation code |
| 21 | Fixed five-move order per module, one full run per module | About 8 full runs in Phase 2 instead of about 30 |
| 22 | Label drift fixed in each module's pass | Removes about 12 glossary rows without a separate pass |
| 23 | Dropped per-connection query batching | Pooled opens cost microseconds; no measurable gain |
| 24 | `DefaultTimeout` in the connection string; `ReplaceAll` on lists | One fewer statement per open; one grid update per reload |
| 25 | Stop points and sizing; reads-only rule for the pool | The plan can run beside feature work; writes keep today's guarantees |

## 10. Size

About 19 Desktop sessions: Phase 0 two, Phase 1 five, Phase 2 ten, Phase 3 two.
