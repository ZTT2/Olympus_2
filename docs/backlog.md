# Olympus Backlog

Living list of bugs, layout errors and wanted changes. Written by the user, triaged and
worked by agents. Finished items live in [backlog-archive.md](backlog-archive.md).

## How to use this file (agents: read this block first)

1. **Read only the sections you need.** `grep -n "^### " docs/backlog.md` lists every entry.
   Read **Inbox** and **Open**; read **Parked** only when asked.
2. **Triage the Inbox.** Turn each raw line into a full entry under **Open** (next free ID
   for its Kind, e.g. `LAY-015`). Keep the user's wording in `Observed` / `Expected`.
   **Never invent expected behaviour, acceptance or repro steps**: if a mandatory field is
   unknown, put the question in `Notes` as `ASK:` and leave `Status: inbox`.
3. **Name things with the glossary** (`glossary.md`): `Area` is a glossary section name,
   `Where` uses exact on-screen labels. Locate code with `grep` on those labels.
4. **Plan from Open.** Group entries by `Area` and `Depends`, size each with the
   `CLAUDE.md` §0c tiers (`Size`), and propose batches. Do not start work the user has not
   asked for. Several entries touching the same file belong in one batch.
5. **Update `Status` as you go**; never delete an entry. On the green build set
   `Status: fixed (<short hash>)`. Only the user sets `verified`.
6. **Archive:** when an entry is `verified` (or `wontfix`), move the whole entry to
   `docs/backlog-archive.md` (newest first) in the same commit as the change.
7. **Keep it small.** Append or edit only the affected entries; never reflow the file.

### Entry format

```md
### LAY-014 · Settings: Save button clipped at 1280 px width
- Kind: BUG | LAY | CHG | ADD | REM
- Status: inbox | open | planned | in-progress | fixed (hash) | verified | parked | wontfix
- Priority: P1 blocks work · P2 annoying · P3 polish
- Area: <glossary section, e.g. Accounts and access>
- Where: <page › tab › control, exact on-screen labels>
- Observed: <what happens now>
- Expected: <what should happen; for ADD/CHG the wanted behaviour and why>
- Repro: <numbered steps, or "always">
- Evidence: <screenshot path, log line, build/commit>
- Acceptance: <checkable: how we know it is done>
- Size: small | medium | large      (agent fills in)
- Depends: <IDs>
- Notes: <decisions, rejected ideas, `ASK:` questions for the user>
```

- **Kinds:** `BUG` broken behaviour · `LAY` layout or visual error · `CHG` change something
  that exists · `ADD` new feature · `REM` remove something. ID = Kind + 3-digit number,
  numbered per Kind, never reused.
- **Mandatory:** Kind, Status, Where, and Observed (BUG/LAY) or Expected (CHG/ADD/REM).
  Everything else may be blank; blank is better than guessed.
- **Priority** defaults to P2 when unstated.

---

## Inbox

Raw notes, no format needed. One line each; add a screenshot path if you have one.

<!-- e.g. - login screen: button overlaps footer at small window  (C:\shots\login.png) -->

## Open

Ordered by priority, then ID. All P2 because none was stated; adjust as you like.

### CHG-001 · DICOM Viewer: series import is slow
- Kind: CHG
- Status: fixed (2b06362)
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › opening / importing a series
- Observed: Series import is slow.
- Expected: Noticeably faster import, by optimising the C# code or by a C# wrapper around Rust code.
- Repro: always (series size not given)
- Evidence:
- Acceptance: The test folder `Olympus2/TestImages` (2,324 files, 1.3 GB) fully loads in under 500 ms with every pixel decoded.
- Size: large
- Depends:
- Notes: DECIDED: every pixel decoded inside the 500 ms, no lazy loading; a C# wrapper around Rust code is allowed if C# cannot reach it. Found: all files are uncompressed (Explicit VR Little Endian). PLAN: batch B4 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`. MEASURED 2026-11-09 after 4db409e (Release build, files in the system cache, viewer import with every pixel decoded): 290 to 640 ms on repeat imports (typically about 400), 530 to 670 ms for the first import after the app starts (one-time compilation), was about 1,100 ms for scan and decode alone. First read from the SATA drive the folder is on: at least 2.4 s, set by the drive. Not yet reliably under 500 ms. MEASURED again after 01378e4 (own header reader added): 340 to 530 ms on repeat imports (typically about 390), 460 to 590 ms for the first import after the app starts. Opening the 2,324 files alone costs about 100 ms and is the operating system's cost, so parsing has nothing left to give. MEASURED after 2b06362 (warm-up when the viewer opens; Release, files in the system cache): first import after launch 280 to 350 ms (470 to 500 without the warm-up), repeat imports 220 to 320 ms with one of twelve runs at 600 ms. NOT covered: the first read from the SATA drive after a restart (at least 2.4 s, set by the drive; the NVMe drive would fix it), and Debug builds, which are slower.

### ADD-001 · DICOM Viewer: right-click context menu and mouse-button mapping
- Kind: ADD
- Status: fixed (ba6f993)
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › image pane
- Observed: No context menu to pick tools or manage measurements.
- Expected: Single right click opens a context menu to select tools and to interact with or delete open measurements. Middle mouse button drives window and level. Holding the right mouse button pans the image. Behaviour similar to most modern DICOM viewers.
- Repro: n/a
- Evidence:
- Acceptance: Middle-drag changes window/level, right-drag pans, a right click without dragging opens a menu with the ribbon tools, Reset View and, on a measurement, Delete Measurement.
- Size: medium
- Depends:
- Notes: DECIDED: right click opens the menu on release if the pointer barely moved; dragging past a small threshold pans instead. Found: today right-drag is window/level and middle-drag is pan, so both swap. ASK: which menu items and measurement actions besides the tool list and Delete? PLAN: batch B5 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### CHG-002 · Tables: flat tree grids become hierarchical (grouped)
- Kind: CHG
- Status: fixed (cc7fa54)
- Priority: P2
- Area: App structure
- Where: Equipment Manager (sites, units), follow-ups, test equipment, shielding designs, dosimetry, and the same lists in the Client Report Viewer
- Observed: Most tables are a flat tree grid.
- Expected: Hierarchical grids with group headers: Sites by State then Facility; Units by modality, with Room added as a displayed column; Follow-ups by site then severity; Test equipment by instrument type; Shielding like Sites and Units, with shielding designs grouped by document type (shielding design vs verification); Dosimetry by exam type. Also applies to the Client Report Viewer.
- Repro: n/a
- Evidence:
- Acceptance: Sites grouped by State then Facility and units by modality with a Room column (Equipment Manager, Client Report Viewer, Shielding); follow-ups by site then severity; dose reports by exam type; test equipment by instrument type; each shielding design with its verifications under it. Headers show counts and start expanded.
- Size: large
- Depends:
- Notes: DECIDED: groups start expanded, headers show counts, e.g. `MRI (6)`. Split into one entry per table when planning; the first piece is a shared grouped-grid control. ASK: can the user still sort within a group? Do the Sites and Units headers combine into one tree (State > Facility > Unit)? PLAN: batch B6 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### ADD-002 · Dashboard: cycling charts, including a unit-status pie chart
- Kind: ADD
- Status: fixed (8a82256)
- Priority: P2
- Area: App structure
- Where: Dashboard › the section currently showing equipment by modality
- Observed: Only the equipment by modality graph is shown.
- Expected: Left and right arrows switch between several charts and graphs in that spot, and the section title changes with the chart. At least one is a pie chart of units by status: done, due soon, overdue, in progress.
- Repro: n/a
- Evidence:
- Acceptance: The Dashboard's chart panel steps through five charts with arrows and its title follows: Equipment by Modality, Units by Work State, Tests Completed per Month, Overdue Units by Site, Open Follow-ups by Severity.
- Size: medium
- Depends: ADD-003
- Notes: DECIDED: extra charts are tests completed per month, overdue units by site, open follow-ups by severity, plus any the agent proposes from available data. PLAN: batch B7 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### ADD-003 · Units: "in progress" sub-statuses
- Kind: ADD
- Status: fixed (8a82256)
- Priority: P2
- Area: Due dates, visits and the schedule
- Where: Units (status shown on Dashboard and Equipment Manager)
- Observed: No in-progress status exists.
- Expected: In progress has sub-statuses such as scheduled, currently being tested, and report being finalized.
- Repro: n/a
- Evidence:
- Acceptance: Each unit has a derived work state: Being tested (draft session), Report being finalized (latest session complete, unsigned), Scheduled (open Test due calendar task), else Done, Due soon, Overdue or Not scheduled.
- Size: large
- Depends:
- Notes: DECIDED: derived from existing data, no manual setting (scheduled = calendar task exists, being tested = open test session, finalizing = session done but unsigned); agent confirms against the models and avoids a schema change. PLAN: batch B7 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`. BUILT: Report being finalized = the unit's latest test session is Complete and not signed. DECIDED (2026-11-12): no time limit on Report being finalized; an old unsigned session keeps the state, as a reminder to sign. DECIDED (2026-11-12): three more sub-statuses, tracked in ADD-010. Scheduled relies on the calendar task's name (calendar tasks have no unit column).

### CHG-003 · Version number: bump on every commit
- Kind: CHG
- Status: fixed (55155ad)
- Priority: P2
- Area: App structure
- Where: Settings page › About Olympus (version label)
- Observed: Shows 2.0.0 and never changes (set in `Olympus_2.csproj`; `SyncOptions.MinimumAppVersion` also says 2.0.0).
- Expected: Agents update the version with each commit using industry-standard semantic versioning patch increments.
- Repro: always
- Evidence:
- Acceptance: Settings › About Olympus shows the three-part version from `Olympus_2.csproj`; CLAUDE.md §0c tells every agent to raise the patch number once per branch or PR.
- Size: small
- Depends:
- Notes: DECIDED: bump the patch number once per PR/merge, not per commit. Needs a CLAUDE.md rule, and build settings changes need the board to merge (section 4.2). Version lives in `Olympus_2.csproj`; check it does not drop below `SyncOptions.MinimumAppVersion`. ASK: do minor and major bumps stay manual? PLAN: batch B1 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### ADD-004 · Test intervals: custom interval per modality
- Kind: ADD
- Status: fixed (c90de83)
- Priority: P2
- Area: Due dates, visits and the schedule
- Where: Admin page › test intervals
- Observed: Modality and per-unit intervals can be stored as any number of months, but both lists only offer the standard choices, so 14 months cannot be picked.
- Expected: A custom interval setting for modalities with odd exceptions, for example mammography at 14 months.
- Repro: n/a
- Evidence:
- Acceptance: Admin › Test Intervals and the unit editor each offer Custom… and accept 1 to 120 months; 14 months for mammography gives a due date 14 months after the last test.
- Size: small
- Depends:
- Notes: DECIDED: modality-level custom interval in months (mammography = 14) plus a per-unit override. Found: storage exists (`TestIntervals`, `Units.TestIntervalMonths`); only a Custom choice is missing, no schema change. PLAN: batch B3 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### CHG-004 · Test suite: full audit
- Kind: CHG
- Status: fixed (c6320bd)
- Priority: P2
- Area: Testing
- Where: `Tests/Olympus_2.Tests` (unit and integration tests)
- Observed: Tests not audited; some may be unimportant, inaccurate or obsolete.
- Expected: Every test is important, accurate and still applicable, with complete coverage and the shortest possible full-suite run time.
- Repro: n/a
- Evidence:
- Acceptance: Every test file audited; full suite green twice; run time and removed tests reported in `docs/test-audit-2026-11-09.md` (app tests 1 min 47 s to about 1 min, 2,164 to 2,220 tests).
- Size: large
- Depends:
- Notes: DECIDED: the agent may delete or merge tests on its own judgement and report the list afterwards. Record the baseline run time and slowest tests first, then audit by area in batches. PLAN: batch B2 in `docs/superpowers/plans/2026-11-09-backlog-batches.md`.

### CHG-005 · Test suite: audit follow-ups
- Kind: CHG
- Status: open
- Priority: P3
- Area: Testing
- Where: `Tests/Olympus_2.Tests` (Calculation, ViewModels, Services)
- Observed: The 2026-11-09 audit left items it could not finish; see "Not done" in `docs/test-audit-2026-11-09.md`.
- Expected: NCRP 147 table values checked against the published tables; the untested calculation paths covered; the "does nothing" guard tests and the remaining empty `catch` blocks fixed.
- Repro: n/a
- Evidence: `docs/test-audit-2026-11-09.md`
- Acceptance:
- Size: medium
- Depends: CHG-004
- Notes: DECIDED (2026-11-12): `round()` rounds half to even everywhere; change the formula editor to match the suite engine and document it in `docs/formula-language.md`. DECIDED (2026-11-12): NCRP 147 Tables A.1, 4.5 and 4.7 are not available yet; the table check stays blocked, and an agent must not fill the values from memory. The other "Not done" items can go ahead without the tables. DONE (2026-11-12, version 2.1.3): `round()` half to even; the four untested calculation paths (no-kVp constants fit, CT 140 kVp fallback, nuclear medicine "no practical thickness", combined-source preshielding); the "does nothing" guard tests in QC, Resource, Dosimetry and Shielding (with `DialogProbe` and a positive control each); the empty catches in `ResourcePageTests`. DONE (2026-11-12): the audit's smaller items: corrupt assets-ZIP restore, `RunDeferred` catch branch, `ShowDistances` rendering, the five Not-performed propagation tests as one theory, resets in `finally` (backup, photo, asset backup tests), 7 `[AvaloniaFact]` → `[Fact]` (the `ColourLutTests` need Avalonia). LEFT: the NCRP 147 table check (blocked until the user supplies Tables A.1, 4.5 and 4.7).

### BUG-001 · Tests: a demonstration image series is sometimes not saved
- Kind: BUG
- Status: fixed (bb940add)
- Priority: P2
- Area: DICOM and images
- Where: `DemoImagesTests.Demo_add_creates_anonymised_series_and_baselines_and_remove_deletes_them`; `DemoDataService.SaveSeries`
- Observed: Once in about 18 full test runs on 2026-11-09 the test found 2 saved series for a unit and scan setting where 3 were expected. It passes when run alone and in the 5 full runs that followed.
- Expected: Every demonstration image series is saved on every run.
- Repro: intermittent; full suite only so far
- Evidence: `DemoDataService.SaveSeries` logs "was not saved" and carries on, so the reason was lost. The test now prints those log lines when it fails.
- Acceptance: The cause is known and fixed, or shown to be outside the app; 30 full runs without the failure.
- Size: small
- Depends:
- Notes: First seen after the import work (CHG-001: headers read on all cores, own header and pixel readers), which touches the scan this save uses, so that is the first suspect; a file-sharing clash with a just-written file is the leading guess, unconfirmed. Next step: wait for the test's own message, or loop the full suite until it fails. UPDATE after 20c83eb: not reproduced in 15 more full runs and 40 runs of the test alone. Confirmed by test that Windows refuses to rename a folder while a file in it is open (as a virus scanner opens new files), which is what `SeriesSaver` does straight after writing; the move is now retried for about a second. This is the likely cause, not a proven one: leave open until the failure has stayed away, or the test's message names something else. CAUSE FOUND (8a82256): the failure came back and the test printed the log: the temporary series folder had been deleted while in use. `DemoDataService.Add` ended by deleting the whole `%TEMP%/Olympus/DemoImages` folder, which every Olympus and every test run on the computer shares, so one run finishing removed what another was writing. It now removes that folder only when empty. The earlier folder-move retry was not the cause; it stays as a hardening. CHECKED 2026-12-08 (2.51.3): the fix is on master in bb940add (the squash merge of #56; 8a82256 was the branch commit). Since 739c0d24 each test process also gets its own temp folder, so test runs no longer share `ImageTempRoot` at all. 30 runs of `DemoImagesTests` (3 test processes at a time) and 5 full runs of `tools/Run-Tests.ps1` (11,483 passed each): no failure. Acceptance asks for 30 full runs; 5 done so far. Ready for the user to mark verified.

### ADD-005 · DICOM Viewer: colour lookup tables (LUTs)
- Kind: ADD
- Status: fixed (4a7cc67)
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › image pane (how a frame's values become colours)
- Observed: Frames are shown in grey only (with invert).
- Expected: Colour LUTs in the DICOM Viewer, for example a PET heat view.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends:
- Notes: DECIDED 2026-11-10: LUTs are hot iron / heat, PET rainbow, inverted grey and a wider standard set (the DICOM standard colour palettes such as cool, jet, bone). The LUT is chosen per pane. It also applies to the PNG export, report images (the LUT a key image was marked with), series thumbnails, and a colour bar is drawn on the pane. Found: `ImageRenderer.ToBgra` maps window/level to grey (with `InvertDisplay`); a LUT slots in there, shared by the canvas, thumbnails and the PNG export. ASK: where the control goes (ribbon Window group and the context menu are the obvious places).

### ADD-006 · Test suites: a designable input page (spreadsheet-like) for combined data sets
- Kind: ADD
- Status: fixed (2ba6280)
- Priority: P2
- Area: Testing
- Where: Test Suites page › suite editor (defining a suite test's inputs), and the testing dialog (entering readings)
- Observed: A suite test's inputs are single readings; a data collection that yields several measurements at once cannot be laid out or entered as one set.
- Expected: A designable input page, like a spreadsheet, for more complex combined data sets and data input (e.g. each data collection for X-ray at a given technique gives at least 7 different measurements).
- Repro: n/a
- Evidence: Build branch `claude/input-pages-build-takeover-11b18a`. Commits: P1 3b80468, P2 1b563e5, P3 5e0e027, P4 932799c, P5 460f905, P5b 2ba6280. Docs commit: added by the lead. App version 2.0.26; MinimumAppVersion 2.0.25.
- Acceptance:
  - P1 Format and layers: tests cover schema 4 and the guard; Duplicate, Save To Library and Remove show the page messages.
  - P2 Formulas: tests cover `data`, `row` and `applies`; no visible change in the app.
  - P3 Entry: an input page opens in a session; typing, paste, rows and live calculation work (Rider check).
  - P4 Meter-file import: Import Meter File… fills a table with a preview and one undo.
  - P5 Designer: the Input Pages card is on; pages can be designed and appear in reports (Rider check).
  - P6 Docs: glossary, architecture, CODEBASE and user guide are updated; no app check.
- Size: large
- Depends:
- Notes: DECIDED 2026-11-10: both shapes are wanted: tables (one row per technique or exposure, columns are the measurements) and free-form cells around them. A page can belong to one suite test or be shared by several tests that read their inputs from it. Entry features wanted: paste from Excel, rows added while testing, calculated columns, row statistics (mean, SD, CV) usable in formulas. Needs a design spec before a plan (new concept; touches suite definitions, formula variables, the testing dialog and reports). The suite designer code is on `master` (`ViewModels/Designer/`, `Views/Designer/`). Design it together with CHG-006. Overlap with the Stage B, C and D specs to be checked when the spec is written.

### LAY-002 · Test Suites page: the formula editor is too small
- Kind: LAY
- Status: fixed (f2ba8f4)
- Priority: P2
- Area: Testing
- Where: Test Suites page › suite editor › test editor (the formula editor boxes: Condition, Formula, limits)
- Observed: The formula editor covers too little of the screen, which makes it hard to use.
- Expected: The formula editor stretches to cover more of the screen.
- Repro: always
- Evidence:
- Acceptance:
- Size: small
- Depends:
- Notes: DECIDED 2026-11-10: all four formula boxes (Condition, Formula, Minimum, Maximum) get an expand button that opens that formula in a large dialog over the page (formula, preview and guide side by side); the boxes themselves stay compact. Work on this first of the four new entries. Found on `master`: `Controls/FormulaEditor` is used four times in `Views/Designer/TestEditorPane.axaml`.

### CHG-006 · Test Suites page: restyle and make it easier to use
- Kind: CHG
- Status: fixed (7d70041)
- Priority: P2
- Area: Testing
- Where: Test Suites page (suite list, suite editor and its panes: outline, test editor, library, scope, live preview; Releases tab)
- Observed: The test suite designer page is ugly and hard to use.
- Expected: A serious revamp of both its styling and its usability.
- Repro: always
- Evidence:
- Acceptance:
- Size: large
- Depends: LAY-002
- Notes: DECIDED 2026-11-10: mock-ups first (two or three layouts to choose from), then implement the chosen one. User feedback, verbatim in substance: everything is clumped together with very little contrast; having everything on one page makes it hard to focus; split it into separate flows or views so that only ONE task is in focus at a time. Every part is hard to use (finding and opening a suite, editing a test, the outline and moving tests, preview, publishing and releases). Looks: cramped, does not match the rest of the app, unclear what is what, too many panes at once. Brief for the redesign: review it as a senior graphic designer would review a junior deliverable, and use that critique for a new layout and flow. Glossary name: Test Suites page (the designer is its suite editor). Code on `master`: `Views/Designer/` (about 15 panes), `ViewModels/Designer/`. ADD-006 changes the same page: design the two together.
  Redesigned 2026-11-12 (version 2.0.28, branch claude/test-suite-ui-issues-317bf2): approved mock-ups, type scale +25 % (D79), page ribbons and tabs (D80), Problems screen, Edit Test two-level tabs, Tests and Outline tabs, Make/Model from Resources, Report Templates ribbon, Preview tab and multi-page canvas; checked in the running app.
  Rebuilt as screens (version 2.0.20): suite list, suite home of cards, Tests and Outline with collapsible and renamable groups, Edit Test with Definition and Walkthrough tabs and previous/next, Preview and Try, Scope, Publish screen with problems, and a leave check (Save / Discard / Stay); library tests open on Edit Test. The board still has to look at each screen in the running app. Not archived yet.

### CHG-007 · Suite home: version, save time and card counts missing
- Kind: CHG
- Status: fixed (af0fca1)
- Priority: P2
- Area: Testing
- Where: Test Suites page › suite home (header and cards, including the Publish card)
- Observed: The suite home header does not show "Version N draft, saved HH:mm", the cards show no counts, and the Publish card has no Review label.
- Expected: The header shows the version, draft state and save time; each card shows its count; the Publish card shows a Review label when review is needed.
- Repro: always
- Evidence:
- Acceptance:
- Size: medium
- Depends: CHG-006
- Notes: Gap left by the CHG-006 rebuild. `SuiteHomeViewModel` exposes no version, save time or counts yet. Superseded (2026-12-05): the suite home was removed in the Test Suites redesign (D241, 2.25.0); the suite toolbar's draft chip shows the draft number, its source and the save time.

### ADD-007 · Test Suites page: New Suite button on the suite list
- Kind: ADD
- Status: fixed (af0fca1)
- Priority: P2
- Area: Testing
- Where: Test Suites page › suite list
- Observed: The suite list has no New Suite button.
- Expected: A New Suite button on the suite list to create a suite from the page.
- Repro: always
- Evidence:
- Acceptance:
- Size: medium
- Depends: CHG-006
- Notes: No view-model command exists for creating a suite yet, so the command has to be added first.

### ADD-008 · Test Suites page: input editing in Edit Test
- Kind: ADD
- Status: fixed (e6135a8)
- Priority: P2
- Area: Testing
- Where: Test Suites page › Edit Test › Input section
- Observed: Add Input, Remove Input and the editable list are not available; the Input section is a read-only summary.
- Expected: Inputs can be added, removed and edited in Edit Test.
- Repro: always
- Evidence:
- Acceptance: Edit Test › Input has Add Input (Ctrl+I) and a Remove Input button per row; every column is a text box; Add Input takes the first free id; an input the formula reads cannot be removed (message under the grid). Tests: `TestEditorInputTests`.
- Size: medium
- Depends: ADD-006
- Notes: Phase P6 is done: input pages are built (see ADD-006). Found (2026-11-12): `TestEditorViewModel` already has `AddInput`, `RemoveInput` and `SelectedInput` (Ctrl+I adds an input); only `Views/Designer/TestInputPanel.axaml` is read-only, so the work is mostly in the view.

### ADD-010 · Units: more "in progress" sub-statuses
- Kind: ADD
- Status: fixed (d420ae8)
- Priority: P2
- Area: Due dates, visits and the schedule
- Where: Units (work state on Dashboard and Equipment Manager); test reports; a new service log
- Observed: The work state has Scheduled, Being tested and Report being finalized only (ADD-003).
- Expected: Three more sub-statuses: Awaiting retest, Awaiting service and Report sent.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends: ADD-003
- Notes: DECIDED (2026-11-12): Awaiting retest is derived (latest signed session failed and no session has `RetestOfSessionId` pointing to it; no schema change). Awaiting service comes from a new service log (service visits with opened date, closed date and vendor); an open entry sets the state. Report sent comes from two dates on a signed report, set by Mark Sent and Mark Acknowledged; sent and not acknowledged sets the state. Schema change: plan it against `architecture.md` §5.3 and get the user's go-ahead (AGENTS.md §1.2). DECIDED (2026-11-12): Being tested > Report being finalized > Awaiting retest > Scheduled > the due state. DONE (2026-11-12, version 2.1.5): Awaiting retest (`WorkState.AwaitingRetest`, Dashboard chart "Units by Work State"). DECIDED (2026-11-12, agent, with the user's standing go-ahead for the schema change): new tables `ServiceCalls` (Service Log unit tab) and `ReportDeliveries` (Mark Sent / Mark Acknowledged on the Testing tab), not columns on the locked `TestSessions`; precedence Being tested > Report being finalized > Awaiting service > Awaiting retest > Scheduled > Report sent > due state (architecture D83). DONE (2026-11-12, version 2.2.0): Awaiting service and Report sent.

### ADD-009 · Test Suites page: outline group drag and group rename by keyboard
- Kind: ADD
- Status: fixed (716455c)
- Priority: P3
- Area: Testing
- Where: Test Suites page › Tests and Outline (outline)
- Observed: Dragging a whole group header is not supported (tests drag within and between groups only). Enter on an outline row does not start a group rename; F2 does.
- Expected: A group header can be dragged to move the whole group; Enter on a group row starts its rename, as F2 does.
- Repro: always
- Evidence:
- Acceptance: Dragging a group header moves the group with its tests in order (`OutlineViewModel.MoveGroup`); Enter or F2 on a header row renames that group. Tests: `OutlineGroupTests`.
- Size: small
- Depends: CHG-006
- Notes:

### CHG-008 · Test Suites page: check Walkthrough units and live preview placement
- Kind: CHG
- Status: fixed (6765cbd)
- Priority: P3
- Area: Testing
- Where: Test Suites page › Edit Test › Walkthrough tab (units, Fit To Tablet Width); Test Suites page › Preview and Try
- Observed: The Walkthrough preview units and Fit To Tablet Width, and the live preview, now sit on the Walkthrough tab and the Preview and Try screen.
- Expected: The board checks these controls and their placement in the running app and reports anything to change.
- Repro: always
- Evidence:
- Acceptance:
- Size: small
- Depends: CHG-006
- Notes: Not yet looked at in the running app.

### CHG-009 · Glossary: SuiteListRow and GuideSection have no rows
- Kind: CHG
- Status: fixed (716455c)
- Priority: P3
- Area: Glossary
- Where: glossary.md (Testing section; Overloaded words if needed)
- Observed: The code names `SuiteListRow` and `GuideSection` have no glossary rows.
- Expected: Each name has a glossary row (definition, on-screen label, code name) so new code uses the canonical term.
- Repro: always
- Evidence:
- Acceptance: glossary.md has "Suite list row" (`SuiteListRow`) and "Formula guide section" (`GuideSection`).
- Size: small
- Depends:
- Notes: Found during the CHG-006 rebuild.

### CHG-010 · Simulation: finish the 2.6.1 build
- Kind: CHG
- Status: fixed (82ada10)
- Priority: P2
- Area: Simulation
- Where: Simulation page (2.6.0 is on master; 2.6.1 is the follow-up release)
- Observed: 2.6.0 was shipped fast ("just make it work, improve later"); the deferred follow-ups are not done.
- Expected: Finish the current 2.6.1 build for the simulation.
- Repro: n/a
- Evidence: project doc `claude/olympus-2.6.1-followups.md` (GPU robustness, multi-slab parity tests, Realistic ACR study on GPU, Release-only timing guard, THIRD-PARTY-NOTICES for Dawn, CPU scatter running views concurrently, three flaky tests)
- Acceptance: Every item of the follow-ups list is done and tested on the RTX 5080 (GPU tier) and in the default suite; full build with warnings as errors and the full suite green twice.
- Size: large
- Depends:
- Notes: DECIDED (2026-11-17): 2.6.1 is the follow-ups list ("get started on chg-010"). DONE on branch `claude/simulation-2.6.1` (version 2.6.1, architecture D113–D114): first-run crash sentinel per GPU operator (own file, ignored while this process runs it); jobs too big for the GPU run on the CPU and leave it on; CPU only closes the GPU and frees its memory; 30 s shader-compile timeout; OS-SART waits per subset with time-sized slabs; transport block crossing at voxel sizes f32 cannot represent (2,841 dropped photons at 2.2 mm and 5,392 at 1.7 mm before, 0 after; GPU/CPU scatter 1.003); Settings › Compute and the set-up estimate follow the GPU's state; CPU scatter runs views in parallel (bit-identical); tests for multi-slab projector, backprojector and OS-SART, the projector through `RayCastScene.Of`, the Realistic ACR study with GPU transport against the Phase 5 targets, a Release-only timing guard; THIRD-PARTY-NOTICES for Dawn chromium/6544, Abseil, SPIRV-Tools, SPIRV-Headers and Vulkan-Headers; the three flaky tests fixed at their cause. LEFT for the user: Mac (Metal) parity and the published osx-arm64 `.app` running a GPU study.

### ADD-011 · Simulation: X-ray, MRI and ultrasound
- Kind: ADD
- Status: open
- Priority: P2
- Area: Simulation
- Where: Simulation page (Simulated Units, Studies)
- Observed: Only CT can be simulated.
- Expected: Include X-ray, MRI and ultrasound in the simulation tab.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends: CHG-010
- Notes: The approved plan (`claude/phantom-simulation-plan.md`) already names X-ray, Fluoro, CT, MRI, PET, SPECT and Ultrasound; CT was built first as the vertical slice. Each new modality needs its own plan and approval before it is built. ASK: does X-ray mean radiography only, or fluoroscopy too? ASK: which of the three goes first?

### ADD-012 · Simulation: isometric 3D view of the phantom in the bore, table in and out, alignment views
- Kind: ADD
- Status: open
- Priority: P3
- Area: Simulation
- Where: Simulation page › study setup (before Acquire / reconstruction)
- Observed: Setup shows the phantom position only in the 2D Gantry schematic (Instrument console).
- Expected: An isometric 3D model showing where the phantom is relative to the bore, and simulating moving it in and out of the bore while setting up for the reconstruction. Plus zoomable sagittal, coronal and axial views (axial looking down the bore, from wherever you would stand) showing where the simulated alignment laser falls, to fine-tune the phantom position in the bore. User called it a nice-to-have add-on to ADD-011.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends: ADD-011
- Notes: DECIDED (2026-11-16): isometric 3D view ("asymmetric" was a dictation slip); zoomable sagittal, coronal and axial alignment views with the laser added. Earlier decision: every arrangement exposes every feature, so this goes in all four. ASK: for X-ray (no bore), show the table and tube instead?

### CHG-011 · Resources: update the data, revise reference models, add units
- Kind: CHG
- Status: open
- Priority: P2
- Area: Resources and reference data
- Where: Resources page (Reference Models, resource tabs)
- Observed: The Resources tab does not hold the data we have now.
- Expected: Update the resources tab with the data we have now. Make a few changes to the reference models in terms of what data we need and what we're going to be tracking, and start adding units: some we should have in a folder, some will be added separately.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: DECIDED (2026-11-16): reference models (make and model) first, then site units once those are set up; mostly entered by hand or looked up on the internet, with some from a folder. ASK: which folder holds the ones that exist? ASK: which reference fields to add or drop per modality group (a working session with the user).

### ADD-013 · Test Suites: build the base test suites (rad room, then CT, then the rest)
- Kind: ADD
- Status: open
- Priority: P2
- Area: Testing
- Where: Test Suites page (one test suite per unit modality)
- Observed: The base tests are not set up.
- Expected: Set up all of our base tests in the test suite. Start with the rad room (X-Ray (Room)), then CT second ("pretty easy"), then the rest, completely set up so we can start testing out the utility of the app.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends: CHG-012, CHG-013
- Notes: ASK: where do the tests, limits and formulas come from (the company's current procedures or spreadsheets)? No limits filled from memory.

### CHG-012 · Testing: data input on one sheet, each test on its own tab
- Kind: CHG
- Status: open
- Priority: P2
- Area: Testing
- Where: both: the testing dialog in a test session and Test Suites page › Edit Test
- Observed: The test editor "doesn't track quite the way I want it to. Not bad, but we need to make a few additions."
- Expected: An even bigger separation between the tests and the data input, more like an Excel sheet: all data inputs on one page (first tab), with a quick summary on the right-hand side of that page showing how things are going. The second, third and later tabs are the tests themselves with all the details, formulas and limits, with the summary at the very end, much as it is now.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends: ADD-006
- Notes: Builds on input pages (ADD-006). ASK: which "few additions" to the test editor? Mockups before building.

### CHG-013 · Test Suites: make the manufacturer overrides clearer
- Kind: CHG
- Status: open
- Priority: P2
- Area: Testing
- Where: Test Suites page › suite editor (override layers per make, or make + model)
- Observed: The manufacturer overrides are a little bit confusing as they currently stand.
- Expected: Revamp the manufacturer overrides.
- Repro: always
- Evidence:
- Acceptance:
- Size: medium
- Depends:
- Notes: ASK: what confuses most (finding them, seeing what differs from the base test, creating one)? Mockups before building.

### CHG-014 · Report Templates: default reports match what the company sends
- Kind: CHG
- Status: open
- Priority: P2
- Area: Testing
- Where: Report Templates page (default test report templates)
- Observed: The report template designer works well, but the default reports are not what we want to send out, at least for our current company.
- Expected: Default reports updated to what the company sends out.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends: ADD-013
- Notes: Blocked until the user sends a sample of a current company report (PDF); they will, later; lower on their list.

### ADD-014 · Client applications: client dashboard
- Kind: ADD
- Status: open
- Priority: P2
- Area: App structure
- Where: Sidebar › Client applications (next to Client Report Viewer)
- Observed: Clients have only the Client Report Viewer.
- Expected: A client dashboard similar to the physicist or admin Dashboard: what's overdue, what's due, and when we're planning to go there. Clients see only their units and things that involve their units, plus some graphs or data, "just something that they can actually look at".
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: ASK: desktop app only, or also the planned client web portal (`claude/multi-user-sync-plan.md`)? Planned visits would come from calendar tasks, which today match units by name; check what a client may see before showing them.

### ADD-015 · DICOM Viewer: automatic ACR analysis of real CT and MR series
- Kind: ADD
- Status: open
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer, probably attached to one of the CT tests (test session)
- Observed: ACR values are extracted automatically only for simulated series (Simulation page, Ground truth / ACR-style metrics).
- Expected: An automated ACR test function that goes through a real CT or MRI ACR series and extracts all the relevant data, like the ACR comparison on the Simulation page: a feature detector, automatic ROIs, and the numbers and values filled in.
- Repro: n/a
- Evidence: Real ACR phantom scans: ZZMEDPHYS "ACR" series in `Olympus2_DataResources`.
- Acceptance:
- Size: large
- Depends: ADD-013
- Notes: Earlier DICOM Viewer decision: the analysis fills readings for the physicist to review and accept; covers ACR 464 CT, water phantoms, ACR MRI large and medium; Admin validation against real images. Reuse the Simulation criteria tables (`acr-ct-2017`) and ACR-style metrics. ASK: CT first, then MR?

### ADD-016 · Simulation: scan range by start and end, or first slice and direction
- Kind: ADD
- Status: open
- Priority: P2
- Area: Simulation
- Where: Simulation page › study Set-up (scan range: slice thickness, slice count, centre of the range)
- Observed: The scan range is set only as slice thickness, number of slices and the centre of the range (e.g. 5 mm slices, 10 of them, centred here).
- Expected: Also set a start and an end location, which sets the number of slices needed automatically; or set the first slice and the direction.
- Repro: always
- Evidence:
- Acceptance:
- Size: medium
- Depends:
- Notes: ASK: when start to end is not a whole number of slices, round the count up (cover the whole range) or down? Pairs well with ADD-012's alignment views.

### ADD-017 · Sim Physics: simulated machine faults and the image artifacts they cause
- Kind: ADD
- Status: open
- Priority: P3 polish
- Area: Simulation
- Where: sidebar › EDUCATION AND TRAINING › Sim Physics (placeholder page added on branch claude/sim-rad-dx-mr)
- Observed: Sim Rad images a correctly working machine only; there is no way to show what a fault does to the images.
- Expected: A Sim Physics page that simulates image artifacts and ties each to the machine issue that causes it (for example a
  failing detector region, a grid misalignment, a miscalibrated tube or a gain-map error), to train physicists to recognise them.
  User's note (2026-12-02): not simulating machine issues yet; add this as a reminder, with a blank page in the sidebar.
- Repro: always
- Evidence: user request in chat, 2026-12-02 (Sim Rad DX/MR session)
- Acceptance: ASK: which modalities and faults first, and how a trainee works through a case.
- Size: large
- Depends: Sim Rad DX/MR engines (branch claude/sim-rad-dx-mr)

### CHG-015 · Simulation: GPU photon transport is slow on anatomy grids
- Kind: CHG
- Status: fixed (a822af7)
- Priority: P2 important
- Area: Simulation
- Where: `Olympus.Simulation.Gpu/Shaders/transport.wgsl`, `TransportGpu` (branch claude/sim-rad-dx-mr)
- Observed: the shader now takes up to 64 materials and matches the CPU statistically on a 40-material anatomy chest grid
  (`TransportGpuTests.Gpu_scatter_map_matches_the_CPU_statistically`, case anatomy-chest), but runs it several times slower
  than the 16-thread CPU (RTX 5080, 2026-12-03: about 0.05 M histories/s against 0.4 M/s; ACR runs about 10 M/s on the GPU). The
  slowdown is not the material lookups alone. `TransportGpu` therefore sends grids of more than 16 materials to the CPU
  (`GpuPreferredMaterials`). Also: the device's 128 MiB storage-binding limit refuses a 2 mm grid of a whole chest crop (202 MiB).
- Expected: anatomy CT and DX scatter on the GPU at least as fast as the CPU; a grid larger than 128 MiB uses a raised device
  limit or is split.
- Repro: always (explicit GPU tests on the RTX 5080).
- Evidence: %TEMP%/olympus-gpu-report.txt lines of 2026-12-03 00:37–00:43.
- Acceptance: profile (occupancy, divergence over long photon paths, block-majorant loop over ~40 materials); GPU ≥ CPU speed on the
  anatomy-chest parity case with parity kept; then raise `GpuPreferredMaterials`.
- Size: medium
- Depends: none
- Notes: fixed on claude/sim-rad-gpu-perf (D177, 2.21.6). Cause: one workgroup takes ~40 ms on the chest, so the proportional submit sizing shrank every submit to one batch and left the GPU nearly idle (not the material lookups or memory). Now 1.1–1.5 M histories/s against 0.57–0.60 M/s on the CPU, parity kept; the device requests the adapter's buffer sizes (2048 MiB binding), so the whole 2 mm chest runs on the GPU; grids up to 64 materials go to the GPU.

### ADD-018 · DICOM Viewer: multiplanar reformat (MPR), including oblique planes
- Kind: ADD
- Status: fixed (2.33.0, D251: Layout › MPR — axial, coronal, sagittal with a linked crosshair, oblique and double-oblique handles, slab average/MIP/MinIP, and a coronal MIP)
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › an open CT series
- Observed: The viewer shows only the slices stored in a series, in their own orientation; it cannot show a series in another plane. Oblique slices that a file already holds are read and labelled.
- Expected: The viewer needs MPR (user 2026-12-05: "Make a note that the viewer needs mpr"): from a stack of axial slices, show coronal, sagittal and oblique planes, scroll through them and tilt the plane live, as reading stations do.
- Repro: always
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: Sim Rad will also write its own coronal, sagittal and oblique reformat series from thin axial CT (full-phantom handoff plan 8c), so its studies have reformats before the viewer can make them. ASK: acceptance (planes, thickness/slab modes, crosshair linking) not stated yet.

## Parked / won't do

One line each with the reason, e.g. `- ADD-004 · Dark-mode logo: parked until OLY-31 lands`.
