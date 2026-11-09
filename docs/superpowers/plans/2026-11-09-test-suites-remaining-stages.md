# Test suites, remaining stages: implementation plan with model tiers

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to run a step of this plan wave by wave. Read "Execution model" and the one step you are running; do not read the other steps. Where this plan's Execution model differs from the skill (wave gates in place of a reviewer per task; task rows in place of step lists, because the specs hold the exact values and each step's wave 0 fixes the signatures), this plan wins.

**Goal:** Finish the test and report customization work (Stage A steps 4–6, Stages B, C and D) with every task done by the cheapest model that can do it reliably, and no loss of the specified behaviour.

**Architecture:** Each step is one Desktop session and one branch. The lead (the session's model) designs nothing new: the specs carry the design. Each step opens with a contracts task that fixes types and signatures, then waves of tasks that own disjoint files run in parallel on Haiku, Sonnet or Opus subagents; the lead only gates (build, filtered tests), integrates and merges.

**Tech stack:** .NET 10, Avalonia 12 with compiled bindings, ShadUI, CommunityToolkit.Mvvm, SQLite (`Microsoft.Data.Sqlite`), QuestPDF, SkiaSharp, LiveCharts, Docnet, xunit with Avalonia.Headless.

**Specs:** `docs/specs/test-suites-stage-a.md` (approved, revision 4) · `docs/specs/test-suites-stage-b.md` · `docs/specs/test-suites-stage-c.md` · `docs/specs/test-suites-stage-d.md` (drafts: **no Stage B, C or D step starts before the board approves its spec**) · `docs/formula-language.md`.

## Global Constraints

Sub-agents read this section from this file; the lead does not paste it.

- **Glossary terms only.** test suite, suite version (draft / published / retired, always qualified), suite definition, suite test, formula, **formula variable** (never bare "reference"), suite constant, cross-test result, formula engine, override layer, override op, resolved suite, release, practice default release, release pin, suite assignment, test session (never "session" alone in text shown to users), reading, target, limits, result status, testing dialog, walkthrough, manufacturer note, test report. New in B–D (rows added by each step's docs task): test designer, Recorded, unit attribute, condition, previous id, test library, trial run, release notes panel, step image, walkthrough editor, test report template, template version, block, block catalogue, report designer, token, client copy.
- **Layers.** Code in `Models/` is pure: no Avalonia type, no `GlobalConfig` in calculations, no database in `Models/Testing/Suites/Formulas/`. View models hold no Avalonia control type. PDFs are made in `Services/` from plain data records.
- **Data.** Tables and columns are additive (`CREATE TABLE IF NOT EXISTS`, `Db.HasColumn` + `ALTER TABLE`), no foreign keys, each with a migration test. Every new table and column is also added to `Olympus.Sync.Contracts/SyncSchema.cs`. Managers never name `Uid` except for seeded rows.
- **Access and audit.** Every write in a suite, release, library or template manager calls `ClientAccess.EnsureAdministrator(message)`. Publish, retire, import and release changes are audited; draft edits are not.
- **Errors.** The formula engine and the report renderer never throw to the UI: problems are values (`FormulaError`), a failed block is a visible box.
- **Views.** Compiled bindings with `x:DataType`; shared style classes and tokens from `Styles/Controls.axaml` and `Styles/Theme.axaml`; no hard-coded colours or font sizes; buttons and tabs in Title Case, field labels in sentence case; a permission hides a button, an empty selection disables it.
- **Tests.** xunit; `[AvaloniaFact]` for anything that creates a control or a page view model, `[Fact]` otherwise. Admin tests call `TestDatabase.SkipAdminPasswordChange()`. `TestDatabase.Create(includeSuites: true)` when suites are needed. `[InlineData]` for `double?` needs `100.0`. Alias `TestResult` (clashes with `Xunit.TestResult`). Every new page goes into `PageOpeningTests`.
- **Pitfalls** (`CODEBASE.md` §14.3): TreeDataGrid column lambdas are expression trees (no `is` patterns, no method calls on value types); `DragDrop.DoDragDropAsync` needs the kept `PointerPressedEventArgs`; a binding on the element that sets `DataContext` resolves against the new context; register a dialog before opening it; no `TimePicker` / `DatePicker`.
- **Build.** 0 errors, 0 warnings. Files written keep CRLF.

## Review Focus

Conditions the specs imply but their listed tests don't exercise. Each has a test in the task named.

1. **A database whose local protocol file was edited before the upgrade**: the seed falls back or imports it, sessions run on it stay linked, and the self-check lists differences without failing start-up. → A5.10.
2. **A unit with no make, no model and no linked reference model**: it gets the base suite; a formula that uses a unit attribute is Incomplete with E310; a test with a condition is kept and a notice says why. → B2.3.
3. **A comma-decimal culture (de-DE)**: readings typed with a comma, formulas and stored JSON with a point, report tokens in the culture's format; nothing mis-parses `1,5`. → B2.7, D1.6.
4. **The Assets folder is missing or partly copied** (database moved to another computer): step images and template images show a placeholder, publish reports S410 / R606, test reports are still made. → C1.3, D1.8.
5. **A file from a newer Olympus, or edited by hand** (unknown property, unknown block type, wrong hash): refused with the JSON path and a readable message; never a crash, never a half-imported draft. → A4.2, D1.13.

## Execution model

### Tiers

| Tier | Model | Used for |
|---|---|---|
| **H** | `haiku` subagent | Mechanical or table-driven work with fixed tests: moves, catalogue and pattern tables, simple block renderers ported from existing code, test ports, CRUD on a new table, docs rows. |
| **S** | `sonnet` subagent | The default: view models, XAML, managers, validators, resolvers, diffs, renderers with real logic, contracts. |
| **O** | `opus` subagent | Hard work that needs a fresh, uncluttered context: the engine's parser and evaluator, the testing dialog on resolved suites, the start-up seed wiring, the block canvas, matching the Standard template to today's PDF. |
| **L** | the lead (session model) | Gates, integration, merges, fixes under about 20 lines, spec reconciliation, the final check of a step. The lead writes no task code. |

### Rules that save tokens

1. **One session per step.** A new Desktop session per step starts with a small context. It reads this section and its own step only.
2. **Contracts first.** Wave 0 of each step writes the types and public signatures (bodies that throw `NotImplementedException` are allowed until the step's last wave). Later tasks compile against fixed names, so they can run in parallel and on cheaper models. **A contracts task adds; it never changes or removes** a member that existing code calls (it adds an overload or a new property), so the build stays green after wave 0. The one exception is C1.1, which says so.
3. **Disjoint files.** Tasks in one wave own different files and are dispatched together in one message. A task that needs a change outside its files reports it instead of making it.
4. **Short briefs.** A brief is: the rules block below, the task's row, and pointers ("read `docs/specs/test-suites-stage-b.md` §3 and §7; read Global Constraints in this plan"). The lead does not paste spec text: the sub-agent reads the named sections itself, at its own price. Sub-agents never open `CODEBASE.md`, `glossary.md` or `architecture.md`; what they need from those is in Global Constraints. The docs task of a step is the exception: it finds the sections it must edit by their headings (`grep -n "^##"`), reads only those, and appends or edits only the affected rows, never reflowing a file.
5. **Short replies.** At most 10 lines: files changed, anything not done, any name changed. Never file contents, diffs or test output.
6. **The lead builds; sub-agents don't.** Incremental build and filtered tests after each wave; one `--no-incremental` build and one full run per step.
7. **No reviewer per task.** The wave gate replaces it. One review per step, by a fresh subagent that reads the step's diff: `opus` for A5, B1, B2, D1 and D2 (data, results or client-facing output can go wrong), `sonnet` for the rest.
8. **Batch small tasks.** Two H tasks in one wave whose output is under about 150 lines each go to one sub-agent. Anything under about 20 lines the lead does itself.
9. **Escalate, don't loop.** A failed gate goes back to the same sub-agent once (`SendMessage`, context kept). A second failure: an H task is re-dispatched on S, an S task on O, an O task is finished by the lead.

### Rules for implementers (the lead puts this block at the top of every brief)

```
You are implementing one task of a larger plan in the Olympus_2 repository (C#, Avalonia).
- Read "Global Constraints" in docs/superpowers/plans/2026-11-09-test-suites-remaining-stages.md,
  then the spec sections your task names. Do NOT open CODEBASE.md, glossary.md or architecture.md.
- Work only in the files your task owns. If you need a change elsewhere, do not make it: report it.
- Do NOT run dotnet build or dotnet test, and do NOT commit. The lead builds and tests.
- Use the exact names and signatures of the contracts already in the code. If one cannot work,
  keep going with the closest working name and report the difference.
- Write the tests your task names, with the spec's exact values. Do not weaken or skip an assertion.
- XML <summary> comments on new public members, in plain English, with the glossary terms.
- Reply in at most 10 lines: files changed, anything you could not do, any name you changed.
```

### Gate after each wave (lead, Desktop Commander `start_process`, PowerShell, worktree root)

1. `git status --short`: only files owned by the wave's tasks changed; new files are CRLF. Olympus is not running (`Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`).
2. `dotnet build Olympus_2.sln -nologo -v q -clp:ErrorsOnly;Summary` — 0 errors, 0 warnings.
3. `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "<the step's filter>"` — all pass. Report counts only.
4. Each test class the wave's tasks name exists (`Grep`).
5. Commit: `git add -A; git commit -m "<Area>: <wave summary>"` on the step's branch.

The lead posts a one-line status when a wave is dispatched and when its gate passes (`CLAUDE.md` §3.1), and keeps the task list at one item per wave.

**End of a step:** `dotnet build Olympus_2.sln -nologo -v q --no-incremental`, the full `dotnet test`, the step review, fixes, then a pull request so CI builds with `-warnaserror` and runs the full suite, and the merge to `master` when it is green. A step with a new or changed screen also gets a short visual check in the running app (launched from Rider, `CLAUDE.md` §5), limited to the actions the step lists, because tests can't see layout.

### Human gates

- The board approves the Stage B, C and D specs before their first step, and says OK between steps (Stage A spec §9).
- **A5 only:** before the merge, the seed is run against a **copy** of the real data folder and its log is read for `[ERROR]` and self-check `[WARN]` lines. The user makes the copy and decides.

## Steps at a glance

| Step | Branch | Delivers | Tasks (H / S / O / L) |
|---|---|---|---|
| A4 | `stage-a/step-4-versioning` | Lifecycle, validator, resolver, diff, JSON import/export | 2 / 7 / 0 / 1 |
| A5 | `stage-a/step-5-assignment` | Releases, assignment, the app on resolved suites, start-up seed | 2 / 6 / 3 / 1 |
| A6 | `stage-a/step-6-admin` | Test Suites page, release pin, seed banner, docs | 1 / 11 / 0 / 1 |
| B1 | `stage-b/step-1-engine` | One formula engine with the whole language | 5 / 7 / 3 / 2 |
| B2 | `stage-b/step-2-definition` | Multi-reading, Recorded, unit attributes, conditions, previous ids | 1 / 11 / 0 / 1 |
| B3 | `stage-b/step-3-designer` | Designer core | 2 / 7 / 0 / 1 |
| B4 | `stage-b/step-4-designer-extras` | Layer scope, patterns, trial run, library | 3 / 7 / 0 / 1 |
| B5 | `stage-b/step-5-physicists` | View Suite, release notes panel, docs | 2 / 4 / 0 / 1 |
| C1 | `stage-c/step-1-format` | Step format, image store, export with pictures | 1 / 5 / 0 / 1 |
| C2 | `stage-c/step-2-editor` | Walkthrough editor and display | 2 / 4 / 0 / 1 |
| D1 | `stage-d/step-1-renderer` | Template model, renderer, Standard template | 7 / 9 / 1 / 1 |
| D2 | `stage-d/step-2-wiring` | Reports on templates everywhere, client copy | 3 / 7 / 0 / 1 |
| D3 | `stage-d/step-3-designer` | Report designer | 2 / 10 / 1 / 1 |
| D4 | `stage-d/step-4-exchange` | Template and release exchange, final docs | 1 / 3 / 0 / 1 |

In all: 155 tasks, of which 34 on Haiku, 98 on Sonnet, 8 on Opus and 15 with the lead (14 end-of-step gates and one reconciliation).

Columns of the task tables: **W** wave (F = final) · **M** model tier · **Owns** the only files the task may change (`T/` = `Tests/Olympus_2.Tests/`) · **Spec** sections to read · **Tests** the test class to write.

---

## A4. Versioning, diff, import and export

Spec: Stage A §3, §5, §7, §8, §9 Step 4. Filter: `FullyQualifiedName~Suites`. Commit area: `Test suites`.

Plan decision: the draft / publish / retire SQL goes into a table-agnostic helper, `Data/VersionedStore.cs`, that `SuiteManager` uses; Stage D reuses it for templates.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| A4.1 | 0 | S | Contracts: `ResolvedSuite`, `ResolvedTest` (with origin), `SuiteProblem` (code, severity, scope, test id, message), `SuiteDiffResult` records, `VersionedStore`, `SuiteJson` and the `SuiteManager` lifecycle signatures. Lead reviews before wave 1. | `Models/Testing/Suites/ResolvedSuite.cs`, `Models/Testing/Suites/SuiteProblem.cs`, `Models/Testing/Suites/SuiteDiff.cs`, `Models/Testing/Suites/SuiteJson.cs`, `Models/Testing/Suites/SuiteManager.cs`, `Data/VersionedStore.cs` | §1, §3, §5, §7, §8 | — |
| A4.2 | 1 | S | `SuiteJson`: canonical form, strict reader (unknown properties with JSON path, schema-version refusal), export envelope, import to a draft, legacy protocol import. Review Focus 5. | `Models/Testing/Suites/SuiteJson.cs`, `T/Suites/SuiteJsonTests.cs` | §5, §8 | `SuiteJsonTests` |
| A4.3 | 1 | S | `SuiteResolver.Resolve`: base, make layer, make + model layer; each op; JSON Merge Patch with inputs keyed by id. | `Models/Testing/Suites/SuiteResolver.cs`, `T/Suites/SuiteResolverTests.cs` | §3 | `SuiteResolverTests` |
| A4.4 | 1 | S | `SuiteDiff.Compare`, `Summary()`, `dependsOn`, token-stream formula comparison; `ReleaseDiff`. | `Models/Testing/Suites/SuiteDiff.cs`, `Models/Testing/Suites/ReleaseDiff.cs`, `T/Suites/SuiteDiffTests.cs` | §7, §4.8 | `SuiteDiffTests` |
| A4.5 | 1 | S | `VersionedStore` and `SuiteManager` lifecycle: create and copy draft, delete draft, retire and its refusals, published is immutable, hash check on load. | `Data/VersionedStore.cs`, `Models/Testing/Suites/SuiteManager.cs`, `T/Suites/SuiteLifecycleTests.cs` | §5 | `SuiteLifecycleTests` |
| A4.6 | 2 | S | `SuiteValidator`: every scope resolved and validated; S401–S407, W502–W505, I506; base-change conflicts against `BasedOnVersionID`. | `Models/Testing/Suites/SuiteValidator.cs`, `T/Suites/SuiteValidatorTests.cs` | §3.2, §4.5 | `SuiteValidatorTests` |
| A4.7 | 2 | H | One test row per property of §8.1.1 (default, range, required); the JSON Schema file, with a test that its property list equals the reader's. | `T/Suites/SuiteJsonPropertyTests.cs`, `docs/specs/olympus-suite.schema.json` | §8.1.1 | `SuiteJsonPropertyTests` |
| A4.8 | 3 | S | `SuiteManager.Publish`: validate, acknowledge warnings, change note, number, hash, audit with the diff summary; round-trip test (export → import → empty diff). | `Models/Testing/Suites/SuiteManager.cs`, `T/Suites/SuitePublishTests.cs` | §5 | `SuitePublishTests` |
| A4.9 | 3 | H | Docs: glossary rows that say "Step 4", `architecture.md` D31 and D34 wording, `CODEBASE.md` suites section. | `glossary.md`, `architecture.md`, `CODEBASE.md` | §10 | — |
| A4.F | F | L | End-of-step gate, review (sonnet), merge. | — | — | — |

## A5. Releases, assignment and the app on resolved suites

Spec: Stage A §2.3, §2.4, §5, §6, §9 Step 5. Filter: `FullyQualifiedName~Suites|FullyQualifiedName~Testing|FullyQualifiedName~Integration|FullyQualifiedName~TestSessionEditor|FullyQualifiedName~ImageLinks`. Commit area: `Test suites`.

This is the step that can lose data. Waves 0–3 change nothing a real database sees; wave 4 turns the seed on.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| A5.1 | 0 | S | Contracts: `SuiteAssignment`, `ReleaseManager.ResolveFor` and release lifecycle signatures, the new `TestSessionFactory` signatures, stamp properties on `TestSession`. Lead reviews. | `Models/Testing/Suites/SuiteAssignment.cs`, `Models/Testing/Suites/ReleaseManager.cs`, `Models/Testing/TestSessionFactory.cs`, `Models/Testing/TestSession.cs` | §5, §6 | — |
| A5.2 | 1 | S | Release lifecycle, practice default with the coverage warning, pins, `ResolveFor` with every row of the §6 table, "not set up yet" answers while the seed is pending. | `Models/Testing/Suites/ReleaseManager.cs`, `T/Suites/ReleaseTests.cs` | §5, §6, §2.3 | `ReleaseTests` |
| A5.3 | 1 | O | Start from last (readings matched by test id and input id, nothing evaluated copied, notice) and Retest Failed with dependants. | `Models/Testing/TestSessionFactory.cs`, `T/Suites/StartFromLastTests.cs` | §6.1, §6 table, §4.8 | `StartFromLastTests` |
| A5.4 | 1 | H | Read and write the six stamp columns in `TestManager`; round-trip test. | `Models/Testing/TestManager.cs`, `T/Suites/SessionStampTests.cs` | §2.2 | `SessionStampTests` |
| A5.5 | 2 | O | Testing dialog on a `ResolvedSuite` (a new constructor; the `TestProtocol` one stays until A5.F): evaluate through `SuiteTestEvaluator`, re-evaluate dependants in order, propagated Not performed shown with its reason, Fill From Previous by test id and input id. | `ViewModels/TestSessionEditorViewModel.cs`, `Views/TestSessionEditorView.axaml`, `T/ViewModels/TestSessionEditorSuiteTests.cs` | §4.8, §6 | `TestSessionEditorSuiteTests` |
| A5.6 | 2 | S | Demonstration data from suite definitions (`sample.style`); golden test: demo sessions re-evaluate to the same values and statuses. | `Services/DemoDataService.cs`, `Services/DemoDataService.Records.cs`, `T/Suites/DemoDataGoldenTests.cs` | §8.3, §9 | `DemoDataGoldenTests` |
| A5.7 | 3 | S | Unit Testing tab: suite assignment text, New Test and Start from last on `ResolveFor`, disabled states and tooltips. | `ViewModels/UnitTestingViewModel.cs`, `Views/UnitTestingPanel.axaml`, `T/ViewModels/UnitTestingSuiteTests.cs` | §6 | `UnitTestingSuiteTests` |
| A5.8 | 3 | S | The other `TestProtocolService.For` callers onto the stamped version: image-series test picker, site batch reports, test report labels. | `ViewModels/SaveSeriesViewModel.cs`, `ViewModels/SiteViewModels.cs`, `Services/TestReportService.cs`, `T/Imaging/ImageLinksTests.cs` | §9 Step 5 | `ImageLinksTests` (extended) |
| A5.9 | 3 | S | Move the existing `TestingTests` onto suites (same assertions, new entry points). | `T/Integration/TestingTests.cs` | — | `TestingTests` |
| A5.10 | 4 | O | Turn the seed on: `EnsureCreated` default true, `App` start-up hook (pending → backup → create → seed), restore path, self-check at stored precision. `TestDatabase.Create()` stays opt-in for suites (N4). Review Focus 1. | `Data/DatabaseSchema.cs`, `App.axaml.cs`, `Services/BackupService.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `T/Infrastructure/TestEnvironment.cs`, `T/Suites/SuiteStartupTests.cs` | §2.3 | `SuiteStartupTests` |
| A5.11 | 4 | H | Docs: glossary ("Step 5" rows, Known drift row), `architecture.md` §4.2, §5.3, D35, `CODEBASE.md` §2.2, §8.1–8.5, §14.3 seed note. | `glossary.md`, `architecture.md`, `CODEBASE.md` | §10 | — |
| A5.F | F | L | Remove the testing dialog's `TestProtocol` constructor once nothing calls it. End-of-step gate, review (opus), **seed trial on a copy of the real data folder** (human gate), check in the app: open a legacy session, start a new test, retest. Merge. | — | — | — |

## A6. Test Suites page

Spec: Stage A §9 Step 6, §2.3 (banner), §5. Filter: `FullyQualifiedName~Designer|FullyQualifiedName~PageOpening|FullyQualifiedName~Suites`. Commit area: `Test Suites`.

Plan decisions, so nothing built here is thrown away: the page's view models are created in `ViewModels/Designer/` with the names Stage B extends (`TestSuitesViewModel`, `SuiteDraftViewModel`, `TestEditorViewModel`, `InputRowViewModel`); the version list is its own control; and an override layer is edited through the same test form, with the op derived by `OverrideOpBuilder.Derive(SuiteTest? baseTest, SuiteTest? edited, string? afterId)` (Stage B §8.2 has its table), which gives the Step 6 behaviour (remove, replace, patch chosen fields with the base values shown) without a second editor.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| A6.1 | 0 | S | Page shell: `ApplicationPageNames.TestSuites`, registration, sidebar entry and access rule, `TestSuitesViewModel` with empty Suites and Releases tabs, `PageOpeningTests`. | `Data/ApplicationPageNames.cs`, `App.axaml.cs`, `ViewModels/HomeViewModel.cs`, `ViewModels/Designer/TestSuitesViewModel.cs`, `Views/TestSuitesView.axaml`, `Views/TestSuitesView.axaml.cs`, `T/ViewModels/PageOpeningTests.cs` | Step 6 | `PageOpeningTests` |
| A6.2 | 1 | S | Suite list and version list: New Draft From…, Delete Draft, Retire, Export, Import, diff dialog. | `ViewModels/Designer/SuiteListViewModel.cs`, `ViewModels/Designer/SuiteDiffViewModel.cs`, `Views/Designer/SuiteListPane.axaml`, `Views/Designer/VersionListPane.axaml`, `Views/Designer/SuiteDiffView.axaml`, `T/Designer/SuiteListTests.cs` | §5, §7, §8 | `SuiteListTests` |
| A6.3 | 1 | S | Draft editor: header, tests list (add, remove, move), test form with inputs grid, formula and limit text boxes, live problems list. | `ViewModels/Designer/SuiteDraftViewModel.cs`, `ViewModels/Designer/TestEditorViewModel.cs`, `ViewModels/Designer/InputRowViewModel.cs`, `Views/Designer/SuiteDraftPane.axaml`, `Views/Designer/TestEditorPane.axaml`, `T/Designer/SuiteDraftTests.cs` | Step 6, §4.5 | `SuiteDraftTests` |
| A6.4 | 1 | S | Releases tab: items per modality, publish, retire, set as practice default with the coverage question. | `ViewModels/Designer/ReleasesViewModel.cs`, `Views/Designer/ReleasesPane.axaml`, `T/Designer/ReleasesTabTests.cs` | §5 | `ReleasesTabTests` |
| A6.5 | 1 | S | Admin › Users: release pin picker on the user editor. | `ViewModels/AdminViewModels.cs`, `Views/AdminView.axaml`, `T/Designer/ReleasePinTests.cs` | §5, §6 | `ReleasePinTests` |
| A6.12 | 1 | S | `OverrideOpBuilder.Derive`: the five rows of Stage B §8.2 and the round-trip property (`Resolve(base + Derive(base, edited)) == edited`) over generated pairs. | `Models/Testing/Suites/OverrideOpBuilder.cs`, `T/Suites/OverrideOpBuilderTests.cs` | A §3, B §8.2 | `OverrideOpBuilderTests` |
| A6.6 | 2 | S | Seed failure, postponed and fallback banner with Try Again, on Home and Admin. | `ViewModels/Designer/SuiteSeedBannerViewModel.cs`, `Views/Designer/SuiteSeedBanner.axaml`, `ViewModels/HomeViewModel.cs`, `Views/HomeView.axaml`, `ViewModels/AdminViewModels.cs`, `Views/AdminView.axaml`, `T/Designer/SuiteSeedBannerTests.cs` | §2.3 | `SuiteSeedBannerTests` |
| A6.7 | 2 | S | Override layers: pick or add a layer (make, model); the tests list shows that scope's resolved suite; the test form edits the resolved test with the base value shown beside each changed field; Remove In This Layer, Revert To Base; ops derived by `OverrideOpBuilder`. | `ViewModels/Designer/ScopeViewModel.cs`, `ViewModels/Designer/TestEditorViewModel.cs`, `Views/Designer/ScopePane.axaml`, `Views/Designer/TestEditorPane.axaml`, `T/Designer/ScopeTests.cs` | §3 | `ScopeTests` |
| A6.8 | 2 | S | Publish dialog: problems, warnings to acknowledge, diff, change note. | `ViewModels/Designer/PublishSuiteViewModel.cs`, `Views/Designer/PublishSuiteView.axaml`, `T/Designer/PublishSuiteTests.cs` | §5 | `PublishSuiteTests` |
| A6.9 | 3 | S | Assemble the tabs in the page; the "done walkthrough" test: create suite → add tests with a cross-test result → override → publish → release → default → pin → diff → export → import. | `ViewModels/Designer/TestSuitesViewModel.cs`, `Views/TestSuitesView.axaml`, `T/Designer/TestSuitesWalkthroughTests.cs` | Step 6 | `TestSuitesWalkthroughTests` |
| A6.10 | 3 | S | `CODEBASE.md` §3.3, §8.1–8.5 rewritten for suites, new suites section; `architecture.md` §5.1, §5.6, §13 row. | `CODEBASE.md`, `architecture.md` | §10 | — |
| A6.11 | 3 | H | Glossary rows and Known drift; Stage A markers in the formula guide; user guide page and index entry. | `glossary.md`, `docs/formula-language.md`, `docs/user-guide/test-suites.md`, `docs/user-guide/README.md` | §10 | — |
| A6.F | F | L | End-of-step gate, review (sonnet), check in the app: the done walkthrough by hand. Merge. | — | — | — |

---

## B1. One formula engine

Spec: Stage B §1, §2. Filter: `FullyQualifiedName~Formulas|FullyQualifiedName~SuiteFormulas|FullyQualifiedName~Views.FormulaEditor|FullyQualifiedName~Views.MathBlock`. Commit area: `Formulas`.

The old engine is deleted only in wave 5, after its outputs are frozen as fixtures.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| B1.1 | 0 | L | Reconcile, before B1.2 and B1.3 are dispatched: list where Stage A's code differs from its spec; correct the B, C and D specs and the later steps of this plan. | `docs/specs/test-suites-stage-b.md`, `docs/specs/test-suites-stage-c.md`, `docs/specs/test-suites-stage-d.md`, this plan | B §1 | — |
| B1.2 | 0 | O | Contracts: new AST nodes (string, big operator, cases, subscript, symbol, group; multiply spelling), list and text values, `InputSlot.Readings`, `FormulaScope.Unit`, `ValidationContext` additions, new error codes. Lead reviews. | `Models/Testing/Suites/Formulas/FormulaAst.cs`, `Models/Testing/Suites/Formulas/FormulaScope.cs`, `Models/Testing/Suites/Formulas/FormulaError.cs`, `Models/Testing/Suites/Formulas/FormulaValue.cs` (the value type moves here out of `FormulaEvaluator.cs`), `Models/Testing/Suites/Formulas/FormulaEvaluator.cs`, `Models/Testing/Suites/Formulas/FormulaValidator.cs` (`ValidationContext` only) | §2.2–§2.4 | — |
| B1.3 | 0 | S | Differential harness: every guide example and seeded formula through both engines over seeded random readings; features the suite engine lacks are on a pending list that must be empty at the end of wave 2. | `T/SuiteFormulas/EngineDifferentialTests.cs` | §2.5 | `EngineDifferentialTests` |
| B1.4 | 1 | O | Lexer and parser: `1e-3`, comments, `[ ]`, strings, `sum` / `product`, `cases`, subscripts, Greek symbols; depth cap; F103 hints. | `Models/Testing/Suites/Formulas/FormulaLexer.cs`, `Models/Testing/Suites/Formulas/FormulaParser.cs`, `T/SuiteFormulas/FormulaParserLanguageTests.cs` | §2.2 | `FormulaParserLanguageTests` |
| B1.5 | 1 | S | Function table and the numeric helpers (statistics, `interpolate`, `halfvalue`, `linfit`, list-or-number targets), ported from the old engine where it has them. | `Models/Testing/Suites/Formulas/FormulaFunctions.cs`, `Models/Testing/Suites/Formulas/FormulaMath.cs`, `T/SuiteFormulas/FormulaMathTests.cs` | §2.2 | `FormulaMathTests` |
| B1.6 | 2 | O | Evaluator: lists, input properties, big operators, cases, text comparison, unit attributes, E308–E313. | `Models/Testing/Suites/Formulas/FormulaEvaluator.cs`, `T/SuiteFormulas/FormulaEvaluatorLanguageTests.cs` | §2.2, §2.3 | `FormulaEvaluatorLanguageTests` |
| B1.7 | 2 | S | Validator, walker and dependency graph over the new nodes: F213–F217, kinds of values, `FormulaPart.When`. | `Models/Testing/Suites/Formulas/FormulaValidator.cs`, `Models/Testing/Suites/Formulas/FormulaWalker.cs`, `Models/Testing/Suites/Formulas/SuiteDependencyGraph.cs`, `T/SuiteFormulas/FormulaValidatorLanguageTests.cs` | §2.3 | `FormulaValidatorLanguageTests` |
| B1.8 | 3 | S | Typesetter and math layout written again on `Expr` in the suite namespace (the old files stay, unused, until wave 5); `MathBlock` and `MathRenderer` switch to the new `MathNode`. | `Models/Testing/Suites/Formulas/FormulaTypesetter.cs`, `Models/Testing/Suites/Formulas/MathLayout.cs`, `Controls/MathBlock.cs`, `Controls/MathRenderer.cs`, `T/SuiteFormulas/FormulaTypesetterTests.cs`, `T/Views/MathBlockTests.cs` | §2.4 | `FormulaTypesetterTests` |
| B1.9 | 3 | S | Editor model written again on the suite engine (the old file stays until wave 5); `FormulaEditor` takes a `ValidationContext` (`Context` property). | `Models/Testing/Suites/Formulas/FormulaEditorModel.cs`, `Controls/FormulaEditor.cs`, `Controls/FormulaEditor.axaml`, `T/SuiteFormulas/FormulaEditorModelTests.cs`, `T/Views/FormulaEditorTests.cs` | §2.4 | `FormulaEditorModelTests` |
| B1.10 | 3 | S | Guide rewritten to the final language (§2.2 order rule, list targets, §7.4, real unit attribute keys); a guide loader in the suite namespace; guide ↔ function table tests against the suite engine. The old engine's guide tests are deleted here, because the guide no longer describes it. | `docs/formula-language.md`, `Models/Testing/Suites/Formulas/FormulaGuide.cs`, `T/SuiteFormulas/FormulaGuideTests.cs`, `T/Formulas/FormulaGuideTests.cs` (deleted) | §2.5 | `FormulaGuideTests` |
| B1.11 | 4 | H | Port the old engine's lexer and parser tests to the suite engine (same cases, new entry points; mapping table in the brief). | `T/SuiteFormulas/PortedLexerParserTests.cs` | — | `PortedLexerParserTests` |
| B1.12 | 4 | H | Port the old evaluator and function tests. | `T/SuiteFormulas/PortedEvaluatorTests.cs` | — | `PortedEvaluatorTests` |
| B1.13 | 4 | H | Port the old validator tests; extend the fuzz test to the new grammar. | `T/SuiteFormulas/PortedValidatorTests.cs`, `T/SuiteFormulas/FormulaFuzzTests.cs` | — | `PortedValidatorTests` |
| B1.14 | 4 | H | Freeze the differential: write the old engine's outputs for the harness inputs to a fixture file and make the test read it. | `T/SuiteFormulas/EngineDifferentialTests.cs`, `T/Fixtures/formula-differential.json` | §2.5 | `EngineDifferentialTests` |
| B1.15 | 5 | S | Delete the old engine (`Models/Testing/Formulas/` and `T/Formulas/`); fix every remaining `using`. | `Models/Testing/Formulas/` (deleted), `T/Formulas/` (deleted) | §2.1 | — |
| B1.16 | 5 | H | Docs: remove the `architecture.md` §12 Formulas row, decision row "one engine", `CODEBASE.md` §8.18, glossary "formula engine" row. | `architecture.md`, `CODEBASE.md`, `glossary.md` | §10 | — |
| B1.F | F | L | End-of-step gate, review (opus), merge. The lead runs the fixture writer of B1.14 once before wave 5. | — | — | — |

## B2. Definition additions

Spec: Stage B §3–§7, §10. Filter: `FullyQualifiedName~Suites|FullyQualifiedName~SuiteFormulas|FullyQualifiedName~Testing|FullyQualifiedName~Designer|FullyQualifiedName~Sync|FullyQualifiedName~MultiReading|FullyQualifiedName~Recorded|FullyQualifiedName~TestSessionEditor`. Commit area: `Test suites`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| B2.1 | 0 | S | Contracts: schema-2 properties on the definition classes, `TestStatus.Recorded` and the `Overall` rule (implemented and tested here), `ReadingKeys` (`<id>#n`, implemented and tested here), `UnitAttributeReader` signatures (values for a unit; keys and kinds for a modality), `ResolvedSuite.IdsOf`, `TestSession.UnitAttributes`, the column, its `SyncSchema` entry and its migration test. Lead reviews. | `Models/Testing/Suites/SuiteDefinition.cs`, `Models/Testing/TestEvaluator.cs`, `Models/Testing/Suites/ReadingKeys.cs`, `Models/Testing/Suites/UnitAttributeReader.cs`, `Models/Testing/Suites/ResolvedSuite.cs`, `Models/Testing/TestSession.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `T/Suites/SchemaTwoContractsTests.cs` | §3–§7, §10 | `SchemaTwoContractsTests` |
| B2.2 | 1 | S | `SuiteJson` reads 1 and 2, writes 2; schema file rows; validator S408, S409, W507, W508. | `Models/Testing/Suites/SuiteJson.cs`, `Models/Testing/Suites/SuiteValidator.cs`, `docs/specs/olympus-suite.schema.json`, `T/Suites/SchemaTwoTests.cs` | §2.3, §6, §7 | `SchemaTwoTests` |
| B2.3 | 1 | S | Unit attributes from the unit and its reference model; conditions in `SuiteResolver`; missing values keep the test with a notice; snapshot taken in `ResolveFor`. Review Focus 2. | `Models/Testing/Suites/UnitAttributeReader.cs`, `Models/Testing/Suites/SuiteResolver.cs`, `Models/Testing/Suites/ReleaseManager.cs`, `T/Suites/UnitAttributeTests.cs` | §5 | `UnitAttributeTests` |
| B2.4 | 1 | S | `SuiteTestEvaluator`: readings from flat keys, unit attributes in scope, Informational → Recorded, E311 propagation. | `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs`, `T/SuiteFormulas/MultiReadingTests.cs` | §3, §4, §5 | `MultiReadingTests` |
| B2.5 | 1 | S | Recorded left out of pass rates and follow-ups in the models; previous ids in the statistics joins. | `Models/Testing/TestStatistics.cs`, `Models/PerformanceAverages.cs`, `Models/Testing/TestIssues.cs`, `T/Suites/RecordedStatisticsTests.cs` | §4 | `RecordedStatisticsTests` |
| B2.6 | 1 | S | Previous ids in every history join; stamp read and write of `UnitAttributes`; unit status with Recorded. | `Models/Testing/TestManager.cs`, `T/Suites/PreviousIdHistoryTests.cs` | §6, §5 | `PreviousIdHistoryTests` |
| B2.7 | 2 | S | Testing dialog: reading boxes per input (fixed and "n"), Enter order, `RecordedCount`, Fill From Previous by index. Review Focus 3 (comma-decimal readings). | `ViewModels/TestSessionEditorViewModel.cs`, `Views/TestSessionEditorView.axaml`, `T/ViewModels/MultiReadingDialogTests.cs` | §3, §4 | `MultiReadingDialogTests` |
| B2.8 | 2 | S | Pass rates and Recorded badges in the view models; "No longer in suite" group on the Performance tab. | `ViewModels/UnitTestingViewModel.cs`, `ViewModels/SiteSummaryViewModel.cs`, `ViewModels/PerformanceAveragesViewModel.cs`, `Views/UnitPerformancePanel.axaml`, `T/ViewModels/RecordedDisplayTests.cs` | §4, §6 | `RecordedDisplayTests` |
| B2.9 | 2 | S | Start from last and retest by reading index; demonstration data with several readings; meter import to the first empty reading; readings and "Recorded" in the test report. | `Models/Testing/TestSessionFactory.cs`, `Services/DemoDataService.cs`, `Services/DemoDataService.Records.cs`, `Services/MeterImport.cs`, `Services/TestReportService.cs`, `T/Suites/MultiReadingFlowTests.cs` | §3, §4 | `MultiReadingFlowTests` |
| B2.10 | 2 | S | `SuiteDiff`: renamed tests matched by previous id; new fields in the field list. | `Models/Testing/Suites/SuiteDiff.cs`, `T/Suites/SuiteDiffRenameTests.cs` | §6 | `SuiteDiffRenameTests` |
| B2.11 | 3 | S | Draft editor form: kind Informational, condition, readings, input and suite constant symbols, Rename… with the stored-results count, the remove warning. | `ViewModels/Designer/TestEditorViewModel.cs`, `ViewModels/Designer/InputRowViewModel.cs`, `ViewModels/Designer/SuiteDraftViewModel.cs`, `Views/Designer/TestEditorPane.axaml`, `Views/Designer/SuiteDraftPane.axaml`, `T/Designer/TestEditorSchemaTwoTests.cs` | §4–§6, §8.1 | `TestEditorSchemaTwoTests` |
| B2.12 | 3 | H | Docs: glossary rows (Recorded, unit attribute, condition, previous id, reading index), `architecture.md` decision rows (flat reading keys, Recorded, attribute snapshot), `CODEBASE.md` §8.5, §8.7. | `glossary.md`, `architecture.md`, `CODEBASE.md` | §10 | — |
| B2.F | F | L | End-of-step gate; review (opus) that greps every use of `TestStatus.Pass` and `TestStatus.Fail`; check in the app: a trial suite with a 5-reading input and an Informational test. Merge. | — | — | — |

## B3. Designer core

Spec: Stage B §8.1, §8.5. Filter: `FullyQualifiedName~Designer|FullyQualifiedName~PageOpening|FullyQualifiedName~TestSessionEditor|FullyQualifiedName~OutlinePane`. Commit area: `Test designer`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| B3.1 | 0 | H | Move the test card and inputs template out of the testing dialog into its own view. No behaviour change. | `Views/TestEntryCard.axaml`, `Views/TestEntryCard.axaml.cs`, `Views/TestSessionEditorView.axaml` | §8.5 | existing tests pass |
| B3.2 | 0 | S | `DraftEditorViewModel<T>`: working copy, dirty flag, snapshot undo and redo (100 deep, one-second coalescing), autosave with an injected timer, `Flush()`. | `ViewModels/Designer/DraftEditorViewModel.cs`, `T/Designer/DraftEditorTests.cs` | §8.5 | `DraftEditorTests` |
| B3.3 | 1 | S | Outline view model: sections and tests, `MoveTest(id, section, index)`, add, duplicate, remove, filter. | `ViewModels/Designer/OutlineViewModel.cs`, `T/Designer/OutlineTests.cs` | §8.1 | `OutlineTests` |
| B3.4 | 1 | S | `SuiteDraftViewModel` on `DraftEditorViewModel<SuiteDefinition>`; save on leave (`Dispose`), on suite switch, and from the app's exit handler before the exit backup. | `ViewModels/Designer/SuiteDraftViewModel.cs`, `ViewModels/Designer/TestSuitesViewModel.cs`, `App.axaml.cs`, `T/Designer/SuiteDraftSaveTests.cs` | §8.5 | `SuiteDraftSaveTests` |
| B3.5 | 1 | S | Test editor groups: Calculation with `FormulaEditor`, typeset preview and Formula Reference flyout; Limits with the quick-fill; Problems strip with the 300 ms delay. | `ViewModels/Designer/TestEditorViewModel.cs`, `Views/Designer/TestEditorPane.axaml`, `T/Designer/TestEditorCalculationTests.cs` | §8.1 | `TestEditorCalculationTests` |
| B3.6 | 1 | S | Live preview: the test card fed by sample readings through `SuiteTestEvaluator`, other-results table, unit picker. | `ViewModels/Designer/LivePreviewViewModel.cs`, `Views/Designer/LivePreviewPane.axaml`, `T/Designer/LivePreviewTests.cs` | §8.1 | `LivePreviewTests` |
| B3.7 | 2 | S | Outline pane: sections and tests, drag to reorder with a drop indicator, Alt+Up / Alt+Down; hosts the Step 6 scope picker unchanged. | `Views/Designer/OutlinePane.axaml`, `Views/Designer/OutlinePane.axaml.cs`, `T/Views/OutlinePaneTests.cs` | §8.1, §8.5 | `OutlinePaneTests` |
| B3.8 | 2 | S | Three-pane layout of the Suites tab; shortcuts (Ctrl+S, Ctrl+N, Ctrl+Shift+I, F2, Ctrl+D, Ctrl+P, Ctrl+Z, Ctrl+Y). | `Views/TestSuitesView.axaml`, `Views/TestSuitesView.axaml.cs`, `Views/Designer/SuiteDraftPane.axaml`, `T/Designer/DesignerShortcutTests.cs` | §8.1, §8.5 | `DesignerShortcutTests` |
| B3.9 | 3 | H | Docs: glossary (test designer), `architecture.md` decision row (save on leave), `CODEBASE.md` designer section, user guide. | `glossary.md`, `architecture.md`, `CODEBASE.md`, `docs/user-guide/test-suites.md` | §10 | — |
| B3.F | F | L | End-of-step gate, review (sonnet), check in the app: drag a test across sections, undo, leave the page and return. Merge. | — | — | — |

## B4. Designer extras

Spec: Stage B §8.2–§8.4, §10. Filter: `FullyQualifiedName~Designer|FullyQualifiedName~Suites|FullyQualifiedName~TestSessionEditor|FullyQualifiedName~TrialRun|FullyQualifiedName~PageOpening|FullyQualifiedName~Sync`. Commit area: `Test designer`.

`OverrideOpBuilder` and the layer scope's editing already exist from A6; this step adds the comparison view and the rest.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| B4.1 | 0 | S | Contracts: `TestPattern`, `PatternOptions`, `SessionMode`, `LibraryEntry`, `TestLibrary` table with its `SyncSchema` entry and migration test, library method signatures. | `Models/Testing/Suites/TestPatterns.cs`, `Models/Testing/Suites/TestLibrary.cs`, `Models/Testing/SessionMode.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `T/Suites/TestLibraryMigrationTests.cs` | §8.3, §8.4, §10 | `TestLibraryMigrationTests` |
| B4.3 | 1 | H | `TestPatterns.Create` for the eight patterns; each result validates with no problem. | `Models/Testing/Suites/TestPatterns.cs`, `T/Suites/TestPatternsTests.cs` | §8.3 | `TestPatternsTests` |
| B4.4 | 1 | H | Test library storage: list, save, rename, delete, copy in with a unique id. | `Models/Testing/Suites/TestLibrary.cs`, `T/Suites/TestLibraryTests.cs` | §8.4 | `TestLibraryTests` |
| B4.5 | 1 | S | Trial mode in the testing dialog: title, hidden Save Draft / Complete / Export PDF, nothing written. | `ViewModels/TestSessionEditorViewModel.cs`, `Views/TestSessionEditorView.axaml`, `T/ViewModels/TrialRunTests.cs` | §8.4 | `TrialRunTests` |
| B4.6 | 2 | S | Layer scope in the designer: the outline tinted by origin (base, make layer, model layer), the side-by-side comparison with the base test, and the toolbar (Add Test Here, Override This Test, Remove In This Scope, Revert To Base) on top of the Step 6 scope editing. | `ViewModels/Designer/ScopeViewModel.cs`, `ViewModels/Designer/OutlineViewModel.cs`, `Views/Designer/ScopePane.axaml`, `Views/Designer/TestComparisonPane.axaml`, `Views/Designer/OutlinePane.axaml`, `T/Designer/ScopeComparisonTests.cs` | §8.2 | `ScopeComparisonTests` |
| B4.7 | 2 | S | Suggest From Pattern dialog. | `ViewModels/Designer/NewTestPatternViewModel.cs`, `Views/Designer/NewTestPatternView.axaml`, `T/Designer/NewTestPatternTests.cs` | §8.3 | `NewTestPatternTests` |
| B4.8 | 2 | S | Test Library tab; Save To Library; Add To Suite…. | `ViewModels/Designer/LibraryViewModel.cs`, `Views/Designer/LibraryPane.axaml`, `T/Designer/LibraryTabTests.cs` | §8.4 | `LibraryTabTests` |
| B4.9 | 2 | S | Try This Draft On Unit…; Add To Release… at the end of publish. | `ViewModels/Designer/SuiteDraftViewModel.cs`, `ViewModels/Designer/PublishSuiteViewModel.cs`, `Views/Designer/PublishSuiteView.axaml`, `T/Designer/TryDraftTests.cs` | §8.4 | `TryDraftTests` |
| B4.10 | 3 | S | Assemble: Test Library tab and the new commands in the page. | `ViewModels/Designer/TestSuitesViewModel.cs`, `Views/TestSuitesView.axaml` | §8 | existing tests pass |
| B4.11 | 3 | H | Docs: glossary (test library, trial run), `CODEBASE.md`, user guide. | `glossary.md`, `CODEBASE.md`, `docs/user-guide/test-suites.md` | §10 | — |
| B4.F | F | L | End-of-step gate, review (sonnet), check in the app: override one limit for a make, publish, trial run. Merge. | — | — | — |

## B5. For physicists

Spec: Stage B §9, §10. Filter: `FullyQualifiedName~Suites|FullyQualifiedName~Designer|FullyQualifiedName~ViewModels|FullyQualifiedName~Sync`. Commit area: `Test suites`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| B5.1 | 0 | H | `UserReleaseNotices`: table, `SyncSchema` entry, `ReleaseManager` get and set, deleted with the user; migration test. | `Models/Testing/Suites/ReleaseManager.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `Models/UserManager.cs`, `T/Suites/ReleaseNoticeTests.cs` | §9, §10 | `ReleaseNoticeTests` |
| B5.2 | 1 | S | View Suite dialog and its button on the unit's Testing tab. | `ViewModels/SuiteViewerViewModel.cs`, `Views/SuiteViewerView.axaml`, `ViewModels/UnitTestingViewModel.cs`, `Views/UnitTestingPanel.axaml`, `T/ViewModels/SuiteViewerTests.cs` | §9 | `SuiteViewerTests` |
| B5.3 | 1 | S | Calculation block (typeset formula and limits) in each walkthrough entry of the testing dialog. | `ViewModels/TestSessionEditorViewModel.cs`, `Views/TestSessionEditorView.axaml`, `T/ViewModels/WalkthroughCalculationTests.cs` | §9 | `WalkthroughCalculationTests` |
| B5.4 | 1 | S | Release notes panel after sign-in; first sign-in stores without showing. | `ViewModels/ReleaseNotesViewModel.cs`, `Views/ReleaseNotesView.axaml`, `ViewModels/MainViewModel.cs`, `T/ViewModels/ReleaseNotesTests.cs` | §9 | `ReleaseNotesTests` |
| B5.5 | 1 | S | `CODEBASE.md`: designer section complete, §8.7, §11; `architecture.md` §3 and §13 rows. | `CODEBASE.md`, `architecture.md` | §10 | — |
| B5.6 | 1 | H | Glossary rows (release notes panel, View Suite); user guide pages for physicists. | `glossary.md`, `docs/user-guide/equipment-manager.md`, `docs/user-guide/test-suites.md` | §10 | — |
| B5.F | F | L | End-of-step gate, review (sonnet), check in the app as `test.physicist`: View Suite, release notes after a default change. Merge. | — | — | — |

---

## C1. Step format and image storage

Spec: Stage C §1, §2, §5, §6. Filter: `FullyQualifiedName~Suites|FullyQualifiedName~ContentImageStore|FullyQualifiedName~TestSessionEditor|FullyQualifiedName~Designer`. Commit area: `Walkthrough`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| C1.1 | 0 | S | Contracts: `WalkthroughStep`, `WalkthroughStepConverter`, schema version 3, `ContentImageStore` and `ExportEnvelope` signatures. **This task changes a type** (`Steps` from text to objects), so, alone in its wave, it also makes the mechanical `.Text` fix in every file that stops compiling (the testing dialog, the draft editor, View Suite, the diff, the mapper, tests) and lists those files in its reply. Lead reviews. | `Models/Testing/TestProtocol.cs`, `Models/Testing/Suites/SuiteDefinition.cs`, `Services/ContentImageStore.cs`, `Models/Testing/Suites/ExportEnvelope.cs`, plus the files the type change breaks | §1, §2, §6 | existing tests pass |
| C1.2 | 1 | S | Converter and `SuiteJson` schema 3 (reads 1–3, writes 3); schema file. | `Models/Testing/TestProtocol.cs`, `Models/Testing/Suites/SuiteJson.cs`, `docs/specs/olympus-suite.schema.json`, `T/Suites/SchemaThreeTests.cs` | §1 | `SchemaThreeTests` |
| C1.3 | 1 | S | `ContentImageStore`: add (decode, scale, hash, write), add stored, resolve, read, sweep. Review Focus 4 (missing folder or file). | `Services/ContentImageStore.cs`, `T/Services/ContentImageStoreTests.cs` | §2 | `ContentImageStoreTests` |
| C1.4 | 1 | S | Validator S410–S412; diff of steps by position. | `Models/Testing/Suites/SuiteValidator.cs`, `Models/Testing/Suites/SuiteDiff.cs`, `T/Suites/WalkthroughValidationTests.cs` | §1, §5 | `WalkthroughValidationTests` |
| C1.5 | 2 | S | `ExportEnvelope` (JSON or ZIP, images map) and suite export and import with pictures. | `Models/Testing/Suites/ExportEnvelope.cs`, `Models/Testing/Suites/SuiteJson.cs`, `T/Suites/SuiteExportImagesTests.cs` | §6 | `SuiteExportImagesTests` |
| C1.6 | 2 | H | Start-up sweep: the set of pictures named by every suite version and library entry; call after the schema step, on the pool; count logged. | `Models/Testing/Suites/SuiteManager.cs`, `App.axaml.cs`, `T/Suites/ImageSweepTests.cs` | §2 | `ImageSweepTests` |
| C1.F | F | L | End-of-step gate, review (sonnet), merge. | — | — | — |

## C2. Walkthrough editor and display

Spec: Stage C §3, §4, §7. Filter: `FullyQualifiedName~Designer|FullyQualifiedName~TestSessionEditor|FullyQualifiedName~SuiteViewer|FullyQualifiedName~Walkthrough`. Commit area: `Walkthrough`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| C2.1 | 0 | H | Move the walkthrough entry template out of the testing dialog into its own view. No behaviour change. | `Views/WalkthroughEntryView.axaml`, `Views/WalkthroughEntryView.axaml.cs`, `Views/TestSessionEditorView.axaml` | §4 | existing tests pass |
| C2.2 | 1 | S | Walkthrough editor view models: purpose, equipment, steps (add, duplicate, remove, move, set picture from bytes), notes, manufacturer notes with make and model suggestions. | `ViewModels/Designer/WalkthroughEditorViewModel.cs`, `ViewModels/Designer/WalkthroughStepViewModel.cs`, `ViewModels/Designer/ManufacturerNoteRowViewModel.cs`, `T/Designer/WalkthroughEditorTests.cs` | §3 | `WalkthroughEditorTests` |
| C2.3 | 1 | S | Display: step number, text, picture and caption; pictures loaded on the pool when the tab is first shown; click opens the document viewer; "Image missing". | `ViewModels/TestSessionEditorViewModel.cs`, `Views/WalkthroughEntryView.axaml`, `T/ViewModels/WalkthroughImagesTests.cs` | §4 | `WalkthroughImagesTests` |
| C2.4 | 2 | S | Editor pane: step cards, drag to reorder, drop an image file, paste a picture, Replace and Remove, preview with Fit To Tablet Width and a unit picker. | `Views/Designer/WalkthroughEditorPane.axaml`, `Views/Designer/WalkthroughEditorPane.axaml.cs`, `Views/Designer/TestEditorPane.axaml`, `ViewModels/Designer/TestEditorViewModel.cs`, `T/Views/WalkthroughEditorPaneTests.cs` | §3 | `WalkthroughEditorPaneTests` |
| C2.5 | 2 | S | View Suite shows pictures; layer scope marks changed steps. | `ViewModels/SuiteViewerViewModel.cs`, `Views/SuiteViewerView.axaml`, `Views/Designer/TestComparisonPane.axaml`, `T/ViewModels/SuiteViewerImagesTests.cs` | §3, §4 | `SuiteViewerImagesTests` |
| C2.6 | 2 | H | Docs: glossary (step image, walkthrough step, walkthrough editor), `architecture.md` §5.5 and decision row, `CODEBASE.md`, user guide. | `glossary.md`, `architecture.md`, `CODEBASE.md`, `docs/user-guide/test-suites.md` | §7 | — |
| C2.F | F | L | End-of-step gate, review (sonnet), check in the app: add a picture by file, drop and paste; run a test and open the picture. Merge. | — | — | — |

---

## D1. Template model and renderer

Spec: Stage D §2–§4, §6. Filter: `FullyQualifiedName~Reporting|FullyQualifiedName~Suites|FullyQualifiedName~SuiteFormulas|FullyQualifiedName~Sync`. Commit area: `Reports`.

The fixed composer in `TestReportService` is not touched in this step; the renderer is built beside it.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| D1.1 | 0 | H | `PdfText.PageTexts`; a fixture writer test (runs only when asked) that saves the page text of today's PDF for the sessions listed in §4.2. The lead runs it once and commits the fixtures. | `Services/PdfText.cs`, `T/Reporting/ReportFixtureWriter.cs`, `T/Fixtures/reports/` | §4.2 | `ReportFixtureWriter` |
| D1.2 | 0 | S | Spike, as a test the lead runs: draw a LiveCharts line chart to PNG without a window. Reply says what worked. The test stays as a regression test. | `T/Reporting/ChartSpikeTests.cs` | §4.1 | `ChartSpikeTests` |
| D1.3 | 0 | S | Contracts: `ReportLayout`, `PageSettings`, `StyleSettings`, `ReportBlock`; `BlockCatalogue` types (block and property descriptions, no entries yet); `IBlockRenderer`, `ReportContext`, `RenderOptions`; signatures of `ReportRenderer`, `ReportTokens`, `LayoutJson`, `TemplateValidator` and `ReportTemplateManager`. Lead reviews. | `Models/Reporting/ReportLayout.cs`, `Models/Reporting/BlockCatalogue.cs`, `Models/Reporting/LayoutJson.cs`, `Models/Reporting/TemplateValidator.cs`, `Models/Reporting/ReportTemplateManager.cs`, `Services/Reporting/IBlockRenderer.cs`, `Services/Reporting/ReportContext.cs`, `Services/Reporting/ReportRenderer.cs`, `Services/Reporting/ReportTokens.cs` | §3, §4.1, §6 | — |
| D1.4 | 1 | H | The 19 catalogue entries with their properties, defaults, ranges and placement rules, from the §3.1 table. | `Models/Reporting/BlockCatalogue.Entries.cs`, `T/Reporting/BlockCatalogueTests.cs` | §3.1 | `BlockCatalogueTests` |
| D1.5 | 1 | S | The two tables, `ReportTemplateManager` lifecycle on `VersionedStore`, Standard seed and `StandardLayout()` fallback from an embedded `standard.json` (a one-block placeholder here; D1.15 writes the real one), `SyncSchema`, migration tests. | `Models/Reporting/ReportTemplateManager.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `ReportTemplates/standard.json`, `Olympus_2.csproj`, `T/Reporting/ReportTemplateStoreTests.cs` | §2 | `ReportTemplateStoreTests` |
| D1.6 | 1 | H | `ReportTokens.Expand`: every token of §3.2, the optional segment, unknown-token problems with a suggestion. Review Focus 3 (dates and numbers in de-DE). | `Services/Reporting/ReportTokens.cs`, `T/Reporting/ReportTokensTests.cs` | §3.2 | `ReportTokensTests` |
| D1.7 | 1 | S | Session variables in the formula engine: `VariableKind.Session`, `FormulaScope.Session`, `FormulaPart.BlockWhen`. | `Models/Testing/Suites/Formulas/FormulaAst.cs`, `Models/Testing/Suites/Formulas/FormulaScope.cs`, `Models/Testing/Suites/Formulas/FormulaValidator.cs`, `Models/Testing/Suites/Formulas/FormulaEvaluator.cs`, `Models/Testing/Suites/Formulas/FormulaParser.cs`, `T/SuiteFormulas/SessionVariableTests.cs` | §3.3 | `SessionVariableTests` |
| D1.8 | 1 | S | `ReportRenderer`: page setup, regions, `when`, tags, `hideWhenEmpty`, the failed-block guard, combined documents. Review Focus 4 (missing picture). | `Services/Reporting/ReportRenderer.cs`, `T/Reporting/ReportRendererTests.cs` | §4.1 | `ReportRendererTests` |
| D1.9 | 2 | H | Block renderers: `text`, `heading`, `spacer`, `rule`, `pageBreak`, `image`. | `Services/Reporting/Blocks/SimpleBlocks.cs`, `T/Reporting/SimpleBlocksTests.cs` | §3.1 | `SimpleBlocksTests` |
| D1.10 | 2 | H | Block renderers ported from the fixed composer (line ranges in the brief): `letterhead`, `resultBadge`, `infoPanel`, `instruments`. | `Services/Reporting/Blocks/PanelBlocks.cs`, `T/Reporting/PanelBlocksTests.cs` | §3.1 | `PanelBlocksTests` |
| D1.11 | 2 | H | Block renderers ported from the fixed composer: `notes`, `signature`, `keyImages`, `followUps`. | `Services/Reporting/Blocks/SessionBlocks.cs`, `T/Reporting/SessionBlocksTests.cs` | §3.1 | `SessionBlocksTests` |
| D1.12 | 2 | S | Block renderers: `summaryTable`, `readings` (columns, filters, sections, formula and work bitmaps, step images). | `Services/Reporting/Blocks/TableBlocks.cs`, `T/Reporting/TableBlocksTests.cs` | §3.1 | `TableBlocksTests` |
| D1.13 | 1 | S | `LayoutJson` (strict reader, canonical form) and `TemplateValidator` R601–R607, W651. In wave 1 because publishing a template (D1.5) validates it. Review Focus 5. | `Models/Reporting/LayoutJson.cs`, `Models/Reporting/TemplateValidator.cs`, `T/Reporting/TemplateValidatorTests.cs` | §3, §6 | `TemplateValidatorTests` |
| D1.17 | 2 | S | Block renderers `columns`, `formula`, `chart`. | `Services/Reporting/Blocks/LayoutBlocks.cs`, `T/Reporting/LayoutBlocksTests.cs` | §3.1 | `LayoutBlocksTests` |
| D1.14 | 2 | S | `ReportContextBuilder`: reads, formula bitmaps, charts (by the method the spike proved), key images; only what the layout's blocks need. | `Services/Reporting/ReportContextBuilder.cs`, `T/Reporting/ReportContextBuilderTests.cs` | §4.1 | `ReportContextBuilderTests` |
| D1.15 | 3 | O | Write `ReportTemplates/standard.json` so the golden test passes: same page text as the fixtures for every fixture session. The lead runs the test and sends back the differences until it is green. | `ReportTemplates/standard.json`, `T/Reporting/StandardTemplateGoldenTests.cs` | §2.3, §4.2 | `StandardTemplateGoldenTests` |
| D1.16 | 3 | H | Docs: glossary rows, `architecture.md` decision rows and §13 rows, `CODEBASE.md` §8.8 (renderer part). | `glossary.md`, `architecture.md`, `CODEBASE.md` | §8 | — |
| D1.F | F | L | End-of-step gate, review (opus), merge. | — | — | — |

## D2. Reports on templates everywhere

Spec: Stage D §4.3, §5. Filter: `FullyQualifiedName~Reporting|FullyQualifiedName~Suites|FullyQualifiedName~Designer|FullyQualifiedName~Integration|FullyQualifiedName~Imaging|FullyQualifiedName~Sync|FullyQualifiedName~ReleaseNotes|FullyQualifiedName~PracticeBrand|FullyQualifiedName~RoadmapScreen`. Commit area: `Reports`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| D2.1 | 0 | S | Contracts: `TestReportService.GeneratePdfAsync` and `GenerateCombinedPdfAsync` (the old methods stay until wave 2), `SuiteAssignment.TemplateVersionID`, `TestSession.TemplateVersionID`, the two columns with `SyncSchema` entries and migration tests. Lead reviews. | `Services/TestReportService.cs`, `Models/Testing/Suites/SuiteAssignment.cs`, `Models/Testing/TestSession.cs`, `Models/Testing/Suites/SuiteSeeder.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `T/Reporting/TemplateColumnsMigrationTests.cs` | §2.1, §4.3 | `TemplateColumnsMigrationTests` |
| D2.2 | 1 | S | Testing dialog export on the new entry point. | `ViewModels/TestSessionEditorViewModel.cs`, `T/Reporting/DialogExportTests.cs` | §4.3 | `DialogExportTests` |
| D2.3 | 1 | S | View Report and Export PDF on the new entry point, with the Internal Copy tick; clients always get a client copy. | `ViewModels/UnitTestingViewModel.cs`, `Views/UnitTestingPanel.axaml`, `T/Reporting/ClientCopyTests.cs` | §4.3, §5.3 | `ClientCopyTests` |
| D2.4 | 1 | S | Site batch PDF through `GenerateCombinedPdfAsync`. | `ViewModels/SiteViewModels.cs`, `T/Reporting/CombinedReportTests.cs` | §4.3 | `CombinedReportTests` |
| D2.5 | 1 | S | Template per release item: storage, release publish validation (R603), `ResolveFor`, stamping at session creation, retest takes the original's template, `ReleaseDiff`. | `Models/Testing/Suites/ReleaseManager.cs`, `Models/Testing/Suites/ReleaseDiff.cs`, `Models/Testing/TestSessionFactory.cs`, `Models/Testing/TestManager.cs`, `T/Reporting/ReleaseTemplateTests.cs` | §5.1, §5.2 | `ReleaseTemplateTests` |
| D2.6 | 1 | S | Releases tab: Template column and picker. | `ViewModels/Designer/ReleasesViewModel.cs`, `Views/Designer/ReleasesPane.axaml`, `T/Designer/ReleaseTemplateColumnTests.cs` | §5.1 | `ReleaseTemplateColumnTests` |
| D2.7 | 2 | S | Delete the fixed composer, `TestReportData`, the old `GeneratePdf` methods and `ReportImages.AttachAsync`; move their tests to the new entry point. | `Services/TestReportService.cs`, `Services/Imaging/ReportImages.cs`, `T/Imaging/ReportImagesTests.cs`, `T/Integration/TestingTests.cs`, `T/Integration/ScheduleAndEquipmentTests.cs`, `T/Services/PracticeBrandTests.cs`, `T/ViewModels/RoadmapScreenTests.cs` | §4.3 | existing tests pass |
| D2.8 | 2 | H | Release notes panel: "Report layout changed" for a modality whose template version changed. | `ViewModels/ReleaseNotesViewModel.cs`, `T/ViewModels/ReleaseNotesTemplateTests.cs` | §5.1 | `ReleaseNotesTemplateTests` |
| D2.9 | 2 | H | A test that renders every block type with and without the `internal` tag, as a client copy and as an internal copy. | `T/Reporting/InternalBlocksTests.cs` | §5.3 | `InternalBlocksTests` |
| D2.10 | 2 | H | Docs: glossary (client copy, internal block), `architecture.md` decision row, `CODEBASE.md` §8.8, §12.3. | `glossary.md`, `architecture.md`, `CODEBASE.md` | §8 | — |
| D2.F | F | L | End-of-step gate, review (opus), check in the app: View Report for an old session and a new one, a site batch, as `client.pic`. Merge. | — | — | — |

## D3. Report designer

Spec: Stage D §7. Filter: `FullyQualifiedName~Reporting|FullyQualifiedName~ReportDesigner|FullyQualifiedName~Designer|FullyQualifiedName~PageOpening|FullyQualifiedName~BlockCanvas`. Commit area: `Report designer`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| D3.1 | 0 | S | Spike, as a test the lead runs: render with anchors, read the pages of each anchor with `PdfText`, and compare page count and text with a render without anchors. Reply says whether §7.4's primary method holds. The test stays as a regression test. | `T/Reporting/AnchorSpikeTests.cs` | §7.4 | `AnchorSpikeTests` |
| D3.2 | 0 | S | Make `VersionListPane` generic over a small row interface so templates can use it; Test Suites page unchanged in behaviour. | `Views/Designer/VersionListPane.axaml`, `ViewModels/Designer/VersionListViewModel.cs`, `ViewModels/Designer/SuiteListViewModel.cs`, `Views/Designer/SuiteListPane.axaml` | §7.1 | existing tests pass |
| D3.3 | 0 | S | Contracts: `LayoutEditor` signatures and `BlockTarget`, `TemplateDiff` records, page registration with an empty Report Templates page, `PageOpeningTests`. Lead reviews. | `Models/Reporting/LayoutEditor.cs`, `Models/Reporting/TemplateDiff.cs`, `Data/ApplicationPageNames.cs`, `App.axaml.cs`, `ViewModels/HomeViewModel.cs`, `ViewModels/Reporting/ReportTemplatesViewModel.cs`, `Views/ReportTemplatesView.axaml`, `Views/ReportTemplatesView.axaml.cs`, `T/ViewModels/PageOpeningTests.cs` | §7 | `PageOpeningTests` |
| D3.4 | 1 | S | `LayoutEditor`: insert, move, remove, duplicate, set property, with the catalogue's placement rules. | `Models/Reporting/LayoutEditor.cs`, `T/Reporting/LayoutEditorTests.cs` | §7.2 | `LayoutEditorTests` |
| D3.5 | 1 | S | `TemplateDiff.Compare` and `Summary()`. | `Models/Reporting/TemplateDiff.cs`, `T/Reporting/TemplateDiffTests.cs` | §7.3 | `TemplateDiffTests` |
| D3.6 | 1 | S | Templates list, `TemplateDraftViewModel` on `DraftEditorViewModel<ReportLayout>`, publish flow. | `ViewModels/Reporting/TemplateListViewModel.cs`, `ViewModels/Reporting/TemplateDraftViewModel.cs`, `ViewModels/Reporting/PublishTemplateViewModel.cs`, `Views/Reporting/TemplateListPane.axaml`, `Views/Reporting/PublishTemplateView.axaml`, `T/ReportDesigner/TemplateDraftTests.cs` | §7.1–§7.3 | `TemplateDraftTests` |
| D3.7 | 1 | S | The generic properties form from the catalogue (text, token text, number, tick, choice, multi-choice, test picker, section picker, picture, rows editor), with `when` and the Internal tick. | `ViewModels/Reporting/BlockPropertiesViewModel.cs`, `Views/Reporting/BlockPropertiesPane.axaml`, `T/ReportDesigner/BlockPropertiesTests.cs` | §7.1, §7.2 | `BlockPropertiesTests` |
| D3.8 | 1 | H | One-line canvas summary per block type from the sample context. | `Models/Reporting/BlockSummaries.cs`, `T/Reporting/BlockSummariesTests.cs` | §7.1 | `BlockSummariesTests` |
| D3.9 | 1 | S | Anchors in the renderer (or the fallback, by the spike's result) and `PageMap`: block id → pages. | `Services/Reporting/ReportRenderer.cs`, `Services/Reporting/PageMap.cs`, `T/Reporting/PageMapTests.cs` | §7.4 | `PageMapTests` |
| D3.10 | 2 | O | `BlockCanvas`: regions, cards, nested columns, drag to reorder and into a column, drop indicator, keyboard moves, page-break markers. | `Controls/BlockCanvas.cs`, `T/Views/BlockCanvasTests.cs` | §7.1, §7.2, §7.4 | `BlockCanvasTests` |
| D3.11 | 2 | S | Palette with presets; preview pane (session picker, Refresh Preview, Client Copy toggle, newest render wins). | `ViewModels/Reporting/BlockPaletteViewModel.cs`, `ViewModels/Reporting/ReportPreviewViewModel.cs`, `Views/Reporting/BlockPalettePane.axaml`, `Views/Reporting/ReportPreviewPane.axaml`, `T/ReportDesigner/PreviewTests.cs` | §7.1 | `PreviewTests` |
| D3.12 | 3 | S | Assemble the page: `ReportDesignerViewModel` and the view, shortcuts, stale markers. | `ViewModels/Reporting/ReportTemplatesViewModel.cs`, `ViewModels/Reporting/ReportDesignerViewModel.cs`, `Views/ReportTemplatesView.axaml`, `T/ReportDesigner/ReportDesignerTests.cs` | §7 | `ReportDesignerTests` |
| D3.13 | 3 | H | Docs: glossary (report designer, block catalogue), `CODEBASE.md` report designer section and §14.2 recipe, user guide page and index. | `glossary.md`, `CODEBASE.md`, `docs/user-guide/report-templates.md`, `docs/user-guide/README.md` | §8 | — |
| D3.F | F | L | End-of-step gate, review (sonnet), check in the app: build a template from the palette, preview, publish, put it in a release. Merge. | — | — | — |

## D4. Exchange and final docs

Spec: Stage D §7.3, §8. Filter: `FullyQualifiedName~Reporting|FullyQualifiedName~ReportDesigner|FullyQualifiedName~Suites|FullyQualifiedName~Designer`. Commit area: `Reports`.

| ID | W | M | Task | Owns | Spec | Tests |
|---|---|---|---|---|---|---|
| D4.1 | 1 | S | Template export and import through `ExportEnvelope`; Import and Export commands. | `Models/Reporting/TemplateExchange.cs`, `ViewModels/Reporting/TemplateListViewModel.cs`, `T/Reporting/TemplateExchangeTests.cs` | §7.3 | `TemplateExchangeTests` |
| D4.2 | 1 | S | Release bundle: export, import as drafts, Create Release From Bundle by content hash. | `Models/Testing/Suites/ReleaseBundle.cs`, `ViewModels/Designer/ReleasesViewModel.cs`, `Views/Designer/ReleasesPane.axaml`, `T/Suites/ReleaseBundleTests.cs` | §7.3 | `ReleaseBundleTests` |
| D4.3 | 2 | S | `CODEBASE.md` and `architecture.md` brought fully in line with Stages B–D (module table, data sections, §13). | `CODEBASE.md`, `architecture.md` | §8 | — |
| D4.4 | 2 | H | Glossary check: every new term has a row, "Step N" markers are gone, Known drift rows resolved; user guide index. | `glossary.md`, `docs/user-guide/README.md` | §8 | — |
| D4.F | F | L | End-of-step gate; **whole-feature review** (opus) of the designer and reports as a physicist, an administrator and a client would use them; merge. | — | — | — |

---

## What this plan changes in the earlier design, to save work

| Change | Saves |
|---|---|
| `VersionedStore` is written in A4 and reused in D1 | A second copy of the draft / publish / retire rules |
| A6 names its view models and version list for reuse; B3 and B4 extend them | Rewriting the Step 6 editor |
| `OverrideOpBuilder` is written in A6, and override layers are edited through the test form | A separate per-field override editor that Stage B would have deleted |
| `DraftEditorViewModel<T>` (B3) serves both designers | A second undo, autosave and save-on-leave |
| `ContentImageStore` and `ExportEnvelope` (C1) serve suites and templates | A second image store and export format |
| `BlockCatalogue` drives validation, palette, defaults and one generic properties form | 19 hand-written forms |
| The design's two spikes are dropped; two short ones replace them (chart off screen, page anchors) | Two days on problems the code already solved |
| Flat reading keys | A change of `TestResult.Inputs` through every reader and 45 test references |
| Save on leave instead of an unsaved-changes prompt | A navigation veto through the shell |

## Limits of this plan

- **Later steps are fixed in shape, not in detail.** File names in steps after the one being run can shift as earlier steps land. B1.1 reconciles once; each later step's wave 0 (contracts) is where the lead confirms names before dispatch.
- **No token figure.** The split by tier is in "Steps at a glance". What the tiers save in money depends on prices and on how often a task is escalated, which only running it shows. After A4, compare the step's actual usage (`/usage`) with its task mix and adjust the tiers for A5.
- **Two rules of `CLAUDE.md` §2 are bent on purpose, and need the board's OK with this plan.** It says the lead pastes glossary and architecture excerpts into each brief; here the excerpts live once in Global Constraints and sub-agents read them from this file, because text the lead writes is the dearest text there is. It also says sub-agents do not open the three project docs; here each step's docs task does, by section, because someone must edit them.
- **Two plan decisions touch the approved Stage A spec's wording**, not its behaviour: lifecycle SQL in `VersionedStore` (A4) and override layers edited through the test form with derived ops (A6).
- **Tasks marked O or L are the ones not worth cheapening.** If one of them proves easy, move its neighbours down a tier, not the task itself.
