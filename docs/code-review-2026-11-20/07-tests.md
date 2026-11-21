# Code review notes: Test projects

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## T01: `Tests/Olympus.Simulation.Tests`

### T01-01 · BUG · P3 · Report files appended from several test classes without a shared lock
- Where: AdmireStylePhysicsTests.cs:29, SupportGridPhysicsTests.cs:23, GpuTestDevice.cs:26-28 (Report)
- Evidence: AdmireStylePhysicsTests and SupportGridPhysicsTests both append to `olympus-admire-style-report.txt`, and `GpuTestDevice.Report` appends unlocked from many GPU classes. KernelCalibratorPhysicsTests.cs:44 and SiemensKernelRealismPhysicsTests.cs:45 do take a lock.
- Why it matters: classes in different xUnit collections run in parallel, so an append can throw IOException or interleave lines, making a tier run fail or its report unreadable.
- Direction: one shared locked report writer, or put the classes writing the same file in one collection.
- Confidence: medium (static read only; I could not run it)

### T01-02 · BUG · P3 · Wall-clock dependent assertions
- Where: MonteCarloScatterTests.cs:99-106, RasterTests.cs:136
- Evidence: the first sleeps 300 ms then asserts the stop took under 2 s; the second asserts cancellation under 3 s.
- Why it matters: these can fail on a loaded CI machine with no real defect.
- Direction: assert that cancellation was observed (token and exception) and keep any time check generous or in the explicit tier.
- Confidence: medium

### T01-03 · CONSISTENCY · P3 · Duplicated private helpers across IR physics test classes
- Where: about 11 IR and physics classes (Report, F, Ct, GridFor, Noise, Admire, Setup record)
- Evidence: the same private helper set is redefined per class.
- Why it matters: a fix to one copy (for example report path or noise setup) is easy to miss in the others.
- Direction: move them to a shared helper class next to CtTestHelpers.
- Confidence: medium

### T01-04 · CONSISTENCY · P3 · Four near-identical fake transport and projector implementations
- Where: PipelineScatterTests.cs:44 and :64, GpuFallbackFingerprintTests.cs (FakeTransport, FakeProjector), PipelineCorrectionTests.cs:34 (TableOnlyTransport), PipelineTests.cs (Fakes.Projector, Fakes.Transport)
- Evidence: each defines its own stub with the same interface surface.
- Why it matters: an interface change must be repeated in four places and the stubs can drift in behaviour.
- Direction: one shared fakes file.
- Confidence: medium

### T01-05 · PERF · P3 · GroundTruthTests repaint an identical volume 14 times
- Where: GroundTruthTests.cs:63, 76, 87, 109, 129, 153, 175 calling Paint (GroundTruthTests.cs:228)
- Evidence: Paint is called 14 times for the same noise=0 volume.
- Why it matters: this adds fast-tier time for no new information.
- Direction: a shared lazy fixture.
- Confidence: low

### T01-06 · DEAD · P3 · Explicit report-only tests assert nothing
- Where: UnitRetuneDiagnosticPhysicsTests.cs (Sweep_bowtie_profiles), Phase5EfficiencyScatterTests.cs:95, OsSartPhysicsTests.cs:114, FbpInterleavingPhysicsTests.cs:122, CtNumberPhysicsTests.cs:16
- Evidence: these only print a report and have no Assert.
- Why it matters: they cannot fail, so they may be diagnostics rather than tests and can rot unnoticed.
- Direction: mark them as diagnostics, or add a loose sanity assertion.
- Confidence: low

### T01-07 · BUG · P3 · Directory.GetFiles on a possibly missing directory
- Where: Phase5ValidationPhysicsTests.cs:47
- Evidence: GetFiles is called without an existence check.
- Why it matters: DirectoryNotFoundException would hide the real failure.
- Direction: guard with Directory.Exists.
- Confidence: low

#### Not covered
Nothing. All 118 files in the slice have a reference section. Findings come from a static read only; nothing was built or run.

## T02: `Tests/Olympus_2.Tests/Calculation`, `Tests/Olympus_2.Tests/Designer`, `Tests/Olympus_2.Tests/Floorplan`, `Tests/Olympus_2.Tests/Imaging`

### T02-01 · CONSISTENCY · P3 · Seven near-identical `FakeTimer : IDraftTimer` classes (plus an `IdleTimer`) copied across Designer tests
- Where: `Tests/Olympus_2.Tests/Designer/DraftEditorTests.cs:15`, `LeaveCheckTests.cs:31`, `LibraryTabTests.cs:51`, `LibraryPagesTests.cs:43`, `PageEditorViewModelTests.cs:9`, `TestEditorCalculationTests.cs:19`, `WalkthroughLifecycleTests.cs:20`, `InputPagesNavigationTests.cs:31` (`IdleTimer`); the same class is also repeated in `ViewModels/TestSessionEditorPagesTests.cs:53` (outside this slice)
- Evidence: Each declares `Start(TimeSpan)` / `Stop()` / `Fire()` / `Tick` over `IDraftTimer`, differing only in whether `Start` records `Running`/`Interval`.
- Why it matters: Any change to `IDraftTimer` has to be made in 8-9 places; the variants already differ (some record the interval, some do not), so assertions such as the 2-minute autosave interval can only be made in tests that happen to use the richer copy.
- Direction: Move one `FakeDraftTimer` (Running, Interval, Fire) into `Tests/Infrastructure` and use it everywhere.
- Confidence: high

### T02-02 · CONSISTENCY · P3 · Two private `Fixture` classes build the same Test Suites page-in-a-window rig
- Where: `Tests/Olympus_2.Tests/Designer/DesignerShortcutTests.cs:24` and `TestSuitesAssemblyTests.cs` (`Fixture`)
- Evidence: Both create `TestDatabase.Create(includeSuites: true)`, sign in as Admin (or equivalent), optionally create a CT draft, build `TestSuitesViewModel`, show it in a `Window` with a `ViewLocator`, expose `Draft`, `ShowOutlineAsync()` and `Dispose()`.
- Why it matters: Duplicated setup drifts (window size, which suite/draft is opened, sign-in) and every new headless Designer test is tempted to add a third copy.
- Direction: Extract a shared `SuitesPageRig` in Tests/Infrastructure.
- Confidence: medium

### T02-03 · BUG · P2 · `Overlapping_folders_are_found` uses Windows-only path strings but the test project is plain `net10.0`
- Where: `Tests/Olympus_2.Tests/Imaging/AssetBackupTests.cs:128-138`
- Evidence: InlineData values such as `@"C:\Data\Assets\Olympus Assets"` and `@"c:\data\assets"` are passed to `AssetBackupService.Overlaps`, which calls `Path.GetFullPath` and `Path.TrimEndingDirectorySeparator` (`Services/AssetBackupService.cs:103`). The csproj targets `net10.0` (not `-windows`), and `RadionuclideDataTests.NewYork()` explicitly supports non-Windows time-zone ids, so the suite is written to be portable.
- Why it matters: On Linux/macOS `\` is not a separator, so the first three rows (expected `true`) would be evaluated as single odd file names and should fail; the test only passes on Windows. Not verifiable here (cannot run).
- Direction: Build the paths with `Path.Combine`/`Path.DirectorySeparatorChar` from a temp root, or mark the Windows-literal rows `[SkippableFact]`/OS-conditional.
- Confidence: medium

### T02-04 · BUG · P3 · `Edits_to_the_same_field_within_a_second_are_one_undo_step` relies on the real wall clock
- Where: `Tests/Olympus_2.Tests/Designer/SuiteDraftSaveTests.cs:339-358`
- Evidence: Three `draft.Core.Edited("GeneralNotes")` calls are expected to coalesce (1-second window) using `SuiteDraftViewModel`'s default clock; no clock is injected. `DraftEditorTests` already tests the same rule deterministically with `Rig.Now`.
- Why it matters: A stall (GC, loaded CI agent, debugger) of over a second between the three edits makes it fail intermittently; it is also redundant with the deterministic test.
- Direction: Inject a clock into the draft VM for this test, or delete it as a duplicate of `DraftEditorTests.Edits_in_the_same_field_within_a_second_are_one_entry`.
- Confidence: medium

### T02-05 · BUG · P3 · `Status_icon_follows_the_status` re-implements the production mapping and exercises one branch only
- Where: `Tests/Olympus_2.Tests/Designer/SuiteListScreensTests.cs:69-75`
- Evidence: Loops over `vm.FilteredSuites` asserting `row.IsDraft ? Pencil : CircleCheck == row.StatusIcon`. The seeded suites are all published (no draft is created in the test), so only the `CircleCheck` side is ever checked; with an empty list it would assert nothing.
- Why it matters: It cannot catch a wrong icon for drafts and mirrors the implementation's own ternary.
- Direction: Create a draft for one suite and assert explicit icons (`Pencil` for it, `CircleCheck` for a published one); assert the list is non-empty.
- Confidence: medium

### T02-06 · BUG · P3 · Two `PageCopyRenameGuardTests` tests claim to copy/add a page-reading test but only assert non-null
- Where: `Tests/Olympus_2.Tests/Designer/PageCopyRenameGuardTests.cs:15` (`Save_To_Library_copies_a_test_that_reads_a_page`) and `:26` (`Add_To_Suite_copies_a_library_test_that_reads_a_page`)
- Evidence: The first asserts only `Assert.NotNull(vm.SaveToLibrary(reader, "CT"))`; the second asserts `NotNull(AddToSuite(...))` and `Single(d.Definition.Tests)`. Neither checks the copied test's formula, that no page is carried along (a reader does not own the page), or that the page reference is preserved.
- Why it matters: The names promise page-reference behaviour ("copies a test that reads a page") but would pass for any non-null result, including one that dropped the formula.
- Direction: Assert the stored entry/added test keeps `{data.p.x}` and that `entry.Pages` is empty.
- Confidence: medium

### T02-07 · DEAD · P3 · Unused constant `Tol` in `ArcherCalculatorTests`
- Where: `Tests/Olympus_2.Tests/Calculation/ArcherCalculatorTests.cs:14`
- Evidence: `private const double Tol = 0.001; // mm` is never referenced; all assertions use explicit decimal-place precision.
- Why it matters: Suggests a tolerance policy that is not in force.
- Direction: Delete it.
- Confidence: high

### T02-08 · DEAD · P3 · `OnOutlineLibraryWithTimersAsync` is a misleading alias with one caller
- Where: `Tests/Olympus_2.Tests/Designer/LeaveCheckTests.cs:257` (called at `:245`)
- Evidence: `private Task<TestSuitesViewModel> OnOutlineLibraryWithTimersAsync() => OnLibraryTestAsync();` - it neither opens the outline nor installs timers (the caller does `UseFakeTimers()` itself).
- Why it matters: The name says it sets up fake timers and an outline; it does neither, which misleads maintainers.
- Direction: Call `OnLibraryTestAsync()` directly and remove the alias.
- Confidence: high

### T02-09 · CONSISTENCY · P3 · `[Collection("Shielding constants")]` is redundant and inconsistently applied
- Where: `Tests/Olympus_2.Tests/Calculation/ArcherCalculatorTests.cs:11` (and its comment in `Without_a_kvp_the_fit_comes_from_the_constants_file...`); other static-file mutators `Calculation/RadionuclideDataTests.cs` (`RadionuclideDataServiceTests`) and `Calculation/NmShieldingTests.cs:` `The_data_file_can_set_a_dose_rate_constant` are not in any collection
- Evidence: `TestEnvironment.cs` sets `[assembly: CollectionBehavior(DisableTestParallelization = true)]`, so no two tests ever run together. The comment claims the collection is what keeps other reloading tests from running meanwhile. Tests that write/delete the real `radionuclide-data.json` in the data folder carry no such marker.
- Why it matters: Today harmless, but the comment gives false assurance; if parallelisation is ever enabled, the radionuclide file tests would race with each other and with `NmShieldingTests`/`SurveyPlannerTests` readers while the Archer tests appear protected.
- Direction: Either drop the collection attributes and rely on the assembly setting (updating the comment), or put every test that writes shared constants/data files in one collection.
- Confidence: medium

### T02-10 · PERF · P3 · About 30 Designer test classes build a fully seeded (`includeSuites: true`) database per test
- Where: `Tests/Olympus_2.Tests/Designer/*` (e.g. `SuiteListScreensTests.cs:12`, `PageTabBreadcrumbTests.cs`, `SuiteSeedBannerTests.cs`, `ReleasesTabTests.cs`, `ForEachDesignerTests.cs`, three tests in `PageCopyRenameGuardTests.cs`, three classes in `TestSuitesViewRenderTests.cs`)
- Evidence: `TestDatabase.cs` states that suite seeding runs per test and "added about 45 s (21 %) to the full run when every test database had it". These classes call `TestDatabase.Create(includeSuites: true)` in a per-test constructor even where the test only reads (e.g. `Modality_filter_buttons_count_the_suites...`, `Status_icon_follows_the_status`, `Only_the_Suites_tab_counts_as_the_suites_tab`, `The_page_draws_its_tabs_and_panes_when_shown`).
- Why it matters: This slice alone contributes roughly 250 seeded databases; read-only classes could share one.
- Direction: For classes whose tests never mutate persisted data, use an xunit `IClassFixture` holding one seeded `TestDatabase` (taking care that `TestDatabase.Dispose` resets static `GlobalConfig`); leave mutating classes as they are.
- Confidence: low

#### Not covered
(none - all 83 files in the bundle are in the reference file)

## T03: `Tests/Olympus_2.Tests/Imaging`, `Tests/Olympus_2.Tests/Infrastructure`, `Tests/Olympus_2.Tests/Integration`, `Tests/Olympus_2.Tests/Perf`

### T03-01 · BUG · P2 · Exit-backup test wipes the backup folder and leaves backup settings changed
- Where: `Tests/Olympus_2.Tests/Integration/SaveFailureRecoveryTests.cs:29-33`
- Evidence: the test deletes every file in `BackupService.Folder`, then sets `BackupService.Settings.AutomaticBackups = true` and `BackupOnExit = true`, with no restore in a `finally`.
- Why it matters: the static settings stay changed for every later test in a randomly ordered, non-parallel run, and if the folder is not under the temp data root the test deletes real backups.
- Direction: save and restore the two settings, and confirm `BackupService.Folder` resolves under `TestEnvironment.Root`.
- Confidence: medium

### T03-02 · BUG · P2 · Abandoned-loads test only checks an upper bound
- Where: `Tests/Olympus_2.Tests/Imaging/ReviewFixTests.cs:87` (blocking gate at line 28)
- Evidence: `Assert.True(loads.Count <= 4, ...)` while a slice loader blocks on `gate.Task.Wait()`.
- Why it matters: a loader that loads nothing, or one that never skips, passes only if it stays under 4; the bound cannot show that abandoned loads were skipped, and the blocking wait can hang the run if the gate is never released.
- Direction: assert the exact expected load set and release the gate with a timeout.
- Confidence: medium

### T03-03 · BUG · P3 · Modified-date check cannot fail
- Where: `Tests/Olympus_2.Tests/Integration/DatabaseTests.cs:252`
- Evidence: `Assert.True(d.ModifiedDate >= d.CreatedDate);` in `Updating_replaces_the_barrier_list`.
- Why it matters: both dates are stamped by the same save path, so equal values pass; the assertion does not show that the update touched ModifiedDate.
- Direction: compare against a value captured before the update, or assert `>` with a controlled clock.
- Confidence: medium

### T03-04 · BUG · P2 · Viewer tests use the real %TEMP%/Olympus folders
- Where: `Tests/Olympus_2.Tests/Imaging/ViewerPolishTests.cs:49`; `Tests/Olympus_2.Tests/Imaging/NativePixelReaderTests.cs:243`
- Evidence: both build paths from `Path.GetTempPath()/Olympus/ViewerImport` and `.../ViewerWarmUp` instead of `TestEnvironment.Root`.
- Why it matters: tests share state with a real running app and with each other; folder-diff assertions can fail when another process writes there, and files are left behind after the run.
- Direction: point the app's temp roots at `TestEnvironment.Root` or an injected folder, as is done for OLYMPUS_DATA_DIR.
- Confidence: medium

### T03-05 · BUG · P3 · TestDatabase sets a global app state and never restores it
- Where: `Tests/Olympus_2.Tests/Infrastructure/TestEnvironment.cs:119` (also `Integration/TestingTests.cs` `Older_databases_gain_the_reference_model_link...`)
- Evidence: `GlobalConfig.appState = "Design"` is set on creation and not restored on dispose; the TestingTests case also clears `currentUser` and sets the state without saving the previous value.
- Why it matters: static state leaks to tests that do not use `TestDatabase`, so results depend on the random run order.
- Direction: store the previous value in the fixture and restore it in `Dispose`.
- Confidence: medium

### T03-06 · BUG · P3 · Database connections are opened inline and never disposed
- Where: `Tests/Olympus_2.Tests/Integration/ReferenceFieldListTests.cs:315`; `Tests/Olympus_2.Tests/Integration/ServiceLogAndReportDeliveryTests.cs:92`
- Evidence: `Db.ScalarLong(Db.Open(), "SELECT COUNT(*) ...")` with no `using`.
- Why it matters: the pooled connection stays open until GC, which can hold the test database file open when the fixture deletes it and breaks tests that rely on no open pooled connection (for example WAL tests).
- Direction: use `using var c = db.Open();` as the neighbouring tests do.
- Confidence: high

### T03-07 · CONSISTENCY · P3 · Shielding verification test data is copy-pasted into four classes
- Where: `Integration/ShieldingVerificationTests.cs:14,29`; `Integration/ShieldingVerificationSectionsStorageTests.cs:15,31`; `Integration/VerificationFollowUpTests.cs:28,44`; `Integration/SaveFailureRecoveryTests.cs:57`
- Evidence: a diff of the first two `AddDesign` helpers differs only by an optional method parameter and one barrier value; `NewVerification` differs only in points and meter fields; the third `AddDesign` is `internal static` but has no outside caller; `ShieldingVerificationTests.CountRows` also duplicates inline SQL in other classes.
- Why it matters: a schema or default change must be fixed in four places and the copies drift.
- Direction: move one parameterised builder into `Infrastructure` (next to `TestingTestData`).
- Confidence: high

### T03-08 · CONSISTENCY · P3 · Blank-resolution refusal is tested twice
- Where: `Tests/Olympus_2.Tests/Integration/RoadmapFeatureTests.cs:164` and `:184`
- Evidence: `Resolving_an_issue_without_describing_the_fix_is_refused` repeats the same setup and the same `Assert.Throws<ArgumentException>(... Resolve(issue.Id, "  ", DateTime.Now))` already inside `An_issue_can_be_assigned_then_resolved_and_the_resolution_is_kept`.
- Why it matters: two tests build the same failing session for one behaviour, and the second adds no coverage.
- Direction: drop the repeated line from the first test or merge into a Theory over blank values.
- Confidence: high

### T03-09 · BUG · P3 · Wall-clock budget test runs in the default suite
- Where: `Tests/Olympus_2.Tests/Perf/PageEvaluatorPerfTests.cs:7-16`
- Evidence: a plain `[Fact]` asserts `watch.Elapsed < TimeSpan.FromSeconds(5)`, while the other Perf tests are `Explicit`.
- Why it matters: a loaded or Debug-build machine can fail it without a regression, so it is time dependent; a 5 second budget for this workload also cannot catch a moderate slowdown.
- Direction: mark it `Explicit` like its siblings, or assert operation counts instead of time.
- Confidence: medium

### T03-10 · BUG · P3 · Render smoke test asserts only that a frame exists
- Where: `Tests/Olympus_2.Tests/Integration/TestingTests.cs` `The_testing_views_render` (lines 637-690)
- Evidence: every check is `Assert.NotNull(window.CaptureRenderedFrame())` plus one `HasPerformance`; the windows are closed at the end with no `try/finally`.
- Why it matters: a blank or broken view still returns a frame, so the test fails only on an exception; when it fails midway the open headless windows leak into later tests.
- Direction: assert on named controls or non-blank pixels, and close windows in `finally`.
- Confidence: medium

### T03-11 · BUG · P3 · Calendar-day tests read DateTime.Today more than once
- Where: `Tests/Olympus_2.Tests/Integration/RoadmapFeatureTests.cs:310,358`; `Tests/Olympus_2.Tests/Integration/SaveFailureRecoveryTests.cs` (uses `DateTime.Today` and `DateTime.Now`)
- Evidence: the QC daily and weekly tests set `CreatedDate = DateTime.Today.AddDays(...)` and then take a second `DateTime.Today`; the weekly test also depends on which weekday it runs.
- Why it matters: a run that crosses midnight, or a Sunday-versus-Monday boundary, can change the Missed/Due/Done result.
- Direction: capture `today` once and pass it through, or use fixed dates as the neighbouring tests do.
- Confidence: low

#### Not covered

## T04: `Tests/Olympus_2.Tests/ReportDesigner`, `Tests/Olympus_2.Tests/Reporting`, `Tests/Olympus_2.Tests/Services`, `Tests/Olympus_2.Tests/Simulation`

### T04-01 · CONSISTENCY · P3 · Fixed-sleep polling loop for background reconstruction load
Where: `Tests/Olympus_2.Tests/Simulation/InstrumentWorkspaceTests.cs:212`
Evidence: `for (var i = 0; i < 50 && study.Reconstructions.Count == 0; i++) { Thread.Sleep(20); Dispatcher.UIThread.RunJobs(); }` followed by `Assert.NotEmpty(study.Reconstructions)`. The test waits up to about 1 s of wall time for a background load.
Why it matters: On a slow or loaded CI machine the 1 s ceiling can expire and the test fails with a misleading "empty" assertion. On a fast machine it adds sleep time for nothing.
Direction: Await the load's completion signal (or a Task exposed by the view model) while pumping the dispatcher, with a generous timeout and a message naming what was awaited.
Confidence: medium

### T04-02 · CONSISTENCY · P3 · Two private FakeHost classes duplicate the same ILayoutHost stub
Where: `Tests/Olympus_2.Tests/ReportDesigner/PreviewTests.cs:42` and `Tests/Olympus_2.Tests/ReportDesigner/BlockPropertiesTests.cs:36`
Evidence: Both files declare `private sealed class FakeHost : ILayoutHost` in the same test project.
Why it matters: A change to the `ILayoutHost` interface needs two edits, and the two fakes can drift so that identical tests behave differently.
Direction: Move one shared fake into the report-designer test infrastructure (next to ReportTestContext) and use it from both files.
Confidence: medium

### T04-03 · CONSISTENCY · P3 · Timing-based wait to detect an absent write in the backup test
Where: `Tests/Olympus_2.Tests/Services/BackupAndLogTests.cs:138`
Evidence: `Thread.Sleep(50);   // a write now would show as a later time (NTFS keeps 100 ns)` precedes a comparison of file last-write times.
Why it matters: The "no write happened" check depends on file-system timestamp granularity. On file systems with coarse timestamps (1 s or 2 s) a real write inside the window is not detectable, so the test could pass while the behaviour is broken.
Direction: Compare file length plus a content hash or the WAL frame count, rather than timestamps.
Confidence: low

#### Not covered

## T05: `Tests/Olympus_2.Tests/Simulation`, `Tests/Olympus_2.Tests/SuiteFormulas`

### T05-01 · BUG · P3 · KernelPicker regexes assume a "." decimal separator but production formats with the current culture
- Where: `Tests/Olympus_2.Tests/Simulation/KernelPickerTests.cs:48`, `:81`, `:116`, `:133`
- Evidence: these assertions use `\d+\.\d` (and `8\.7`) against `DecodeLine2`, `ReadoutText`, `LimitedSentence` and `CurveAccessibleName`. The same file at lines 139-140 and `KernelSectionTests.cs` (`[.,]`, `.Replace(',', '.')`) and `PipelineWorkspaceTests.cs` (`Replace(',', '.')`) already work around a comma decimal, and production formats with `{x:0.0}` / `CultureInfo.CurrentCulture` (`KernelDetails.cs:53`, `KernelPickerViewModel.Readouts.cs:84`). `TestEnvironment` never sets an invariant culture.
- Why it matters: on a machine with a comma-decimal culture (the app targets medical physics sites that include such locales) these tests fail while neighbouring ones pass, so the suite is culture-dependent and inconsistent.
- Direction: use `[.,]` in the four regexes (as `KernelSectionTests` does) or set `CultureInfo.CurrentCulture` to a fixed culture in a shared test fixture.
- Confidence: medium

### T05-02 · BUG · P3 · `Pending` doc comment says the list is empty but it holds 8 entries
- Where: `Tests/Olympus_2.Tests/SuiteFormulas/EngineDifferentialTests.cs:~62-72`
- Evidence: the summary reads "It is empty: every formula must agree." while `Pending` contains eight `"page variable: no old-engine value"` entries, and `Cases()` skips each of them.
- Why it matters: a reader trusts that no formula is excluded from the old-vs-new comparison; eight formulas silently are (they are only covered elsewhere, by `GuidePageExamplesTests`).
- Direction: fix the comment to say the 8 page-variable formulas are skipped because the frozen old engine had no page variables, and point to `GuidePageExamplesTests` as their coverage.
- Confidence: high

### T05-03 · BUG · P3 · `E314_to_E319_are_not_not_performed` runs over all 16 error rows and repeats the other theory's asserts
- Where: `Tests/Olympus_2.Tests/SuiteFormulas/PageErrorCodeTests.cs:30-32`
- Evidence: the theory uses `MemberData(nameof(Errors))`, whose rows include F218-F227 and E320, not only E314-E319. Its body re-asserts `Code` and `Message` (already asserted by `Each_new_code_factory_gives_its_code_and_message`) and adds `IsNotPerformed == false`. `E320_is_not_in_IsNotPerformed` separately asserts the same for E320.
- Why it matters: the name contradicts the data, and 16 rows duplicate asserts; the only new assertion is `IsNotPerformed` false for every code, which the name hides.
- Direction: rename to something like `No_page_error_code_is_a_not_performed_status` and drop the repeated code/message asserts; fold the E320 test in or keep it with a clearer reason.
- Confidence: high

### T05-04 · CONSISTENCY · P2 · The same user, sign-in wrapper and window helpers are copy-pasted across many Simulation test files
- Where: `static readonly User Pat` in 13 files (`IterativeMethodTests`, `PhantomsTabTests`, `PipelineNodeValuesTests`, `ReconstructionsTests`, `SimulatedUnitsTabTests`, `SimulationJobsTests`, `SimulationManagerTests`, `SimulationShortcutTests`, `SimulationPageTests`, `StudiesTabTests`, `StudyActionsTests`, `StudyFlowTests`, `SimulationStorageTests`); `As<T>`/`As(Action)` (set `GlobalConfig.currentUser`, run, reset) in 10 of them; `Show(Control)` in 7 (`PipelineWorkspaceTests`, `LayoutParityTests`, `SimulationPageTests`, `SimulationClassesRenderTests`, `SimulationShortcutTests`, `StudySetupTests`, `WorkspaceTests`); `Named<T>` in 5 (`KernelPickerTests`, `PipelineWorkspaceTests`, `NotebookWorkspaceTests`, `SentenceEditorTests`, plus one outside this slice)
- Evidence: the `Pat` literal (UserId 2, "pat", Physicist) and the 4-line `As` body are identical in each file; `SimulationManagerTests` also defines Admin/Sam with other ids. `ReconstructionsTests.As` and `StudyActionsTests.As` are public/internal copies other files could already reuse.
- Why it matters: any change to the sign-in convention (for example the user's fields or how the audit user is read) must be made in more than ten places, and one missed copy would hide a failure or leak a signed-in user into the next test (parallelism is off, so a leaked `currentUser` would carry over).
- Direction: add one shared `TestUsers` (Pat, Sam, Admin, Cora) and `SignedIn.As(...)` helper beside `TestDatabase`, and a shared `Headless.Show/Named` helper; replace the copies.
- Confidence: high

### T05-05 · CONSISTENCY · P3 · Temp-folder setup and clean-up differ between test classes
- Where: `PipelineToDicomTests.cs:20-34` (own `%TEMP%/OlympusTests/sim-p2d-*`, deletion retried 5 times with `Thread.Sleep(100)`), `SimulationThumbnailsTests.cs:13-26` (`Path.GetTempPath()`, no retry), `SimulationDoseTests.cs:12-18`, `SimulationStoreTests.cs:14-21`, `PhantomMaterialOverridesTests.cs:11-16` (each `TestEnvironment.Root` + Guid, plain `Directory.Delete`), and `TempFolder` used by `IterativeDicomTests`/`SiemensStyleDicomTests`/`SimulatedSeriesGuardTests`
- Evidence: five different ways to make and delete a scratch folder; only `PipelineToDicomTests` retries on a briefly locked file (its comment calls the lock "a known flaky cause elsewhere"); `StudyActionsTests.TryDelete` is a sixth variant that swallows errors.
- Why it matters: the tests that scan DICOM or write many files can leave folders behind or fail in `Dispose` on a locked file, and the fix has to be applied per class.
- Direction: use `TempFolder` (or one shared helper with the retrying delete) everywhere.
- Confidence: medium

### T05-06 · PERF · P3 · Real-time waits in several Simulation tests
- Where: `StudyDoseEstimateTests.cs:23-32` (`Settle` loops `Task.Delay(25)` for `DraftAutosave.DefaultDelay` + 600 ms and is used at least twice in one test), `StudyPreviewTests.cs:22-30` (`PumpUntil`, up to 400 x 25 ms, used by most study-screen tests), `StudyPreviewTests.cs:67` (Auto Preview "after 600 ms" really waits), `SimulationJobsTests.cs` / `SimulationJobsFakes.cs:50-51` (`Quiet` 300 ms negative waits in several tests), `SimulationJobsLifecycleTests.cs:232` (`Thread.Sleep(1)` poll)
- Evidence: fixed delays rather than a fake clock or an awaitable signal; assembly-wide `DisableTestParallelization` means these add up serially. `SimulationJobsTests.Progress_reaches_subscribers_at_most_ten_times_a_second` already shows the fake-clock approach (`JobsScope(clockMs)`).
- Why it matters: slower runs, and the "must not happen within 300 ms" checks can only pass vacuously on a slow machine (they cannot catch a late start).
- Direction: expose the autosave/debounce delays as injectable (as the jobs clock is) so tests can advance time, and prefer completion signals over `PumpUntil` polling.
- Confidence: medium

### T05-07 · CONSISTENCY · P3 · Four layout leak tests repeat the same GC/weak-reference blocks and overlap in what they cover
- Where: `LayoutParityTests.Frames.cs:26,98`, `LayoutParityTests.Leaks.cs:24,58,222` (GC.Collect pairs at Frames:50-52,110-112 and Leaks:42-44,79-81,236-238)
- Evidence: `Workspaces_drawn_once_then_switched_20_times_undrawn_leave_no_view_alive`, `The_viewer_chrome_follows_every_switch_drawn_and_no_view_outlives_it`, `The_one_viewer_moves_into_each_workspace_and_no_workspace_view_outlives_20_switches`, `Opening_and_closing_Measurements_...` and `No_workspace_view_outlives_a_switch_between_any_pair_of_workspaces` each switch workspaces, run `GC.Collect()`/finalizers, then assert no weak reference survives; the pair switching and the 20-switch loops differ mainly in the driver helper.
- Why it matters: the collect-and-check block is pasted five times, so a change to how leaks are detected (extra GC passes, a dispatcher flush as in `StudyScreenLeakTests.Flush`) must be repeated, and each test pays for a full multi-layout render.
- Direction: one `AssertNoSurvivors(IEnumerable<WeakReference<Control>>, Window)` helper in the partial class that does the collection and `ReferencePathTo` reporting; merge the two "pair" tests if both are needed.
- Confidence: medium

### T05-08 · CONSISTENCY · P3 · Pipeline inspector KernelPicker checks exist twice with the same window sizes
- Where: `PipelineWorkspaceTests.cs:169-236` (`The_inspector_holds_the_whole_KernelPicker_unclipped_at_InspectorWidth`, `The_decode_line_takes_at_most_two_lines_at_InspectorWidth`, 1366x768 and 2277x1280) and `StudyScreenLayoutTests.cs:170-290` (`The_KernelPicker_is_whole_where_it_is_shown_whole_and_its_decode_line_takes_at_most_two_lines` over every layout x 4 sizes, plus `The_Pipeline_inspector_runs_the_full_height_and_scrolls_to_the_whole_KernelPicker`)
- Evidence: both assert that every part of the picker is inside the picker and the scroll viewer and that the decode line takes at most two lines, for the Pipeline inspector at the same two sizes; the Layout test is a superset.
- Why it matters: duplicate headless renders (the layout theory alone is 4 layouts x 4 sizes) and two places to update when the picker layout changes.
- Direction: keep the `InspectorWidth` token check in `PipelineWorkspaceTests` and drop its overlapping decode-line and unclipped tests, or delete the Pipeline rows from the layout theory.
- Confidence: medium

### T05-09 · CONSISTENCY · P3 · Hard-coded shipped-test count in the differential test
- Where: `Tests/Olympus_2.Tests/SuiteFormulas/FormulaDifferentialTests.cs:~124`
- Evidence: `Assert.Equal(87 * ReadingsPerTest, compared)` follows `Assert.Equal(Modalities.All.Sum(m => TestProtocolService.Default(m)!.Tests.Count), tests)`; 87 is a second copy of the count of shipped default tests.
- Why it matters: adding or removing a shipped protocol test fails this test on a magic number that carries no information beyond the line above it.
- Direction: assert `tests * ReadingsPerTest` (or the checklist-excluding count computed from the same loop).
- Confidence: medium

### T05-10 · BUG · P3 · "Drawn once" thumbnail check relies on file modification time equality
- Where: `Tests/Olympus_2.Tests/Simulation/SimulationThumbnailsTests.cs:98-101`
- Evidence: the test reads `File.GetLastWriteTimeUtc`, calls `PhantomThumbnailAsync` again and asserts the time is unchanged, with no delay between the two calls.
- Why it matters: a regression that rewrites the file would still pass on a file system with coarse timestamps (or when the rewrite lands in the same tick), so the test can never fail there.
- Direction: set the file's last-write time to a past value before the second call (or count draws through a seam) and then assert it is not changed.
- Confidence: low

#### Not covered
(none) All 79 files in the bundle are covered in the reference file. Method-level rows for the large formula language files (`FormulaEvaluatorLanguageTests`, `FormulaParserLanguageTests`, `FormulaTypesetterTests`, `FormulaValidatorLanguageTests`, `FormulaValidatorTests`, `FormulaParserTests`, `PageCompletionTests`) describe inputs/asserts from test names and sampled assertion lines rather than every line of each body.

## T06: `Tests/Olympus_2.Tests/SuiteFormulas`, `Tests/Olympus_2.Tests/Suites`, `Tests/Olympus_2.Tests/Sync`, `Tests/Olympus_2.Tests/ViewModels`

### T06-01 · BUG · P3 · Name says strings and comments make no token, body counts 7 tokens
- Where: `Tests/Olympus_2.Tests/SuiteFormulas/PortedLexerParserTests.cs:71`
- Evidence: `Numbers_words_symbols_and_strings_and_comments_make_no_token` tokenizes `1.5e-3 times sqrt(2) "if" // note` and asserts `Assert.Equal(7, t.Count)` with the first six tokens listed (number, word, word, parens, number); the name reads as "no token" for strings and comments.
- Why it matters: the name does not state what is pinned (whether the string yields one token and the comment none), so a regression in either is hard to read from a failure.
- Direction: rename to say what is asserted, and assert the token kinds of the 7th token and that the comment adds none.
- Confidence: medium

### T06-02 · BUG · P3 · Unknown-function test is named "with suggestion" but asserts no suggestion
- Where: `Tests/Olympus_2.Tests/SuiteFormulas/PortedEvaluatorTests.cs:647`
- Evidence: the body comment says "The suite parser gives no suggestion; the code and the name are asserted", and it only checks F103 and the quoted name for `sqr(4)` and `foo(4)`.
- Why it matters: the name promises a behaviour the test does not check, so a suggestion could never be pinned or noticed as missing.
- Direction: rename to `Unknown_function_is_F103_and_names_the_function`.
- Confidence: high

### T06-03 · CONSISTENCY · P3 · Same helpers copied across the Schema* and SuiteJson* test files
- Where: `Tests/Olympus_2.Tests/Suites/SchemaTwoTests.cs`, `SchemaThreeTests.cs`, `SuiteJsonPropertyTests.cs` (and others in the slice: `J`, `File`, `AssertError`, `Fresh`, `SignInAsAdmin`); `ViewModels/AdminLoadFailureTests.cs:12`, `AdminAssetBackupAndBrandFailureTests.cs:16`, `AdminPageTests` in `AccountsAndSettingsTests.cs:449`
- Evidence: each file redefines the same small builders; `SignInAsAdmin(db)` (skip password change, then pick Admin) appears three times in ViewModels, and `SuiteTestHelpers` already exists in the Suites folder.
- Why it matters: a change to sign-in or JSON helper setup has to be made in several places and can drift.
- Direction: move the repeated helpers into `SuiteTestHelpers` and a shared view-model test helper.
- Confidence: medium

### T06-04 · CONSISTENCY · P3 · Duplicate tests for the same rule in three files
- Where: `Suites/SchemaTwoTests.cs:70`, `Suites/SchemaThreeTests.cs:142`, `Suites/SuiteJsonPropertyTests.cs:127` (schema newer than supported is refused); `Suites/PreviousIdHistoryTests.cs:79` and `Suites/SchemaTwoContractsTests.cs:132` (`IdsOf` returns the id then its previous ids)
- Evidence: the pairs assert the same values, e.g. both `IdsOf` tests expect `{ "kvpAccuracy", "kvp", "kvpOld" }`.
- Why it matters: when the rule changes (a schema 6 appears) several tests fail for one reason, and the duplicates suggest coverage that is the same.
- Direction: keep one test per rule, in the file that owns the behaviour.
- Confidence: medium

### T06-05 · BUG · P3 · Schema test passes on any exception, and the schema path depends on repo layout
- Where: `Tests/Olympus_2.Tests/Suites/SuiteJsonPropertyTests.cs:956`
- Evidence: `The_schema_refuses_empty_inputs_without_pages` asserts only `Assert.NotNull(Record.Exception(() => WalkSchema(...)))`, so any failure, including a missing schema file from `SchemaPath()`, makes it pass.
- Why it matters: the test can pass while pinning nothing.
- Direction: assert the specific exception type or message from `WalkSchema` and that the schema file was found.
- Confidence: medium

### T06-06 · BUG · P3 · Wall-clock limit makes a migration test timing dependent
- Where: `Tests/Olympus_2.Tests/Sync/FixtureMigrationTests.cs:298`
- Evidence: `Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), ...)` after migrating 50,000 audit rows.
- Why it matters: on a loaded CI machine the test can fail with no code change; a regression to quadratic time would be caught only by a loose bound.
- Direction: keep the timing as output only, or assert on a count of statements or on a larger tolerance read from configuration.
- Confidence: low

### T06-07 · PERF · P3 · Exit asset backup test deletes every file in the shared backups folder
- Where: `Tests/Olympus_2.Tests/ViewModels/AccountChangeTests.cs:126`
- Evidence: the test deletes all files in `BackupService.Folder` and writes a sample jpg into `GlobalConfig.assetPath_Units`, and its `finally` restores two settings but does not reset `BackupService.Settings.AutomaticBackups` and `BackupOnExit`.
- Why it matters: `AutomaticBackups` and `BackupOnExit` stay true for later tests in the same process, which can change what they see.
- Direction: reset all four backup settings in `finally`, or wrap the settings in a disposable like `RestoreSettings`.
- Confidence: low

#### Not covered

## T07: `Tests/Olympus_2.Tests/ViewModels`

### T07-01 · BUG · P2 · View_Suite_command test ends in an unasserted Execute
- Where: Tests/Olympus_2.Tests/ViewModels/SuiteViewerTests.cs:158
- Evidence: `View_Suite_command_still_works_for_a_read_only_view_model_though_the_button_is_hidden` asserts `CanEdit`, `CanViewSuite` and `CanExecute`, then calls `testing.ViewSuiteCommand.Execute(null)` on a view model built with a throw-away `DialogManager` and asserts nothing afterwards.
- Why it matters: the name claims the command "works", but a command that does nothing, or throws nowhere, passes. Only the `CanExecute` flag is verified.
- Direction: keep the `DialogManager` in a local and assert (via `DialogProbe`) that a `SuiteViewerViewModel` dialog opened.
- Confidence: high

### T07-02 · BUG · P3 · "List open" test only asserts defaults of a fresh page
- Where: Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationEditorTests.cs:370
- Evidence: `The_editor_view_and_the_shielding_page_list_open` ends with `new ShieldingViewModel()` and `Assert.False(page.HasVerifications)` / `Assert.False(page.VerificationSelected)`. The page is never loaded or pointed at the saved verification, so both values are the defaults and hold whether or not the list works.
- Why it matters: the name promises the list opens, but that part cannot fail for any list defect. The `VerificationListRow` assertions above it do cover the row.
- Direction: select the design on the page and assert the saved verification appears with `HasVerifications` true, or drop the two lines and rename the test.
- Confidence: high

### T07-03 · BUG · P3 · Windows are closed only on the success path
- Where: Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationEditorTests.cs:370, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationSectionsEditorTests.cs:274, Tests/Olympus_2.Tests/ViewModels/SuiteViewerImagesTests.cs:280, Tests/Olympus_2.Tests/ViewModels/SuiteViewerImagesTests.cs:359, Tests/Olympus_2.Tests/ViewModels/SuiteViewerImagesTests.cs:381
- Evidence: each test calls `window.Show()` and then `window.Close()` as the last statement with no try/finally, while sibling tests in the same files (`The_editor_shows_at_most_one_Primary_button_in_every_state`, `Esc_and_both_Close_buttons...`) use `try { ... } finally { window.Close(); }`. `The_barrier_section_tabs_render...` also skips `DiscardUnsavedPhotos` on failure.
- Why it matters: a failing assertion leaves the headless window (and its bindings or timers) alive for later tests, which can turn one failure into several confusing ones.
- Direction: wrap in try/finally the way the neighbouring tests do.
- Confidence: medium

### T07-04 · CONSISTENCY · P3 · Manual sign-out try/finally duplicates the assembly-wide attribute
- Where: Tests/Olympus_2.Tests/ViewModels/TestEquipmentListTests.cs:25, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationLoadFailureTests.cs:57, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationEditorTests.cs:39
- Evidence: `[assembly: SignedOutAfterEachTest]` (Infrastructure/SignedOutAfterEachTest.cs:6) resets `GlobalConfig.currentUser` after every test, yet all six `TestEquipmentListTests` UI tests and all four `ShieldingVerificationLoadFailureTests` wrap their bodies in `try { ... } finally { GlobalConfig.currentUser = null; }`, and the editor fixtures null it in `Dispose`.
- Why it matters: roughly 100 lines of identical boilerplate and extra indentation hide the real arrange and assert steps, and the two mechanisms can drift apart.
- Direction: rely on the attribute; keep a `SignInAsAdmin(db)` helper in `TestDatabase` instead of repeating the three-line sign-in.
- Confidence: high

### T07-05 · CONSISTENCY · P3 · Same shielding design and check-source fixture built four times
- Where: Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationEditorTests.cs:47, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationSectionsEditorTests.cs:42, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationLoadFailureTests.cs:29, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationLoadFailureTests.cs:188
- Evidence: each builds the "Rad Room" or "Room" design with a wall "w1" and a North/Floor barrier, plus the same Cs-137 `TestInstrument` literal (SerialNumber "CS-1", reference date 2020-01-01). `Verification_editor_keeps_its_instruments_and_shows_an_error_when_the_inventory_reload_fails` re-inlines it even though `Seed(db)` sits in the same file. Activity differs (10 versus 20000), so the copies have already diverged.
- Why it matters: a change to design or instrument required fields has to be made in four places, and the differing activity is easy to miss.
- Direction: one shared `ShieldingVerificationTestData` helper with an activity parameter.
- Confidence: high

### T07-06 · CONSISTENCY · P3 · Hand-rolled dialog hosts duplicate `DialogProbe.Show`
- Where: Tests/Olympus_2.Tests/ViewModels/CalendarTests.cs:31, Tests/Olympus_2.Tests/ViewModels/EditGuardViewModelTests.cs:230, Tests/Olympus_2.Tests/ViewModels/EquipmentManagerStructureTests.cs:57, Tests/Olympus_2.Tests/ViewModels/ShieldingVerificationEditorTests.cs:492
- Evidence: three private `ShowDialogs(page)` helpers each create a `DialogHost`, a 1600x1000 `Window` with a `Grid`, call `Show()` and `RunJobs()`, which is what `DialogProbe.Show(manager)` (ViewModels/DialogProbe.cs:25) already does plus a baseline for `IsOpen`. `DialogHostParts` in the editor tests reimplements `DialogProbe.Parts`.
- Why it matters: two ways of detecting "a dialog is open" exist; fixes to the probe (timing, baseline) do not reach the copies.
- Direction: use `DialogProbe.Show(page.Dialog)` and `IsOpen`; expose the part-count helper if the editor tests need it.
- Confidence: high

### T07-07 · CONSISTENCY · P3 · `AddAccount` copied three times with different sign-in behaviour
- Where: Tests/Olympus_2.Tests/ViewModels/BoardsPageTests.cs:22, Tests/Olympus_2.Tests/ViewModels/CalendarTests.cs:20, Tests/Olympus_2.Tests/ViewModels/ClientReportViewerTests.cs:54
- Evidence: `BoardsPageTests` and `CalendarTests` have identical bodies that call `UserManager.AddUser` directly; `ClientReportViewerTests` first nulls `GlobalConfig.currentUser`, adds the user, then restores it in a finally block.
- Why it matters: the variants differ on whether adding a user depends on who is signed in, so a test copying the wrong one can pass or fail for the wrong reason.
- Direction: one `TestDatabase.AddUser(username, level)` helper with the sign-out-and-restore behaviour.
- Confidence: medium

### T07-08 · PERF · P3 · Suite-seeded databases for tests that build their suite in memory
- Where: Tests/Olympus_2.Tests/ViewModels/PageCsvExportTests.cs:48, Tests/Olympus_2.Tests/ViewModels/PageTableImportTests.cs:23, Tests/Olympus_2.Tests/ViewModels/SuiteViewerPagesTests.cs:14, Tests/Olympus_2.Tests/ViewModels/TestSessionEditorCloseTests.cs:43
- Evidence: these files call `TestDatabase.Create(includeSuites: true)` (16 times in `PageCsvExportTests`, one test each in the others), but build their suite with `TestSessionEditorPagesTests.Suite()`, an in-memory `ResolvedSuite`, or a hand-made `SuiteAssignment` (fake release id 7, version id 30). Grep finds no `SuiteManager`, `ReleaseManager` or resolver call in `PageCsvExportTests`, `PageTableImportTests` or `SuiteViewerPagesTests`, and only the in-memory release in `TestSessionEditorCloseTests`.
- Why it matters: each test pays for seeding the suites, releases and versions it never reads, across about 20 tests with parallelism off.
- Direction: switch to `TestDatabase.Create()` and run the files; keep the flag only where a seeded suite is actually read. Not verifiable here without running the tests, since `TestManager.SaveSession` could depend on seeded rows.
- Confidence: low

#### Not covered

## T08: `Tests/Olympus.SyncService.Tests`, `Tests/Olympus_2.Tests/ViewModels`, `Tests/Olympus_2.Tests/Views`

### T08-01 · CONSISTENCY · P2 · SuiteAssignment/Setup helpers copy-pasted across many testing-dialog test files
- Where: `Tests/Olympus_2.Tests/ViewModels/TestSessionEditorSuiteTests.cs:36`, `Tests/Olympus_2.Tests/ViewModels/WalkthroughCalculationTests.cs:27`, `Tests/Olympus_2.Tests/ViewModels/UnitTestingSuiteTests.cs:17`
- Evidence: the `Assignment(SuiteDefinition)` helper (`new SuiteVersion { Id = 30, VersionNumber = 3, ... }`, Release 7 "Spring", "CT annual survey") appears verbatim in 8 files (grep also hits TestingDialogTests, ReleaseTemplateTests, TestSessionEditorCloseTests, MultiReadingDialogTests, MultiReadingFlowTests, StartFromLastTests). The `Setup()` tuple helper (suites db, SkipAdminPasswordChange, sign in as Admin, UseInvariantNumbers, AddSiteAndUnit) is also repeated in at least 5 files.
- Why it matters: a change to SuiteAssignment's constructor must be edited in 8 places; copies can drift.
- Direction: move both into `Tests/Infrastructure/TestingTestData` (or a small `SuiteTestFixture`) and call them from each file.
- Confidence: high

### T08-02 · BUG · P2 · Trial-run test asserts wall-clock budgets, so it can fail on a slow or loaded CI machine
- Where: `Tests/Olympus_2.Tests/ViewModels/XRayRoomTrialRunTests.cs:~72`
- Evidence: `Assert.True(clock.ElapsedMilliseconds < 8000, ...)` and `< 20000` around building a 53-test editor and drawing it in a headless window.
- Why it matters: time-dependent assertion; a loaded runner (or a first-run JIT) can fail without any regression, and a real regression under the limit goes unnoticed.
- Direction: assert the structural outcome the fix guarantees (drawn page count equals distinct pages, already asserted) and drop or widen the time budget, or move it to a separate perf-category test.
- Confidence: medium

### T08-03 · BUG · P3 · DesignerStyleTests allow-list is permanently empty, so one test can never fail and the allow-list path is dead
- Where: `Tests/Olympus_2.Tests/Views/DesignerStyleTests.cs:8` (AllowList), `:~170` (`Every_allow_list_entry_still_matches_a_violation`), `IsAllowed`
- Evidence: `private static readonly Dictionary<string, (string Attribute, string Reason)[]> AllowList = new();` is never populated; the stale-entry test iterates it, and `IsAllowed` always returns false.
- Why it matters: `Every_allow_list_entry_still_matches_a_violation` asserts nothing today; it is only a latent guard.
- Direction: either delete the allow list, `IsAllowed` and the stale test until an exception is needed, or keep them and add a comment that the empty list is intentional (and make the test skip when empty).
- Confidence: high

### T08-04 · BUG · P3 · `Input_page_views_are_in_the_TestEditorPane_host_scan` name contradicts its body
- Where: `Tests/Olympus_2.Tests/Views/DesignerStyleTests.cs:~203`
- Evidence: the test only checks that three file names exist in `Views/Designer`; it never checks them against any scan (the host scan in the previous test walks every `Views/**/*.axaml`, which already covers them).
- Why it matters: the name promises coverage of a scan that the test does not touch; it is a file-exists check.
- Direction: rename to something like `Input_page_views_live_in_Views_Designer`, or drop it as the recursive scan already covers any moved file.
- Confidence: medium

### T08-05 · DEAD · P3 · Empty exception tables in DialogAnatomyTests (`WidthExceptions`) make a branch unreachable
- Where: `Tests/Olympus_2.Tests/Views/DialogAnatomyTests.cs:~190` (`WidthExceptions`) and the `if (!WidthExceptions.ContainsKey(name))` in `The_dialog_source_uses_a_width_token_and_a_primary_only_when_it_is_not_a_viewer`
- Evidence: `private static readonly Dictionary<string, string> WidthExceptions = new();` is never filled, so the condition is always true.
- Why it matters: dead configuration; same pattern as the empty AllowList in DesignerStyleTests, with no check that stale entries are removed.
- Direction: remove it until an exception is genuinely needed.
- Confidence: high

### T08-06 · CONSISTENCY · P3 · `RepoRoot()` (walk up to Olympus_2.sln) is re-implemented per test class
- Where: `Tests/Olympus_2.Tests/Views/DialogAnatomyTests.cs:~175`, `Tests/Olympus_2.Tests/Views/DesignerStyleTests.cs:~64`, `Tests/Olympus_2.Tests/ViewModels/XRayRoomTrialRunTests.cs:~20` (CallerFilePath variant)
- Evidence: three near-identical solution-root finders (two use `AppContext.BaseDirectory`, one `CallerFilePath`); also `Tests/Olympus_2.Tests/Views/InputPagesScreenLayoutTests.cs:7` (`Source()` walks to the sln itself); also copies in `Views/DesignerStyleTests.cs`, `Views/DialogAnatomyTests.cs`, `Views/PageLayoutGuardTests.cs`, `Views/ShieldingDesignEditorDialogTests.cs`, `ViewModels/XRayRoomTrialRunTests.cs` and `Tests/Olympus.SyncService.Tests/MinimumAppVersionTests.cs` (`RepoRoot()` looking for any `*.sln`).
- Why it matters: copy-pasted helper with differing strategies (the CallerFilePath one breaks if tests are run from a prebuilt output on another machine).
- Direction: one `TestPaths.RepoRoot()` in Tests/Infrastructure.
- Confidence: medium

### T08-07 · PERF · P3 · Dialog close test polls with `Thread.Sleep(50)` on the UI thread
- Where: `Tests/Olympus_2.Tests/Views/DialogAnatomyTests.cs:~250` (`A_dialog_with_a_header_replaces_the_hosts_own_close_button`)
- Evidence: `for (var i = 0; i < 60 && DialogProbe.IsOpen(host); i++) { Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); }` (up to 3 s) waiting on the close animation.
- Why it matters: real-time wait in a headless test; adds delay and can flake if animation timing changes.
- Direction: drive the headless clock or use a shared `DialogProbe.WaitClosed` helper with a bounded await instead of sleeping.
- Confidence: low

### T08-08 · BUG · P3 · `closes <= 1` cannot detect a missing or repeated close request
- Where: `Tests/Olympus_2.Tests/Views/DicomViewerWindowTests.cs:~121` (`Closing_the_hosting_window_while_popped_out_closes_the_side_panel_window_and_disposes_once`)
- Evidence: `Assert.True(closes <= 1);` after hosting-window close; the name says "disposes once" but disposal is only checked with `IsDisposed`, and `closes` may be 0.
- Why it matters: the "once" part of the name is not pinned (a never-raised event would also pass).
- Direction: assert `Assert.Equal(1, closes)` if the event is expected exactly once, or drop the `closes` check and rename.
- Confidence: medium

### T08-09 · BUG · P3 · `Copy_summary_reports_in_the_status_line_without_a_clipboard` expects whichever outcome the environment gives
- Where: `Tests/Olympus_2.Tests/Views/HeaderTabViewTests.cs:~73`
- Evidence: `Assert.Equal(hasClipboard ? "Summary copied." : "Could not copy the summary.", vm.StatusText);` where `hasClipboard` is computed from the live TopLevel.
- Why it matters: the test is environment-dependent and recomputes the expected value from the same condition the code branches on, so one of the two branches is never exercised in a given environment; the test name says "without a clipboard" but does not force that case.
- Direction: make the clipboard absence explicit (a fake clipboard / hook on the VM) and test both branches separately.
- Confidence: medium

### T08-10 · BUG · P3 · `Follow_ups_detail_pane_is_wider_than_a_quarter_of_the_page` asserts a different range than its name
- Where: `Tests/Olympus_2.Tests/Views/ListPageBindingTests.cs:~121`
- Evidence: `Assert.InRange(share, 0.34, 0.45)` while the name states "wider than a quarter" (0.25) and the bound also caps the share.
- Why it matters: a layout change to 0.30 would fail a test whose name says it is fine; the name no longer describes the contract.
- Direction: rename to state the 34 to 45 percent window, or relax the bound to match the name.
- Confidence: low

### T08-11 · CONSISTENCY · P3 · `OutlinePaneTests` and `OutlineGroupTests` copy the same suite fixture and overlap on drop-position tests
- Where: `Tests/Olympus_2.Tests/Views/OutlinePaneTests.cs:12` (`Definition()`, `Order()`, `Show`) and `Tests/Olympus_2.Tests/Views/OutlineGroupTests.cs:11`
- Evidence: both files declare near-identical `Definition()` (four tests, sections First/Second[/Third]) and `Order()`, and both build `OutlineRowSlot` arrays to test `DropTargetFor` / `GroupDropTargetFor`; both also open the pane with `new Window { Width = 1200, Height = 800 }` and the same header-container lookup.
- Why it matters: the two classes test one component (`OutlinePane`) and will drift; a change to `OutlineRowSlot` needs edits in both.
- Direction: fold `OutlineGroupTests` into `OutlinePaneTests` (or share a small `OutlineTestData` helper).
- Confidence: medium

### T08-12 · DEAD · P3 · Two overlapping env-var-gated screenshot tests that always skip in normal runs
- Where: `Tests/Olympus_2.Tests/Views/RedesignScreenshotTests.cs:15` (`Screenshots_of_every_page_for_the_redesign_review`) and `Tests/Olympus_2.Tests/Views/SharedStyleTests.cs:~190` (`Preview_png_of_pages_for_eyeballing`); also `MathBlockTests.Preview_png_for_eyeballing` and `ViewerPreviewTests.Preview_png_of_the_viewer` (same `OLYMPUS_PAGE_PREVIEW` variable as the SharedStyleTests one)
- Evidence: each starts with `Assert.Skip("Set OLYMPUS_... to ...")`; the SharedStyleTests one rebuilds the same demo data, theme loop and Equipment Manager / Shielding / Dosimetry / Test Equipment / QC / Resources / Follow-ups pages that the Redesign test already screenshots; the Redesign test also sleeps `Thread.Sleep(120)` six times per capture.
- Why it matters: they are never run in CI so they can rot silently (the page list in `Pages()` is already a hand-kept 23-entry copy), and two of them duplicate setup.
- Direction: keep one screenshot tool (move to a tool/script outside the test assembly or tag it `[Trait("Category","Manual")]`) and delete the duplicate in SharedStyleTests.
- Confidence: medium

### T08-13 · CONSISTENCY · P3 · Site-picker lifecycle test is copy-pasted between the Equipment Manager and Shielding page tests
- Where: `Tests/Olympus_2.Tests/Views/ShieldingPageLayoutTests.cs:~38` (`The_page_starts_on_the_site_picker_and_opening_a_site_closes_it`, `Going_back_to_the_picker_keeps_...`) and `Tests/Olympus_2.Tests/Views/EquipmentManagerLayoutTests.cs:~22` (same names/assertions), also `ClientReportViewerLayoutTests` and `SitePickerTests` repeat picker/band assertions
- Evidence: both tests walk the same steps (starts on picker, open with nothing selected stays, select row alone stays, open closes, switcher, filter out open site returns to picker) with different page VMs.
- Why it matters: the behaviour belongs to a shared site-picker contract; two copies must be edited together and a third page (Client Report Viewer) re-asserts a subset.
- Direction: a generic helper or Theory over an `ISitePickerPage` abstraction (or shared base page VM test) used by each page.
- Confidence: medium

### T08-14 · CONSISTENCY · P3 · `ViewAndCanvasTests.cs` holds four unrelated classes whose names do not match the file
- Where: `Tests/Olympus_2.Tests/Views/ViewAndCanvasTests.cs:22` (`PageViewModelTests`), `:66` (`ViewTests`), `:155` (`FloorplanCanvasInteractionTests`), `:463` (`FloorplanCanvasEditingTests`)
- Evidence: no class is called `ViewAndCanvasTests`; two are view-model/page smoke tests under `Views/` (and `PageViewModelTests` duplicates the names of the ViewModels namespace tests such as `Olympus_2.Tests.ViewModels`); Floorplan canvas tests live next to the Dashboard smoke test.
- Why it matters: hard to find or filter (`dotnet test --filter FloorplanCanvas...`), and `Dashboard_counts_sites_and_units`-style VM tests are in the Views folder.
- Direction: split into `FloorplanCanvasInteractionTests.cs`, `FloorplanCanvasEditingTests.cs` and move the VM smoke tests to `ViewModels/`.
- Confidence: low

### T08-15 · BUG · P3 · WindowStandardTests resets the global UI scale to a hard-coded 2560x1440 rather than the value it found
- Where: `Tests/Olympus_2.Tests/Views/WindowStandardTests.cs:~35` and `:~60` (`finally { UiScaleService.Update(null, new Size(2560, 1440)); }`)
- Evidence: both tests call `UiScaleService.Update(null, new Size(1920, 1080))` / `(2560, 1440)` on a process-wide static service and "restore" by assuming 2560x1440 was the previous state.
- Why it matters: leaks static state between tests; any other test (or the default) that assumes a different starting scale becomes order-dependent, and a test running in parallel with these would see the scale change.
- Direction: capture the current scale/settings before the test and restore exactly that, or give `UiScaleService` a test reset hook used by the headless test base class.
- Confidence: medium

### T08-16 · BUG · P3 · Series double-click test invokes a private handler by reflection with null arguments
- Where: `Tests/Olympus_2.Tests/Views/ViewerSidePanelViewTests.cs:~135` (`Double_clicking_a_series_opens_it_in_the_active_pane`)
- Evidence: `typeof(ViewerSeriesTab).GetMethod("OnSeriesDoubleTapped", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(tab, new object?[] { null, null })`.
- Why it matters: does not exercise the real double-tap gesture or binding in the XAML (a wrong event wiring would still pass), and a rename of the private method fails the test for a non-behavioural reason (NullReferenceException on `GetMethod(...)!`).
- Direction: raise `InputElement.DoubleTappedEvent` on the realized ListBoxItem, or expose an `internal` method/command the view calls.
- Confidence: medium

### T08-17 · DEAD · P3 · `_edits` counter in WalkthroughEditorPaneTests is incremented but never asserted
- Where: `Tests/Olympus_2.Tests/Views/WalkthroughEditorPaneTests.cs:33`, `:94`, `:591`
- Evidence: `private int _edits;` is passed as the `() => _edits++` change callback of `TestEditorViewModel` in `EditorFor` and in the last test, and no test reads `_edits`.
- Why it matters: the change-notification callback of the editor is never verified here; the counter suggests an intended assertion (edits notify the page) that is missing.
- Direction: assert the count in the edit tests (Add Step, Alt+Down, text change), or replace with `() => { }`.
- Confidence: high

### T08-18 · BUG · P3 · MinimumAppVersionTests hard-codes 2.0.25, so the test must be edited on every deliberate bump
- Where: `Tests/Olympus.SyncService.Tests/MinimumAppVersionTests.cs` (`Minimum_app_version_is_the_input_pages_release_and_not_above_the_app_version`)
- Evidence: asserts `MinimumAppVersion == new Version(2, 0, 25)` in addition to the "not above the app version" check.
- Why it matters: raising the minimum on purpose fails the test with no signal about whether it is a mistake; the literal duplicates the production constant and can drift or be changed blindly to green.
- Direction: keep the "not above app version" and plist-equality checks; drop the literal or move it to a named release-notes constant.
- Confidence: medium

### T08-19 · BUG · P3 · File upload idempotence test compares last-write time, which cannot prove the file was not rewritten
- Where: `Tests/Olympus.SyncService.Tests/FileTests.cs` (`Upload_StoresTheFileUnderItsHashPath_AndASecondUploadChangesNothing`)
- Evidence: after the second upload it compares `GetLastWriteTimeUtc` and bytes; an identical rewrite within filesystem timestamp resolution passes, and the clock is not controlled for file times.
- Why it matters: a regression that rewrites the blob (rather than skipping) would pass on coarse-resolution file systems.
- Direction: also assert the file inode/creation time, or set the blob's mtime to an old value before the second upload and assert it is unchanged.
- Confidence: medium

#### Not covered
Nothing: all 63 files in the slice are documented in the reference.

