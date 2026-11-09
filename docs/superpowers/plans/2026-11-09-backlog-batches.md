# Backlog batches: plan with model tiers

**Source:** `docs/backlog.md`, entries CHG-001..004 and ADD-001..004 (triaged 2026-11-09).

**Goal:** Deliver all eight entries in seven batches, each one Desktop session and one branch,
with every task done by the cheapest model that can do it reliably.

**This is the batch plan, not the step plan.** A batch session reads this file's
"Execution model" and its own batch only, inspects the code (`CLAUDE.md` §1), and posts its
own short plan before coding. Findings below were checked against the code on 2026-11-09.

## Execution model

| Tier | Model | Used for |
|---|---|---|
| **H** | `haiku` subagent | Mechanical edits with a fixed pattern: one more grid converted after the first, docs rows, test moves. |
| **S** | `sonnet` subagent | The default: view models, XAML, managers, tests with real logic. |
| **O** | `opus` subagent | Only B4's fast decode path and, if reached, the Rust library. |
| **L** | the lead | Design, integration, builds, the final check. Writes no task code beyond about 20 lines. |

- **Contracts first:** a batch with parallel tasks opens with the shared types and signatures.
- **Disjoint files:** tasks in one wave own different files. Tasks sharing a file run in sequence.
- **Finish each batch** with the `CLAUDE.md` §0a final build and full test run, set the entry
  to `fixed (hash)` in `docs/backlog.md`, and bump the patch version once (after B1 lands).

## Order and parallelism

| Order | Batch | Entries | Size | May run alongside |
|---|---|---|---|---|
| 1 | B1 Version number | CHG-003 | small | nothing (edits `CLAUDE.md`) |
| 2 | B2 Test-suite audit | CHG-004 | large | nothing (touches most of `Tests/`) |
| 3 | B3 Custom test interval | ADD-004 | small | B4, B5, B6 |
| 3 | B4 Series import speed | CHG-001 | large | B3, B5, B6 |
| 3 | B5 Viewer mouse and context menu | ADD-001 | medium | B3, B4, B6 |
| 3 | B6 Grouped tables | CHG-002 | large | B3, B4, B5 |
| 4 | B7 Unit work status and dashboard charts | ADD-003, ADD-002 | large | after B3 (both edit `TestSchedule.cs`) |

B2 goes early because a faster suite shortens every later batch's final check.

## B1 · CHG-003 Version number (small, L + S)

- **Found:** `Olympus_2.csproj` has `<Version>2.0.0</Version>`; Settings › About Olympus reads
  `AssemblyInformationalVersionAttribute` (`SettingsViewModel.Version`), so the label is wired
  correctly and only the number never moves.
- **Do:** add a rule to `CLAUDE.md` §0c: every PR or merged branch raises the patch number once
  (2.0.0 → 2.0.1); minor and major stay the user's call. Two branches that pick the same number:
  the second to merge rebases and takes the next one.
- **Test:** one test that the Settings version equals the assembly version and has three parts.
- **Risk:** `CLAUDE.md` and build settings wait for the board to merge (§4.2). The sync service's
  `MinimumAppVersion` is 2.0.0; patch bumps stay above it.

## B2 · CHG-004 Test-suite audit (large, L + S + H)

- **Found:** 145 test files, about 1,130 `[Fact]`/`[Theory]` attributes, two test projects.
- **Wave 0 (L):** record the baseline: full run time, the 30 slowest tests (`--logger trx`), and
  tests per area. Post the numbers.
- **Wave 1 (S, parallel by test folder):** per area, classify each test: keep · fix (asserts the
  wrong thing) · merge (duplicates another) · delete (covers removed behaviour) · speed up
  (shared fixture, smaller data, `[Fact]` instead of `[AvaloniaFact]` where no control is made).
  Each agent returns a table, not file contents.
- **Wave 2 (L):** list coverage gaps per `CODEBASE.md` section and assign the missing tests (S).
- **Wave 3 (H):** apply merges, deletions and moves.
- **Decided:** the agent deletes and merges on its own judgement and reports the list afterwards.
- **Done when:** all tests pass, the run time and count before and after are reported, and the
  removed tests are listed with a one-line reason each.

## B3 · ADD-004 Custom test interval (small, S)

- **Found:** storage already exists. `TestIntervals.IntervalMonths` holds any number per modality
  and `Units.TestIntervalMonths` is the per-unit override. Only the choices are fixed:
  `TestSchedule.ModalityChoices` and `UnitChoices` offer `StandardIntervals` only. **No schema change.**
- **Do:** add a "Custom…" choice to both lists that opens a months field (whole number, 1–120);
  the saved value then shows as "Every 14 months". Admin page › test intervals and the unit editor.
- **Tests:** choices include a stored custom value; 14 months gives the right due date; 0 and
  negative values are refused.

## B4 · CHG-001 Series import speed (large, L + O + S)

- **Acceptance (user):** `Olympus2\TestImages` fully loaded, every pixel decoded, in under 500 ms.
- **Found:** 2,324 files, 1.3 GB, all Explicit VR Little Endian (uncompressed, sampled 24 files),
  median 0.5 MB (512 × 512, 16 bit). So decoding here is read plus rescale, not a codec.
  Today `DicomSeriesLoader.Scan` opens each file with fo-dicom on one thread, and `FrameCache`
  decodes two frames at a time on demand and keeps 40 MB per pane. The PC has 16 logical cores.
- **Wave 0 (S): benchmark.** A console or test-explorer benchmark outside the CI suite, path from
  an environment variable, that reports scan time, decode time and total, each warm (files in the
  operating system's cache) and cold. Record today's numbers first.
- **Wave 1 (O): C# fast path.** For uncompressed transfer syntaxes: a minimal tag scanner that
  reads only the tags the viewer needs and the pixel-data offset (fo-dicom stays the fallback for
  anything it does not recognise); files read in parallel across all cores through memory mapping
  or `RandomAccess`; rescale with `System.Numerics.Tensors`/SIMD into pooled buffers.
- **Wave 2 (L): gate.** Under 500 ms → stop. Otherwise Wave 3.
- **Wave 3 (O): Rust library.** A `cdylib` (rayon, memmap2) behind one P/Invoke call that fills
  caller-owned buffers; C# path kept as the fallback when the library is missing. Needs a native
  build per platform (`CROSS_PLATFORM.md`), a CI change and packaging, which wait for the board.
- **Wave 4 (S): wire in.** Import shows series as they complete; `FrameCache` takes the preloaded
  frames; compressed files keep today's path.
- **Risks:**
  - *Memory.* Holding every decoded pixel is at least 1.3 GB (double that if frames are stored
    as 32-bit values), against today's 40 MB per pane. Store 16-bit and cap by available memory.
  - *Cold disk.* The first read after a restart cannot beat the drive: about 2.6 GB/s is needed,
    which an NVMe drive delivers and a SATA SSD (about 0.5 GB/s) does not. No code changes that;
    the benchmark reports cold and warm separately so the result is unambiguous.
- **Tests:** fast path and fo-dicom path give identical frames on `SyntheticDicom` series
  (CT, MR, MONOCHROME1, signed and unsigned, odd rescale slopes); unknown syntax falls back.

## B5 · ADD-001 Viewer mouse and context menu (medium, S)

- **Found:** `DicomImageCanvas.OnPointerPressed` today: right-drag = window/level, middle-drag =
  pan, left = tool. `DragThreshold` (4 px) already exists for the series drag.
- **Do:** middle-drag = window/level; right-drag past the threshold = pan; right click released
  inside the threshold = context menu. Menu: the Tools group of `ViewerRibbonLayout` (so the list
  cannot drift from the ribbon); over a measurement, Delete for that measurement.
- **Open (ASK in the entry):** other measurement actions, other menu items. Start with the above.
- **Docs:** `CODEBASE.md` §8.17 canvas row, user guide mouse table.
- **Tests:** headless pointer tests for click vs drag on each button; menu items match the ribbon;
  Delete removes the measurement under the pointer; read-only viewer window offers no Delete.

## B6 · CHG-002 Grouped tables (large, L + S + H)

- **Found:** Test equipment is already grouped (`HierarchicalTreeDataGridSource<TestEquipmentTreeRow>`,
  header rows by category). Every other list uses `FlatTreeDataGridSource`.
- **Wave 0 (S): shared piece.** Generalise the test-equipment pattern into one grouped-row type
  and builder: header rows with a count ("MRI (6)"), expanded on open, up to two levels,
  selection and `ListShortcuts` skip header rows, sorting applies inside each group.
- **Wave 1 (S, then H for repeats), files that differ run in parallel:**
  1. `EquipmentManagerViewModel` — Sites by State › Facility; Units by modality, new Room column;
     shielding designs by document type (shielding design, verification). One task, one file.
  2. `ShieldingViewModel` — the same three groupings.
  3. `FollowUpViewModels` — by site › severity.
  4. `DosimetryViewModels` — by exam type.
  5. `ClientReportViewerViewModel` — same as 1, read-only.
  6. `TestEquipmentViewModels` — move onto the shared type; confirm category = instrument type.
- **Open (ASK in the entry):** Sites and Units stay two grids unless told otherwise.
- **Risks:** `CODEBASE.md` §14.3: TreeDataGrid column lambdas are expression trees. Global search
  and "select this row" helpers must find rows inside groups.
- **Tests:** per list: group headers and counts, row count unchanged, selection, client filtering.

## B7 · ADD-003 Unit work status, then ADD-002 Dashboard charts (large, L + S)

- **Found:** `DueState` (up to date, due soon, overdue, never tested) is derived in
  `TestSchedule`. The Dashboard already draws one LiveCharts pie (`ModalityBreakdown`, `Series`).
- **Part 1 (S): ADD-003, derived, no schema change.** A pure function in `Models/Testing` that
  combines `DueState` with: a future calendar task for the unit → scheduled; a draft test session
  → being tested; a completed, unsigned session → report being finalized. The lead confirms these
  three sources against `CalendarTask` and `TestSession` first, and names the concept through the
  glossary ("status" is overloaded). Shown where the due state is shown today.
- **Part 2 (S): ADD-002.** The modality chart becomes one of a list of charts with a title each;
  left and right arrows step through them and the section title follows. Charts: equipment by
  modality (today's) · units by work status (pie: done, due soon, overdue, in progress) · tests
  completed per month (12 months) · overdue units by site · open follow-ups by severity · any
  further ones the lead proposes in its plan. Colours from the `ChartSeries1..8` tokens.
- **Tests:** status function table tests; each chart's numbers on demonstration data; arrows wrap;
  client accounts see only their sites' numbers.

## Questions still open (none blocks a start)

| Entry | Question | Default used until answered |
|---|---|---|
| ADD-001 | Menu items and measurement actions beyond Delete | Tools group + Delete |
| CHG-002 | Sort inside groups; one State › Facility › Unit tree | Sorting inside groups; two grids |
| ADD-003 | More sub-statuses than the three named | The three named |
| CHG-003 | Minor and major bumps | Manual, by the user |
