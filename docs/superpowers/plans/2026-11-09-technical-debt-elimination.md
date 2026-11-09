# Technical Debt Elimination Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task, with the swarm protocol in this file (it sets the model, isolation and wave of every task). Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove the debt in the spec's register without changing what any feature does, using the cheapest agent that can do each task reliably.

**Architecture:** A lead session orchestrates waves of subagents. Each agent works in its own git worktree on files no other agent in the wave owns, builds and runs only its own filtered tests, and commits to its branch; the lead merges, runs one full build and test run per wave, and commits. Foundations (wave 2) define the interfaces that the module passes (waves 4–5) apply.

**Tech Stack:** .NET 10, Avalonia 12, CommunityToolkit.Mvvm, ShadUI, TreeDataGrid, Microsoft.Data.Sqlite, xUnit v3 with Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-11-09-technical-debt-elimination-design.md`

## Global Constraints

- **Never edit:** `Models/Testing/**`, `ViewModels/TestSessionEditorViewModel*.cs`, `Views/TestSessionEditorView.axaml*`, `Data/SyncStore.cs`, `Olympus.SyncService/**`, `Olympus.Sync.Contracts/**`, `Tests/Olympus.SyncService.Tests/**`.
- **Only the lead edits:** `architecture.md`, `CODEBASE.md`, `glossary.md`, `CLAUDE.md`, `.github/**`, and `Tests/Olympus_2.Tests/Infrastructure/DebtAllowLists/*`. Agents report doc-worthy facts in their summary. (Exception: Task 3 and Task 23 are the docs tasks.)
- **Behaviour contract:** no step changes what a feature does. Public property and command names bound by a view or read by a test keep their names unless the task says otherwise.
- **Build:** 0 errors, 0 warnings. **Tests:** all pass. Iterate with `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"` then `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~<Name>"`.
- **Commits:** `Area: one-line summary`. Agents stage their own files by path.
- **Terms:** use glossary.md terms (test session, follow-up, unit modality, site, dose report, sign-in). Never "issue" for a follow-up.
- **Threading rule:** only reads go to the thread pool. Writes, `TestProtocolService` calls and anything that creates Avalonia objects stay on the calling thread.
- **TreeDataGrid column lambdas are expression trees:** no `is` patterns, no method calls on a value type (CODEBASE.md §14.3).
- **No temporary files** left in the repo or the data folder.

## Review Focus

Failure modes the spec implies that are most likely to reach the user; each has a test in the task that owns the code.

1. A reference model is added after its units exist: the units must still be linked at the next start although the schema fast path runs (Task 9, `Fast_path_still_links_units_to_reference_models`).
2. The user quits while the deferred start-up backup is running: the exit backup must not overlap it (Task 9, `Two_backups_at_once_both_complete`).
3. A load fails while earlier data is on screen: the data stays, the banner shows, Retry works (Task 10, `LoadState_failure_keeps_data_sets_Error_and_logs`, `LoadState_Retry_reruns_the_failed_load_and_clears_Error`).
4. Selection changes faster than loads finish: only the last selection is applied (Task 10, `LoadState_ignores_a_superseded_load`; Task 21, `Rapid_selection_applies_only_the_last_unit`).
5. A database restored from a backup with an older or newer schema number: the full upgrade runs (Task 9, `Older_version_number_takes_the_full_path`, `Newer_version_number_takes_the_full_path_and_keeps_its_number`).

---

## Swarm protocol

### Tiers

| Tier | Runs as | Use for | Tasks |
|---|---|---|---|
| **S** | Lead-run script, no agent | Verbatim moves and regex replaces the compiler can check | 6, 12 (first half) |
| **H** | `haiku` agent | Pattern application with a worked example to copy; fixing a compiler error list | 12 (second half), 16, 17, 19, 20 |
| **M** | `sonnet` agent | Specified code with tests; pattern application that needs judgment | 1–5, 7, 8, 11, 13, 14, 14b, 14c, 15, 18, 23 |
| **X** | `opus` agent | New shared design, concurrency, extraction from a large class | 9, 10, 21, 22 |
| **Lead** | The orchestrating session | Merging, full runs, allow-lists, docs rows, manual checks, measurement | every wave, 24 |

**Escalation:** an agent that fails its own verification twice stops and reports. The lead re-dispatches the same brief one tier up with the failure output attached. No second escalation without the lead reading the diff.

### Waves

Tasks in a wave run in parallel. A wave starts only after the previous wave is merged and green.

| Wave | Tasks | Reviewer (fresh context, on the merged diff) |
|---|---|---|
| 0 | 1 · 2 · 3 · 4 · 5 | `sonnet` |
| 1 | 6 (lead script) · 7 | — (6 is verbatim; 7 is tests only) |
| 2 | 8 · 9 · 10 · 11 | `opus` |
| 3 | 12 (alone: touches every caller) | — (compiler-checked) |
| 4a | 13 (pilot module pass) | lead reads the diff; it becomes the worked example |
| 4b | 14 · 14b · 14c · 15 · 16 · 17 · 18 · 19 · 20 | `sonnet` |
| 5 | 21 · 22 | `opus` |
| 6 | 23 · 24 | most capable model, whole branch |

### Lead procedure, every wave

- [ ] Commit; spawn each task with `isolation: "worktree"`, the tier's `model`, and the brief below. (Task 12 is alone in its wave and works in the lead's tree, with no worktree.)
- [ ] As agents return: read the summary, merge its branch (`git merge --no-ff <branch>`), in task order.
- [ ] `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0/0; full `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal"` → all pass. A failure goes back to the owning agent by `SendMessage` with only the failing test's message and first stack frames.
- [ ] From Task 4 on: run the ratchet update (Task 4, Step 4), confirm `git diff --stat` on the allow-lists shows deletions only, commit.
- [ ] Dispatch the wave reviewer with the merged diff range and this file's Global Constraints and Review Focus.
- [ ] Pages touched in the wave: open each in the running app once (CLAUDE.md §5), then close the app.

### Brief template

```
You are implementing Task <N> of docs/superpowers/plans/2026-11-09-technical-debt-elimination.md.
Read ONLY: the "Global Constraints" section, your task section, and the files it lists.
<paste the task section>
<paste the Interfaces "Produces" blocks of the tasks yours consumes>
<waves 4–5: paste "Module pass recipe"; wave 4b: add "Worked example: git show <Task 13 merge hash>">
You may build and run the filtered tests named in your task. Do not run the full suite.
Edit only the files your task lists. If you need another file, stop and say which and why.
Commit to your branch. Reply in at most 10 lines: what changed, tests run with counts,
labels changed (old -> new), anything the lead must put in the docs. No file contents, no diffs.
```

---

## Changes from the spec

Found while fixing exact files and signatures. Each removes work or risk; none adds scope.

| Spec | Plan | Why |
|---|---|---|
| Partial-file split per module (Phase 2 move 1) | All splits once, by script, in wave 1 | Later agents read 150–400-line files instead of 1,000–1,900-line ones |
| 4.1 `GlobalConfig.UseDatabase` | Not done | Nothing ever sets `appState` to `"Prod"`: the running app uses `Olympus2_Test.db`. Which file a release uses is the user's decision, not clean-up |
| 4.1 `DefaultTimeout` replaces `PRAGMA busy_timeout` | Not done | Equivalence unproven; the gain is one statement per open |
| 4.5 `FilteredList<T>` | Not done | Views and `PageLayoutGuardTests` bind the pages' own property names; forwarding costs as much code as it removes |
| M1 "15 modality counters become one list" | Not done | Needs the tiles re-templated; a layout risk the behaviour contract forbids |
| 1.1 `UnitLabel` into Models; M2 `COUNT` queries; "follow-up" in messages; "Test notes" | Not done | Each needs an edit under `Models/Testing/**` or the test session editor |
| "two `CAST(SiteID …)` filters" | One (`EquipmentManager.DeleteSite`) | The other is in a select list and affects no index |
| Protocol-file check after the first frame | Stays at start-up unless Task 5's timing shows over 20 ms | Moving it would put `TestProtocolService` on the pool |
| Field-label sentence case; "Quarterly QC"; "Default Manufacturer Protocols" | Not done | The glossary rows say "consider" or are ambiguous about grid headers: the user decides |

---

## File structure

**Created**

| File | Responsibility | Task |
|---|---|---|
| `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig` | One place for build rules and package versions | 2 |
| `Tests/Olympus_2.Tests/Infrastructure/DebtRatchetTests.cs`, `…/DebtAllowLists/*.txt` | Source rules whose exemption lists can only shrink | 4 |
| `Tests/Olympus_2.Tests/Infrastructure/StressData.cs`, `Tests/Olympus_2.Tests/Perf/PagePerfTests.cs` | Large data set and explicit timing checks | 5 |
| `Data/IsoDate.cs`, `Data/DbErrors.cs` | One ISO day format; "is the database busy" without naming SQLite in view models | 8, 10 |
| `Services/StartupTasks.cs` | Work deferred until after the first frame | 9 |
| `ViewModels/Loader.cs`, `ViewModels/LoadState.cs`, `ViewModels/UserMessages.cs`, `Controls/LoadErrorBanner.axaml(.cs)` | Reads off the UI thread; one load state; one message table; one banner | 10 |
| `ViewModels/GridColumns.cs`, `ViewModels/BulkObservableCollection.cs`, `Services/PhotoLoader.cs` | View-model helpers | 11 |
| `ViewModels/SiteEditorViewModel.cs`, `Views/SiteEditorView.axaml(.cs)` | One site editor for add and edit | 14 |
| `ViewModels/SelectedUnitDetails.cs`, `ViewModels/UnitReportsViewModel.cs`, `ViewModels/UnitDesignsViewModel.cs` | Unit details object; Reports and Shielding Designs tabs | 21 |
| `ViewModels/ShieldingWorkloadViewModel.cs`, `ViewModels/DrawingImportViewModel.cs` | Design editor child view models | 22 |

**Split by Task 6** (markers are the section comments already in each file; "→" is the new file)

| Source | Moves |
|---|---|
| `ViewModels/ShieldingDesignEditorViewModel.cs` | `ZoneChoice`, `SymbolMenuItem`, `SymbolMenuGroup`, `SourceChoice` → `ShieldingDesignEditorChoices.cs` · `Outside designs` up to `Tabs / floorplan image` → `.Workload.cs` · `Set Scale` up to `CAD tool state` → `.DrawingImport.cs` · `CAD tool state` up to `commands` → `.Tools.cs` · `exports` up to `floorplan sync` → `.Exports.cs` · `floorplan sync` up to `helpers` → `.FloorplanSync.cs` · `BarrierRowViewModel` → `BarrierRowViewModel.cs` |
| `Controls/FloorplanCanvas.cs` (class becomes `partial`) | `input` up to `helpers` → `FloorplanCanvas.Input.cs` · `FloorplanView`, `FloorplanPalette` → `FloorplanPalette.cs` · `FloorplanRenderer` → `FloorplanRenderer.cs` |
| `ViewModels/EquipmentManagerViewModel.cs` | `points of contact` up to `jumping to a site or unit` → `.SiteTools.cs` · `testing` up to `reports and shielding designs` → `.UnitSelection.cs` · `reports and shielding designs` to the end of the class → `.ReportsAndDesigns.cs` |
| `ViewModels/ShieldingVerificationEditorViewModel.cs` | `setup` up to `measurements` → `.Setup.cs` · `live calculation` up to `check sources` → `.Calculation.cs` · `check sources` up to `saving, signing, amending` → `.SourcesAndPoints.cs` · `saving, signing, amending` to the end → `.Saving.cs` |
| `ViewModels/AdminViewModels.cs` (renamed `AdminViewModel.cs`) | `SystemCount`, `SiteChoice`, `ModalityIntervalRow` → `AdminRows.cs` · `UserEditorViewModel` → `UserEditorViewModel.cs` · `SetPasswordViewModel` → `SetPasswordViewModel.cs` · `automatic backups and restore` up to `demonstration data` → `AdminViewModel.Backups.cs` · `demonstration data` to the end of the class → `AdminViewModel.DemoData.cs` |

---

## Wave 0 — fast loop, true documents

### Task 1: Template test database — tier M

**Files:** Modify `Tests/Olympus_2.Tests/Infrastructure/TestEnvironment.cs` · Test `Tests/Olympus_2.Tests/Infrastructure/TestDatabaseTests.cs` (create)

**Interfaces — Produces:** `TestDatabase.Create(bool includeSuites = false)` unchanged for callers; `internal static int TestDatabase.TemplateBuilds`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] public void Template_is_built_once_per_variant()
{
    using (TestDatabase.Create()) { }
    var builds = TestDatabase.TemplateBuilds;
    using (TestDatabase.Create()) { }
    Assert.Equal(builds, TestDatabase.TemplateBuilds);
}
[Fact] public void A_change_in_one_database_is_not_in_the_next()
{
    using (var a = TestDatabase.Create()) a.AddSiteAndUnit();
    using var b = TestDatabase.Create();
    Assert.Empty(new EquipmentManager().GetSites());
}
[Fact] public void Each_database_starts_signed_out_with_the_seeded_administrator()
{
    using var db = TestDatabase.Create();
    Assert.Null(GlobalConfig.currentUser);
    Assert.NotNull(db.StoredPassword("Admin"));
}
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~TestDatabaseTests"`; expect `Template_is_built_once_per_variant` to fail to compile.
- [ ] **Step 3:** In the `TestDatabase` constructor keep every line that sets global state. Replace the three schema calls with: build `template_plain.db` / `template_suites.db` under `TestEnvironment.Root` on first use (the same three calls, then `PRAGMA wal_checkpoint(TRUNCATE)` and `SqliteConnection.ClearAllPools()`), increment `TemplateBuilds`, then `File.Copy(template, Path)`.
- [ ] **Step 4:** Run the filter (3 pass), then `--filter "FullyQualifiedName~Sync|FullyQualifiedName~Suites|FullyQualifiedName~PageOpeningTests"` (all pass).
- [ ] **Step 5:** Commit `Tests: copy a template database instead of building one per test`. Lead records the new full-run time in the spec §2.

### Task 2: Build settings and dead dependencies — tier M

**Files:** Create `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig` · Modify the five `*.csproj`, `.gitignore`

- [ ] **Step 1:** `Directory.Build.props`: `Nullable=enable`, `TreatWarningsAsErrors=true`, `WarningsNotAsErrors=NU1901;NU1902;NU1903;NU1904`. `Directory.Packages.props`: `ManagePackageVersionsCentrally=true` and one `PackageVersion` per package at the versions the projects use today; remove `Version=` from every `PackageReference`.
- [ ] **Step 2:** In `Olympus_2.csproj` remove `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Sqlite`, the two `<Folder Include>` items, the two `<Compile Update>` items; change the comment to "The ViewLocator uses reflection, so never trim."
- [ ] **Step 3:** `.editorconfig`: `root = true`; `[*]` `end_of_line = crlf`, `charset = utf-8`; `[*.cs]` 4 spaces, file-scoped namespaces, `dotnet_sort_system_directives_first = true`. No analyzer severities.
- [ ] **Step 4:** `.gitignore` gains `.idea/`, `*.DotSettings.user`, `Data/*.db`. Run `git rm -r --cached .idea Olympus_2.sln.DotSettings.user Data/Login.db Data/Olympus.db Data/OlympusTest.db`.
- [ ] **Step 5:** `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0/0. Then `dotnet build Olympus_2.sln -nologo -v q --no-incremental "-p:AnalysisMode=Recommended" "-p:TreatWarningsAsErrors=false"` and report the counts of CA1305 and CA1310 in the summary (do not fix them).
- [ ] **Step 6:** Commit `Build: central package versions, warnings as errors, EF Core removed`.

### Task 3: Documents that are true — tier M

**Files:** Modify `architecture.md`, `CODEBASE.md`, `glossary.md`, and comment lines in any `.cs` that cite D31, D32, D33 or D36 (outside the never-edit paths)

- [ ] **Step 1:** In architecture.md §11 renumber by the row's first words: "`Olympus.Sync.Contracts` (no Avalonia…" D36 → **D41** · "Deleting follows one rule per entity" D31 → **D42** · "The multi-user sync service is a separate ASP.NET Core project" D31 → **D43** · "The practice brand is one row" D32 → **D44** · "Dark and Light have green, amber and blue status hues" D33 → **D45** · "Typst-subset formula language with brace references" D31 → **D46**. Move the six rows after D40. Remove the blank line that splits the table after D24.
- [ ] **Step 2:** `grep -rnE "\bD(31|32|33|36)\b"` across `*.md`, `*.cs`, `*.axaml`; re-point each hit by its topic (accent or status colour → D45; deleting rules → D42; sync contracts or `Uid` → D41; sync service → D43; practice brand → D44; editor formula engine in `Models/Testing/Formulas` → D46). List every changed line in the summary. Hits inside never-edit paths: list them, do not edit.
- [ ] **Step 3:** §6.2: replace the two overlapping paragraphs with one, whose "covered" list is the set of entity names passed to `AuditTrail.Record` / `RecordChanges` in the code today (grep them).
- [ ] **Step 4:** §2 intro and §2.2: "one project plus one test project" → the five projects in `Olympus_2.sln`; re-measure each row's file and line counts and set the date to today.
- [ ] **Step 5:** CODEBASE.md §14.1: merge the two "Size tokens" bullets into one holding every token named in either.
- [ ] **Step 6:** Verify `grep -cE "^\| D[0-9]+ " architecture.md` equals `grep -oE "^\| D[0-9]+ " architecture.md | sort -u | wc -l`. Commit `Docs: unique decision numbers, one audit paragraph, current measurements`.

### Task 4: Debt ratchet — tier M

**Files:** Create `Tests/Olympus_2.Tests/Infrastructure/DebtRatchetTests.cs`, `Tests/Olympus_2.Tests/Infrastructure/DebtAllowLists/{raw-connections,console-writes,sqlite-in-viewmodels,long-files}.txt`, `…/catch-count.txt`

**Interfaces — Produces:** environment variable `OLYMPUS_DEBT_UPDATE=1` makes the tests rewrite the lists instead of asserting.

- [ ] **Step 1:** Scan `*.cs` under the repository root (found as `PageLayoutGuardTests` finds it), excluding `Tests/`, `bin/`, `obj/`, `.claude/`, `Olympus.SyncService/`, `Olympus.Sync.Contracts/`. One `[Fact]` per rule:

| Fact | A file offends when | Always exempt |
|---|---|---|
| `No_raw_connections` | it contains `new SqliteConnection(` | `Data/Db.cs`, `Services/BackupService.cs`, `Models/Testing/Suites/SuiteSeeder.cs` |
| `No_console_writes` | it contains `Console.WriteLine` | `Services/LogService.cs`, `Program.cs` |
| `No_sqlite_in_view_models` | it is under `ViewModels/` or `Views/` and contains `using Microsoft.Data.Sqlite` | — |
| `No_long_files` | it has more than 800 lines | — |
| `Catch_count_only_falls` | the total of `catch (Exception` under `ViewModels/` exceeds the number in `catch-count.txt` | — |

Each list fact asserts both directions: no offender missing from its list ("add nothing: fix the file"), and no listed file that no longer offends ("remove it from the list"). Lines starting `#` are comments.

- [ ] **Step 2:** Run with `OLYMPUS_DEBT_UPDATE=1` to write today's lists; add `# stays until test suites Step 5` above `ViewModels/TestSessionEditorViewModel.cs` in `long-files.txt`.
- [ ] **Step 3:** Run `--filter "FullyQualifiedName~DebtRatchetTests"` without the variable: 5 pass. Add a line to one list by hand: the fact fails; remove it.
- [ ] **Step 4 (the lead's update command, recorded in the test file's header comment):** `$env:OLYMPUS_DEBT_UPDATE='1'; dotnet test … --filter "FullyQualifiedName~DebtRatchetTests"; $env:OLYMPUS_DEBT_UPDATE=$null`.
- [ ] **Step 5:** Commit `Tests: debt ratchet with shrinking allow-lists`.

### Task 5: Timing and a stress data set — tier M

**Files:** Modify `Services/LogService.cs`, `App.axaml.cs`, `ViewModels/HomeViewModel.cs` · Create `Tests/Olympus_2.Tests/Infrastructure/StressData.cs`, `Tests/Olympus_2.Tests/Perf/PagePerfTests.cs` · Test `Tests/Olympus_2.Tests/Services/LogTimingTests.cs`

**Interfaces — Produces:** `public static IDisposable LogService.Time(string name)` (on dispose: `Info($"{name}: {ms} ms")`); `StressData.Fill(TestDatabase db, int sites = 300, int unitsPerSite = 10, int sessionsPerUnit = 10)`.

- [ ] **Step 1: Failing test** `Time_logs_the_name_and_elapsed_milliseconds`: capture console output around `using (LogService.Time("Schema")) { }`; assert it matches `Schema: \d+ ms`.
- [ ] **Step 2:** Implement `Time`. Wrap in `App.OnFrameworkInitializationCompleted`: `"Start-up: schema"`, `"Start-up: scheduled backup"`, `"Start-up: test protocols"`, `"Start-up: theme"`, `"Start-up: window"`. Wrap the body of `HomeViewModel`'s page switch (the line `CurrentView = _pageFactory.GetPageViewModel(page);`) in `LogService.Time($"Open page {page}")`.
- [ ] **Step 3:** `StressData.Fill` inserts with one transaction and plain SQL (every NOT NULL column set; complete test sessions with 20 results each).
- [ ] **Step 4:** `PagePerfTests`, every fact `[AvaloniaFact(Explicit = true)]`, on a filled database signed in as Admin: construct `DashboardViewModel`, `EquipmentManagerViewModel`, `FollowUpsViewModel`; select a unit; each writes its milliseconds with `TestContext.Current.SendDiagnosticMessage` and asserts under 5,000 ms. Put the exact command that runs explicit tests with this runner in the file's header comment and in the summary.
- [ ] **Step 5:** Run `--filter "FullyQualifiedName~LogTimingTests"` (pass) and the explicit command (pass; report the four timings). Commit `Services: timing scopes; Tests: stress data and explicit perf checks`.

---

## Wave 1 — small files

### Task 6: Split the five largest files — tier S (lead script)

**Files:** the "Split by Task 6" table.

- [ ] **Step 1:** Write `Split-Partial.ps1` in the scratchpad (not the repo). Two modes. *Region:* cut the lines from the marker comment containing `-From` up to (not including) the line containing `-To`, or the class's closing brace when `-To` is `END`; write them to `-Target` wrapped in the source's `using` block, namespace line and `public partial class <Class>` braces. *Type:* cut one top-level type (its doc comment and attributes included) to `-Target` with the same `using` block and namespace.
- [ ] **Step 2:** Add `partial` to `public class FloorplanCanvas`. `git mv ViewModels/AdminViewModels.cs ViewModels/AdminViewModel.cs`. Run the script once per row of the table.
- [ ] **Step 3:** Build 0/0. `git diff --stat -M` shows only moves; the summed line count of each family differs from the original by wrapper lines only.
- [ ] **Step 4:** Full test run passes. Ratchet update: `long-files.txt` now holds `ViewModels/TestSessionEditorViewModel.cs` only.
- [ ] **Step 5:** Commit `ViewModels, Controls: split the five largest files into partial files (moves only)`.

### Task 7: Slow tests — tier M

**Files:** `Tests/Olympus_2.Tests/Sync/FixtureMigrationTests.cs`, `Tests/Olympus_2.Tests/Integration/DemoDataFeaturesTests.cs`, `Tests/Olympus_2.Tests/Imaging/DemoImagesTests.cs`, `Tests/Olympus_2.Tests/Integration/TestingViewModelTests.cs`

- [ ] **Step 1:** Run each class with `--logger "trx"` into the scratchpad; list tests over 1 s.
- [ ] **Step 2:** Remove repeated set-up without weakening one assertion: load each fixture `.sql` file's migrated database once per schema file (class fixture) where the tests only read it; add demonstration data once per class where tests only read it. A test that changes data keeps its own database.
- [ ] **Step 3:** Re-run: same pass count as before; report class times before and after. A test still over 3 s gets a one-line comment saying why.
- [ ] **Step 4:** Commit `Tests: share read-only fixtures in the slowest classes`.

---

## Wave 2 — foundations

### Task 8: One way to reach the database — tier M

**Files:** Modify `Data/Db.cs`, `Data/GlobalConfig.cs`, `Models/ClientAccess.cs`, `Models/ReferenceDataManager.cs`, `Models/ShieldingManager.cs`, `Models/UserManager.cs`, `Models/CalendarTaskRepository.cs`, `ViewModels/AdminViewModel.cs`, `Models/EquipmentManager.cs` · Create `Data/IsoDate.cs` · Test `Tests/Olympus_2.Tests/Integration/DbHelperTests.cs`

**Interfaces — Produces:** `public static long Db.CountRows(string table)` · `public static string IsoDate.ToIsoDay(this DateTime day)` (`"yyyy-MM-dd"`, invariant) · `public static DateTime? IsoDate.ParseIsoDay(string? text)`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] public void CountRows_counts() { using var db = TestDatabase.Create(); db.AddSiteAndUnit(); Assert.Equal(1, Db.CountRows("Units")); }
[Fact] public void CountRows_refuses_a_name_that_is_not_a_table() { using var db = TestDatabase.Create(); Assert.Throws<ArgumentException>(() => Db.CountRows("Units; DROP TABLE Units")); }
[Fact] public void ToIsoDay_ignores_the_current_culture()
{
    var before = CultureInfo.CurrentCulture;
    try { CultureInfo.CurrentCulture = new CultureInfo("th-TH"); Assert.Equal("2026-11-09", new DateTime(2026, 11, 9).ToIsoDay()); }
    finally { CultureInfo.CurrentCulture = before; }
}
[Fact] public void ParseIsoDay_round_trips() => Assert.Equal(new DateTime(2026, 11, 9), IsoDate.ParseIsoDay("2026-11-09"));
[Fact] public void Units_of_a_site_are_counted_without_a_cast()
{
    using var db = TestDatabase.Create(); var (site, _) = db.AddSiteAndUnit();
    Assert.Throws<InvalidOperationException>(() => new EquipmentManager().DeleteSite(site.SiteID));
    var plan = string.Join(" ", Db.Query("EXPLAIN QUERY PLAN SELECT COUNT(*) FROM Units WHERE SiteID = $id", r => r.GetString(3), ("$id", site.SiteID)));
    Assert.Contains("IX_Units_Site", plan);
}
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~DbHelperTests"`: fails to compile.
- [ ] **Step 3:** `Db.CountRows` checks the name with `Db.TableExists` before counting. `GlobalConfig.ConnectionString` caches the built string per `currentDBPath`. Delete the five `private static SqliteConnection Open()` methods and call `Db.Open()`. `AdminViewModel` system counts use `Db.CountRows`; remove its `using Microsoft.Data.Sqlite`. `EquipmentManager.DeleteSite`: `WHERE SiteID = $id` (if `Units_of_a_site_are_counted_without_a_cast` then fails, restore the cast, mark the test `Skip = "needs IX_Units_SiteInt"` and say so in the summary: the lead adds `IX_Units_SiteInt ON Units(CAST(SiteID AS INTEGER))` after Task 9 is merged, because `DatabaseSchema.cs` is Task 9's file). Under `Models/` (not `Models/Testing`), `Services/` and `Data/`: `.ToString("yyyy-MM-dd")` → `.ToIsoDay()`.
- [ ] **Step 4:** Run `--filter "FullyQualifiedName~DbHelperTests|FullyQualifiedName~Calendar|FullyQualifiedName~ClientReportViewer|FullyQualifiedName~AccountsAndSettings|FullyQualifiedName~Shielding"`: all pass.
- [ ] **Step 5:** Commit `Data: every connection through Db.Open; one ISO day format`.

### Task 9: Schema version and deferred start-up work — tier X

**Files:** Modify `Data/DatabaseSchema.cs`, `App.axaml.cs`, `Services/BackupService.cs`, `ViewModels/AdminViewModel.Backups.cs`, `Views/AdminView.axaml` · Create `Services/StartupTasks.cs` · Test `Tests/Olympus_2.Tests/Integration/SchemaVersionTests.cs`, `Tests/Olympus_2.Tests/Services/StartupTasksTests.cs`

**Interfaces — Produces:** `public const int DatabaseSchema.Version = 1` · `internal const string DatabaseSchema.SchemaHash` · `internal static bool DatabaseSchema.LastRunWasFastPath` · `public static string? DatabaseSchema.CheckIntegrity()` (null = ok) · `public static void StartupTasks.RunDeferred(DateTime now)` · `public static string? StartupTasks.IntegrityProblem`.

- [ ] **Step 1: Failing tests** (`SchemaVersionTests`; each builds its own raw database with `DatabaseSchema.EnsureCreated()` on a fresh file, as `FixtureMigrationTests` does, not the template)

| Test | Asserts |
|---|---|
| `Fresh_database_is_stamped_with_the_schema_version` | `PRAGMA user_version` == `DatabaseSchema.Version` |
| `Second_start_at_the_same_version_takes_the_fast_path` | `LastRunWasFastPath` false after the first call, true after the second |
| `Schema_hash_matches` | SHA-256 of `SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type, name` (whitespace collapsed) == `SchemaHash`; failure message: "The schema changed: raise DatabaseSchema.Version and set SchemaHash to {actual}." |
| `Older_version_number_takes_the_full_path` | after `PRAGMA user_version = 0` and `DROP INDEX IX_Units_Site`, `EnsureCreated()` recreates the index and stamps the version |
| `Newer_version_number_takes_the_full_path_and_keeps_its_number` | after `PRAGMA user_version = Version + 5`, `LastRunWasFastPath` is false and the number is unchanged |
| `Fast_path_still_links_units_to_reference_models` | a unit and a matching reference model added after the first call: after the second, `Units.ReferenceModelID` is set |
| `Fast_path_still_runs_the_suite_seed_when_asked` | `EnsureCreated()` then `EnsureCreated(includeSuites: true)`: table `TestSuites` exists |
| `Hot_queries_use_their_indexes` (theory) | `EXPLAIN QUERY PLAN` of each lookup names its index: `TestIssues` by `SessionID` → `IX_TestIssues_Session`; `UnitReports` by `UnitID` → `IX_UnitReports_Unit`; `TestSessionInstruments` by `SessionID` → `IX_TestSessionInstruments_Session`; `CalendarTasks` by `StartAt` range → `IX_CalendarTasks_Start`; `ClientSites` by `UserID` → `IX_ClientSites_User` |

`StartupTasksTests`: `RunDeferred_reports_a_healthy_database` (`IntegrityProblem` null) · `RunDeferred_takes_the_scheduled_backup_when_due` (a backup file appears in the test's Backups folder; restore the folder after) · `Two_backups_at_once_both_complete` (two `Task.Run(() => BackupService.CreateBackup(...))`; both files pass `PRAGMA quick_check`).

- [ ] **Step 2:** Run both filters: fail to compile.
- [ ] **Step 3:** `EnsureCreated`: read `user_version`; when it equals `Version`, set `LastRunWasFastPath`, run `LinkUnitsToReferenceModels()` and the suite seed when asked, and return. Otherwise run today's body (without `CheckIntegrity`), then the five index statements in one new `HotPathIndexesSql` block, then stamp `user_version` unless the stored number was higher (log a warning). Drop any of the five indexes whose theory row fails because SQLite prefers an existing key, and remove that row.
- [ ] **Step 4:** `BackupService.CreateBackup` takes a private static lock. `StartupTasks.RunDeferred`: `IntegrityProblem = DatabaseSchema.CheckIntegrity()` (logged as today), then the scheduled backup and asset backup exactly as `App` does now. `App`: remove those lines; after `desktop.MainWindow` is set, `Dispatcher.UIThread.Post(() => Task.Run(() => StartupTasks.RunDeferred(DateTime.Now)), DispatcherPriority.Background)`. The exit backup is unchanged. Admin › Backups shows a `Border.Callout.Warning` with `StartupTasks.IntegrityProblem` when it is not null.
- [ ] **Step 5:** Run `--filter "FullyQualifiedName~SchemaVersionTests|FullyQualifiedName~StartupTasksTests|FullyQualifiedName~Sync|FullyQualifiedName~Backup|FullyQualifiedName~Migration"`: all pass.
- [ ] **Step 6:** Commit `Data: schema version fast path; Services: integrity check and scheduled backup after the first frame`. Summary states the rule for the docs: "any schema change raises `DatabaseSchema.Version` and `SchemaHash`, including sync schema changes".

### Task 10: Loader, load state, one error path, sign-in — tier X

**Files:** Create `ViewModels/Loader.cs`, `ViewModels/LoadState.cs`, `ViewModels/UserMessages.cs`, `Data/DbErrors.cs`, `Controls/LoadErrorBanner.axaml`, `Controls/LoadErrorBanner.axaml.cs` · Modify `ViewModels/ViewModelBase.cs`, `ViewModels/MainViewModel.cs`, `ViewModels/LoginViewModel.cs`, `Views/LoginView.axaml`, `App.axaml.cs` (one line), `Styles/Controls.axaml` · Test `Tests/Olympus_2.Tests/ViewModels/LoadStateTests.cs`

**Interfaces — Produces:**

```csharp
public static class Loader                       // ViewModels/Loader.cs
{
    public static bool RunInline { get; set; } = true;   // App sets false when it has a desktop lifetime
    public static Task<T> Read<T>(Func<T> read);          // inline: runs now; otherwise Task.Run
}
public sealed partial class LoadState : ObservableObject   // ViewModels/LoadState.cs
{
    public bool IsLoading { get; }
    public string? Error { get; }
    public bool HasError { get; }
    public IAsyncRelayCommand RetryCommand { get; }       // re-runs every load that failed
    public Task Run<T>(string what, Func<T> read, Action<T> apply);
}
public static class UserMessages { public static string For(Exception e, string fallback); }   // ViewModels/UserMessages.cs
public static class DbErrors { public static bool IsBusy(Exception e); }                       // Data/DbErrors.cs
public abstract class ViewModelBase : ObservableObject
{
    public LoadState Loading { get; } = new();
    protected virtual ToastManager? Toasts => null;                       // a page returns its ToastManager
    protected void NotifyUser(string title, string message, bool success = true);
    protected string? Attempt(Action action, string fallback = "That didn't work. The details are in the log.");
    protected bool Try(string title, Action action, string? success = null);
}
```

`LoadState.Run`: `what` is a noun phrase ("test sessions"). A newer `Run` with the same `what` supersedes an older one, whose result is dropped. On failure: `apply` is not called, `LogService.Error($"Could not load {what}", e)`, `Error = UserMessages.For(e, $"Could not load {what}.")`. `UserMessages.For`: `UnauthorizedAccessException`, `InvalidOperationException`, `ArgumentException` → `e.Message`; `DbErrors.IsBusy(e)` (SQLite error 5 or 6) → "The database is busy. Try again in a moment."; anything else → `fallback`. `NotifyUser` makes the same ShadUI calls as `EquipmentManagerViewModel.Notify` does today and does nothing when `Toasts` is null. `Attempt` returns null on success, else logs and returns `UserMessages.For`. `Try` = `Attempt` + `NotifyUser` (failure always; success when `success` is given). `LoadErrorBanner`: `x:DataType="vm:LoadState"`, a `Border.Callout.Warning` visible when `HasError`, showing `Error` and a "Retry" button on `RetryCommand`.

- [ ] **Step 1: Failing tests** (`LoadStateTests`, `[AvaloniaFact]`; tests that set `Loader.RunInline = false` restore it in `finally`)

| Test | Asserts |
|---|---|
| `Loader_reads_inline_by_default` | the read's managed thread id equals the caller's |
| `Loader_reads_on_the_pool_when_not_inline` | it differs |
| `LoadState_applies_the_result_and_clears_IsLoading` | `apply` received the value; `IsLoading` false; `Error` null |
| `LoadState_failure_keeps_data_sets_Error_and_logs` | read throws `InvalidOperationException("boom")`: `apply` not called, `Error == "boom"`; read throws `Exception("x")`: `Error == "Could not load units."` |
| `LoadState_Retry_reruns_the_failed_load_and_clears_Error` | first read throws, second succeeds: after `RetryCommand`, `apply` called once, `HasError` false |
| `LoadState_ignores_a_superseded_load` | not inline; first read blocks on a `ManualResetEventSlim`; second `Run("units", …)` completes; release the first; pump `Dispatcher.UIThread.RunJobs()`: `apply` saw only the second value |
| `UserMessages_For_maps_exceptions` (theory) | the four mappings above |
| `Attempt_returns_null_on_success_and_the_message_on_failure` | via a test subclass of `ViewModelBase` |
| `Sign_in_leaves_IsCheckingPassword_false` | after the login command with the seeded Admin, `LoginViewModel.IsCheckingPassword` is false and the result is as before |

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~LoadStateTests"`: fails to compile.
- [ ] **Step 3:** Implement the interfaces. `App.OnFrameworkInitializationCompleted`: `Loader.RunInline = desktopLifetime is null;`.
- [ ] **Step 4:** `MainViewModel` sign-in (the `UserAuthentication.SignIn(username, password, out var account)` call) becomes an async command that awaits `Loader.Read(() => { var r = UserAuthentication.SignIn(username, password, out var a); return (r, a); })`, with `LoginViewModel.IsCheckingPassword` true meanwhile; `LoginView` disables the Sign In button and shows the existing busy style while it is true. This is the one write allowed on the pool (it records the last sign-in); say so in a comment.
- [ ] **Step 5:** Run `--filter "FullyQualifiedName~LoadStateTests|FullyQualifiedName~Login|FullyQualifiedName~AccessGate|FullyQualifiedName~PageOpeningTests|FullyQualifiedName~SharedStyle"`: all pass.
- [ ] **Step 6:** Commit `ViewModels: Loader, LoadState and one error path; sign-in off the UI thread`.

### Task 11: View-model helpers — tier M

**Files:** Create `ViewModels/GridColumns.cs`, `ViewModels/BulkObservableCollection.cs`, `Services/PhotoLoader.cs` · Test `Tests/Olympus_2.Tests/ViewModels/HelperTests.cs`, `Tests/Olympus_2.Tests/Services/PhotoLoaderTests.cs`

**Interfaces — Consumes:** `Loader.Read` (Task 10; until merged, call `Task.Run` behind a private method and note it in the summary). **Produces:**

```csharp
public static FlatTreeDataGridSource<T> WithReadOnlyText<T, TValue>(this FlatTreeDataGridSource<T> source, string header, Expression<Func<T, TValue?>> value) where T : class;
public sealed class BulkObservableCollection<T> : ObservableCollection<T> { public void ReplaceAll(IEnumerable<T> items); }
public static class PhotoLoader { public static Task<Bitmap?> LoadAsync(string? storedPath, int width); public static void Clear(); }
```

`WithReadOnlyText` equals `.WithTextColumn(header, value, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })`. `ReplaceAll` raises exactly one `CollectionChanged` (`Reset`). `PhotoLoader` resolves the path as `ImageService.TryLoad` does, decodes to `width` the way the DICOM Viewer builds thumbnails off the UI thread, and keeps the 32 most recent bitmaps keyed by path, last write time and width.

- [ ] **Step 1: Failing tests:** `WithReadOnlyText_adds_a_resizable_read_only_sortable_column` (the added column's options have the three flags; header matches) · `ReplaceAll_raises_one_Reset` (one event, `Action == Reset`, contents equal the new items) · `PhotoLoader_returns_null_for_a_missing_file` · `PhotoLoader_decodes_to_the_requested_width` (an 800 px PNG written by the test loads with `PixelSize.Width == 200`) · `PhotoLoader_returns_the_cached_bitmap_for_an_unchanged_file` (`Assert.Same`) · `PhotoLoader_reloads_when_the_file_changes` (`Assert.NotSame` after rewriting the file with a later write time).
- [ ] **Step 2:** Run both filters: fail to compile. **Step 3:** Implement. **Step 4:** Run: 6 pass.
- [ ] **Step 5:** Commit `ViewModels: grid column, bulk collection and photo helpers`.

---

## Wave 3 — one manager style

### Task 12: Static managers — tier S then H

**Files:** `Models/EquipmentManager.cs`, `Models/UserManager.cs`, `Models/ReferenceDataManager.cs`, `Models/ShieldingManager.cs`, `Models/ClientAccess.cs` (classes `ClientAccess`, `UnitReportManager`), and every caller (68 in the app, 240 in tests; 95 hold the manager in a variable).

- [ ] **Step 1 (H agent):** in the five files make the six classes `static` and every member `static`. Nothing else. Do not build.
- [ ] **Step 2 (lead script):** across `*.cs` except never-edit paths, `bin`, `obj`: regex `new (EquipmentManager|UserManager|ReferenceDataManager|ShieldingManager|ClientAccess|UnitReportManager)\(\)\.` → `$1.`.
- [ ] **Step 3 (lead):** build with `-clp:ErrorsOnly`; save the error list to the scratchpad.
- [ ] **Step 4 (same H agent, by `SendMessage`):** for each error, replace the variable that held a manager with the class name and delete the declaration. Build until 0/0.
- [ ] **Step 5 (lead):** errors under never-edit paths: fix those lines by hand (callers only; same replacement) and name them in the commit body. Full test run passes.
- [ ] **Step 6:** Commit `Models: stateless managers are static`.

---

## Waves 4–5 — module passes

### Module pass recipe (pasted into every brief of Tasks 13–20)

Apply each rule to every file your task lists. "VM" is a view model.

| # | Find | Replace with |
|---|---|---|
| R1 | A method that reads through a manager inside `try { … } catch (Exception e) { Console.WriteLine(…); … }` | `_ = Loading.Run("<noun phrase from the old message>", () => <the manager reads>, result => { <the assignments> });` — reads only in the first lambda; property and collection changes, and anything that used the loaded data straight after the old call, in the second; nothing is cleared on failure |
| R2 | A command that writes inside `try`/`catch` and shows a toast | `if (!Try("<toast title>", () => <write>, "<existing success text>")) return;` |
| R3 | A dialog VM that sets `ValidationMessage = e.Message` in a `catch` | `ValidationMessage = Attempt(() => <write>); if (ValidationMessage is not null) return;` |
| R4 | The VM's own `Notify` / `ShowToast` helper and hand-built `CreateToast` chains | `NotifyUser(title, message, success)`; a page VM adds `protected override ToastManager? Toasts => Toast;`. Delete toasts that only say a dialog was cancelled |
| R5 | `.WithTextColumn(h, x => …, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })` | `.WithReadOnlyText(h, x => …)` |
| R6 | `X.Clear(); foreach (…) X.Add(…);` on an `ObservableCollection` | `X.ReplaceAll(…)` with the collection declared `BulkObservableCollection<T>` |
| R7 | Any remaining `Console.WriteLine("[Olympus] …")` | `LogService.Error(text, e)` in a `catch`, `LogService.Warn` for a skipped step, else `LogService.Info`; drop the `[Olympus] ` prefix |
| R8 | `using Microsoft.Data.Sqlite;` and `catch (SqliteException …)` in a VM | Removed (R2/R3 cover them) |
| R9 | `.ToString("yyyy-MM-dd")` | `.ToIsoDay()` |
| R10 | The page's view | `<controls:LoadErrorBanner DataContext="{Binding Loading}" />` as the first child of the page's root panel |
| R11 | Labels listed in your task | Exact old → new text; update tests that assert the old text |

Leave alone: `catch (OperationCanceledException)`; a `catch` whose body does real recovery (say so in the summary); any call into `TestProtocolService` (keep it outside `Loading.Run`'s first lambda).

**Verification, every module task:** build 0/0; run the filter in the task; `grep -c "Console.WriteLine" <your files>` is 0; summary lists labels changed and each `catch` left in place with its reason.

### Task 13: Pilot — Test Equipment and Daily QC — tier M (wave 4a)

**Files:** `ViewModels/TestEquipmentViewModels.cs`, `ViewModels/QualityControlViewModels.cs`, `ViewModels/QualityControlViewModels.Images.cs`, `Views/TestEquipmentView.axaml`, `Views/QualityControlView.axaml`, the tests whose class names contain `TestEquipment`, `CheckSourceInventory`, `QualityControl`.

- [ ] Apply R1–R10. No label changes.
- [ ] Add one test per page: `<Page>_keeps_its_rows_and_shows_an_error_when_a_reload_fails` — load the page, drop the page's main table with raw SQL, call the reload command: the list still holds its rows and `Loading.HasError` is true.
- [ ] Run `--filter "FullyQualifiedName~TestEquipment|FullyQualifiedName~CheckSourceInventory|FullyQualifiedName~QualityControl|FullyQualifiedName~PageOpeningTests|FullyQualifiedName~PageLayoutGuard"`.
- [ ] Commit `Test Equipment, Daily QC: loads through Loader, one error path, shared helpers`. The lead reads this diff in full and corrects the recipe before wave 4b.

### Tasks 14–20: remaining module passes (wave 4b)

Each: apply the recipe, add the same `…_keeps_its_rows_and_shows_an_error_when_a_reload_fails` test for each page, run the filter, commit `<Module>: loads through Loader, one error path, shared helpers`.

| Task | Tier | Module | Files (`ViewModels/` unless a folder is given) | Extra work | Test filter (plus `PageOpeningTests`, `PageLayoutGuard`) |
|---|---|---|---|---|---|
| 14 | M | Equipment Manager, Client Report Viewer | `EquipmentManagerViewModel*.cs`, `ClientReportViewerViewModel.cs`, `AddSiteViewModel.cs`, `EditSiteViewModel.cs`, `SiteViewModels.cs`, `SiteSummaryViewModel.cs`, `UnitEditorViewModel.cs`, `UnitReportEditorViewModel.cs`, `UnitTestingViewModel.cs`, `UnitImagesViewModel.cs`, `Views/EquipmentManagerView.axaml`, `Views/ClientReportViewerView.axaml`, `Views/AddSiteView.*`, `Views/EditSiteView.*` | `SiteEditorViewModel(DialogManager dialog, Sites? site)` (null = add) and `SiteEditorView` (the Edit view's layout; title "Add Site" or "Edit Site") replace the Add and Edit pair; delete the old view models and views, and replace their two `Dialog.Register` lines with one. `UnitTestingViewModel`: R1, R5, R7 only. Labels: Unit Details "Physicist" → "Primary physicist", "Interval" → "Test interval"; unit grid column "Make" → "Manufacturer"; "dosimetry report" → "dose report" | `EquipmentManager`, `ClientReportViewer`, `ClientWriteRefusal`, `TestingViewModel`, `UnitImages`, `Roadmap` |
| 15 | M | Dashboard, Home, Settings | `DashboardViewModel.cs`, `HomeViewModel.cs`, `TaskEditorViewModel.cs`, `SettingsViewModel.cs`, `Views/DashboardView.axaml`, `Views/HomeView.axaml`, `Views/SettingsView.axaml` | `HomeViewModel.RefreshSearchIndex` (called when the search box gets focus; keep that) becomes `Loading.Run("the search index", GlobalSearch.BuildIndex, i => _searchIndex = i)`. Labels: "Total Facility Count" → "Sites" (`SubfacilityCount` → `SiteCount`); the Dashboard's "Testing Status" panel title → "Due for Testing"; "Log out" → "Sign out" | `Dashboard`, `Calendar`, `Home`, `GlobalSearch`, `Settings`, `AccountsAndSettings` |
| 16 | H | Dosimetry, Follow-ups | `DosimetryViewModels.cs`, `FollowUpViewModels.cs`, `FollowUpViewModels.Images.cs`, `Views/DosimetryView.axaml`, `Views/FollowUpsView.axaml` | Label: "dosimetry report" → "dose report" | `Dosimetry`, `DoseReport`, `FollowUp` |
| 17 | H | Resources | `ResourceViewModels.cs`, `ReferenceDataEditorViewModels.cs`, `CtProtocolsViewModel.cs`, `PerformanceAveragesViewModel.cs`, `Views/ResourceView.axaml` | Labels: "Reference Unit Models" → "Reference Models", tooltip "reference unit models" → "reference models" | `Resource`, `ReferenceData`, `CtProtocols`, `PerformanceAverages` |
| 18 | M | Admin | `AdminViewModel*.cs`, `AdminRows.cs`, `UserEditorViewModel.cs`, `SetPasswordViewModel.cs`, `Views/AdminView.axaml` | Label: system count "Reference unit models" → "Reference models" | `Admin`, `AccountsAndSettings`, `Backup`, `DemoData` |
| 19 | H | DICOM Viewer, image series, document viewer | `DicomViewerViewModel*.cs`, `ViewerPaneViewModel*.cs`, `SaveSeriesViewModel.cs`, `BlackoutEditorViewModel.cs`, `ImageSeries*.cs`, `DocumentViewerViewModel.cs` | R4, R5, R7, R9 only: it already loads off the UI thread | `Imaging`, `DicomViewer`, `DocumentViewer` |
| 20 | H | Logging outside view models | `App.axaml.cs`, and every file under `Models/` (not `Models/Testing`), `Services/`, `Data/`, `Controls/`, `Views/` that `console-writes.txt` lists and no other wave 4b task owns | R7 only. Never `Services/LogService.cs` | `Services`, `Integration` |

Shielding (two tasks, tier M, also wave 4b; listed apart because Task 22 follows them):

| Task | Module | Files | Extra work | Test filter |
|---|---|---|---|---|
| 14b | Shielding page, verification | `ShieldingViewModel.cs`, `ShieldingVerification*.cs`, `Controls/FloorplanMarkers.cs`, `Views/ShieldingView.axaml`, `Views/ShieldingVerification*.axaml` | `FloorplanMarkerRenderer` result brushes: look the brush up at draw time so an open editor follows a theme change (architecture.md §12 row); test `Marker_brushes_follow_a_theme_change`. Label: editor "Verification method" → "Method" | `Shielding`, `Floorplan` |
| 14c | Shielding design editor | `ShieldingDesignEditorViewModel*.cs`, `BarrierRowViewModel.cs`, `ShieldingDesignEditorChoices.cs`, `Views/ShieldingDesignEditorView.axaml` | none | `ShieldingDesign`, `Floorplan`, `Ncrp`, `Ct`, `Nm` |

### Task 21: Equipment Manager structure — tier X (wave 5)

**Files:** `ViewModels/EquipmentManagerViewModel*.cs`, `Views/EquipmentManagerView.axaml`, `Views/ClientReportViewerView.axaml` · Create `ViewModels/SelectedUnitDetails.cs`, `ViewModels/UnitReportsViewModel.cs`, `ViewModels/UnitDesignsViewModel.cs` · Test `Tests/Olympus_2.Tests/ViewModels/EquipmentManagerStructureTests.cs` and the existing Equipment Manager tests

**Interfaces — Produces:**

```csharp
public sealed record SelectedUnitDetails(string? Modality, string? Make, string? Model, string? SerialNumber, string? ModelNumber,
    string? LocalID, string? Department, string LastTestDate, string? CurrentTestStatus, string? NextDue, string? TestInterval,
    string? Notes, string? RoomNumber, string? Owner, string? Photopath);
// EquipmentManagerViewModel
public SelectedUnitDetails? SelectedUnit { get; }      // replaces the SelectedUnit* string properties (UnitPhoto stays)
public UnitReportsViewModel ReportsTab { get; }        // (DialogManager dialog, bool readOnly, Action<string,string,bool> notify), Load(Units? unit), bool IsLoaded
public UnitDesignsViewModel DesignsTab { get; }        // same shape
```

- [ ] **Step 1: Cover before moving.** List every `[RelayCommand]` in `EquipmentManagerViewModel.ReportsAndDesigns.cs` and `.UnitSelection.cs`; for each with no test that executes it, write one that pins today's behaviour. Run; commit `Tests: pin Equipment Manager report and design commands`.
- [ ] **Step 2: Failing tests** (`EquipmentManagerStructureTests`): `Selecting_a_unit_fills_SelectedUnit` (values equal the unit's fields; `LastTestDate == "Never"` for an untested unit) · `Selecting_a_unit_loads_only_the_active_tab` (on the Details tab: `ReportsTab.IsLoaded` and `DesignsTab.IsLoaded` are false) · `Reports_tab_loads_when_first_shown` (set `SelectedUnitTabIndex` to the Reports tab: `IsLoaded` true, rows present) · `Rapid_selection_applies_only_the_last_unit` (`Loader.RunInline = false`; select unit A then B; pump the dispatcher: `SelectedUnit.SerialNumber` is B's and the testing tab lists B's test sessions) · `Commands_refuse_while_loading` (`Loader.RunInline = false`, a unit load blocked on a `ManualResetEventSlim`: `DeleteReportCommand` does nothing until it is released).
- [ ] **Step 3:** Implement: `UpdateSelectedUnit` builds one `SelectedUnitDetails`; the Reports and Shielding Designs code moves into the two child view models following `UnitTestingViewModel`'s pattern (constructor arguments, `Load`, lazy load on its tab index); unit and site photos through `PhotoLoader.LoadAsync(path, 400)`. In both views re-point bindings (`SelectedUnitMake` → `SelectedUnit.Make`, the Reports tab's `DataContext` → `ReportsTab`, and so on); `IsVisible` bindings stay on a wrapping `Panel` (CODEBASE.md §14.3).
- [ ] **Step 4:** Run `--filter "FullyQualifiedName~EquipmentManager|FullyQualifiedName~ClientReportViewer|FullyQualifiedName~ClientWriteRefusal|FullyQualifiedName~Roadmap|FullyQualifiedName~PageOpeningTests"`: all pass. The explicit perf command from Task 5: report "select a unit" before and after.
- [ ] **Step 5:** Commit `Equipment Manager: unit details object, Reports and Designs tab view models, tabs load when shown`.

### Task 22: Shielding design editor structure — tier X (wave 5)

**Files:** `ViewModels/ShieldingDesignEditorViewModel.cs`, `.Workload.cs`, `.DrawingImport.cs`, `Views/ShieldingDesignEditorView.axaml` · Create `ViewModels/ShieldingWorkloadViewModel.cs`, `ViewModels/DrawingImportViewModel.cs` · Tests: the existing shielding design editor tests, `Tests/Olympus_2.Tests/ViewModels/ShieldingEditorStructureTests.cs`

**Interfaces — Produces:** `ShieldingDesignEditorViewModel.Workload` (`ShieldingWorkloadViewModel`: the outside, nuclear medicine and CT workload inputs; `event EventHandler? Changed`) · `ShieldingDesignEditorViewModel.DrawingImport` (`DrawingImportViewModel`: Set Scale and PDF drawing import; `event EventHandler? Changed`).

- [ ] **Step 1: Cover before moving.** As Task 21 Step 1, for the commands and the inputs of `.Workload.cs` and `.DrawingImport.cs` (each input: a test that changing it changes a barrier result or the saved design). Commit `Tests: pin shielding design editor workload and drawing import`.
- [ ] **Step 2: Failing tests:** `Workload_change_recalculates_barriers` (on a CT design set `Workload.HeadProceduresText` from "100" to "400": a barrier's required thickness changes) · `Saved_design_round_trips_workload_values` (save, reload: every `Workload` property equal) · `Set_scale_through_DrawingImport_rescales_the_floorplan` · `A_burst_of_edits_recalculates_once` (set five workload properties in a row, pump the dispatcher: an internal `RecalculationCount` rose by 1).
- [ ] **Step 3:** Move the two partial files' members into the child view models; the parent subscribes to `Changed` and calls a `RequestRecalculate()` that posts one `Recalculate()` at `DispatcherPriority.Background` per burst (inline when `Loader.RunInline`, counting once per property set is then expected: the burst test sets `RunInline = false`). Save, the exports and Complete call `FlushRecalculate()` first, so nothing reads a result that is waiting to be recalculated; test `Save_after_an_edit_stores_the_recalculated_result`. Re-point the view's bindings.
- [ ] **Step 4:** Run `--filter "FullyQualifiedName~Shielding|FullyQualifiedName~Floorplan|FullyQualifiedName~Ncrp|FullyQualifiedName~PageOpeningTests"`: all pass.
- [ ] **Step 5:** Commit `Shielding design editor: workload and drawing import view models; one recalculation per burst of edits`.

---

## Wave 6 — close

### Task 23: Rules and documents — tier M

**Files:** `architecture.md`, `CODEBASE.md`, `glossary.md`, `Tests/Olympus_2.Tests/Infrastructure/DebtRatchetTests.cs`, `…/DebtAllowLists/*`

- [ ] **Step 1:** For each allow-list that is empty (or holds only its commented permanent line): delete the file and make its fact assert "no offenders" directly.
- [ ] **Step 2:** architecture.md §11 rows: **D47** schema version in `PRAGMA user_version` with a schema hash guard · **D48** reads off the UI thread through `Loader`, inline without a desktop lifetime, writes stay on the calling thread · **D49** one error path (`LoadState`, `Attempt` / `Try`, `UserMessages`) · **D50** stateless managers are static · **D51** warnings are errors locally; versions in `Directory.Packages.props`. Update §4.1, §4.2, §5.3, §6.4, §6.8, §9, §10 and §13 to match (§13 gains: "A schema change → raise `DatabaseSchema.Version` and `SchemaHash`"; "A page load → `Loading.Run`"; "A command that writes → `Try` or `Attempt`"). Remove the §12 rows fixed: Data access, Theme, Composition, Threading, and the Size entries now under 800 lines.
- [ ] **Step 3:** CODEBASE.md §14.1: add `Loading.Run`, `Try` / `Attempt`, `NotifyUser`, `WithReadOnlyText`, `ReplaceAll`, `ToIsoDay`, `LogService` instead of `Console.WriteLine`; §14.3: "raise `DatabaseSchema.Version` with any schema change". glossary.md "Known drift": remove the rows whose labels the module summaries report as changed; add `SiteCount` where `SubfacilityCount` was named.
- [ ] **Step 4:** Run `--filter "FullyQualifiedName~DebtRatchetTests|FullyQualifiedName~FormulaGuide"`; commit `Docs: decisions D47–D51, conventions and fixed debt rows; Tests: ratchets become rules`.

### Task 24: Measure and report — lead

- [ ] Full build and test run; the explicit perf command; start the app on the dev database and read the `Start-up:` and `Open page` lines from today's log.
- [ ] Write the results beside the baseline in the spec §2: test run time, start-up to window, page open, unit selection, largest `.cs` file, `catch (Exception` count under `ViewModels/`, `Console.WriteLine` count.
- [ ] Final whole-branch review by the most capable model against the spec and this file's Review Focus; fix findings through the owning task's agent.

### Optional, by the user in Rider (not a swarm task)

Rename `Sites` → `Site`, `Units` → `Unit`, `Units.id` → `Id`, and the camelCase `GlobalConfig` members, each as one Rider rename and one commit, when no feature branch is open. The same words are SQL table names inside strings, so no script or agent does this.

---

## Cost shape

| Tier | Agent runs |
|---|---|
| S (script) | 2 |
| H (`haiku`) | 5 |
| M (`sonnet`) | 15 |
| X (`opus`) | 4 |
| Reviewers | 2 `sonnet`, 2 `opus`, 1 most capable |
| Full build + test runs | 8 (one per wave, two in wave 4) |
