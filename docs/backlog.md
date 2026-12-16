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
6. **Archive:** when an entry is fixed and merged to master (or `verified`, or `wontfix`),
   move the whole entry to `docs/backlog-archive.md` (newest first) in the same commit as
   the merge. The user decided this on 2026-12-08: finished entries are archived without asking.
   `tools/Check-Backlog.ps1` lists fixed entries still here and open entries that master
   commits name after the entry last changed; `tools/Run-Tests.ps1` prints its findings.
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
- Notes: The approved plan (`claude/phantom-simulation-plan.md`) already names X-ray, Fluoro, CT, MRI, PET, SPECT and Ultrasound; CT was built first as the vertical slice. Each new modality needs its own plan and approval before it is built. ASK: does X-ray mean radiography only, or fluoroscopy too? ASK: which of the three goes first? PROGRESS (2026-12-08): Sim Rad has DX (radiography) and MR on master (plan and handoff in `docs/sim-rad/`, e.g. D275 in 2.38.1); ultrasound and fluoroscopy are not built yet.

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

### ADD-015 · DICOM Viewer: automatic ACR analysis of real CT and MR series
- Kind: ADD
- Status: in-progress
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
  DECIDED 2026-12-08 (user): remaining work in order: fill CT (ACR) readings from the analysis (Phase 1, D295, 2.52.0: Data › Fill readings from phantom analysis…, QA tab › Fill test readings…, module-3 bead distance), then fill MRI readings (+ SNR; Phase 2, 2.52.1: geometry, slice thickness, slice position and the head coil SNR/ghosting/uniformity inputs, T1 or T2 rows by echo time), then a water phantom analyzer for daily QC records (Phase 3, D301, 2.54.0: QC page › Fill from water scan…, QA tab phantom choice), then the ACR MRI medium phantom (Phase 4, D302, 2.55.0: built from the 2022 guidance, the IA Palmer scans turned out to be the large phantom; real scans in the IA Palmer / IA Anchorage folders), then admin validation (Phase 5, D303, 2.56.0: Admin › Data › Check Phantom Analysis… runs the analyzers over every signed test's series and saves a CSV of typed against analysed readings). All five phases done; status stays in-progress until the user reviews.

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
- Notes: ASK: when start to end is not a whole number of slices, round the count up (cover the whole range) or down? Pairs well with ADD-012's alignment views. PROGRESS (2026-12-08): the Sim Rad scanner console now sets the scan range by dragging it on a topogram (D260, 2.36.0) and the protocol topogram takes a start and length (D279, 2.42.0); the old Simulation page set-up is unchanged. ASK: is the scanner console enough, or should the Simulation page get start and end too?

### ADD-019 · QoL rounds two and three (85 items)
- Kind: ADD
- Status: in-progress
- Priority: P2
- Area: whole app
- Where: many pages; one row per item in [ideas-build/qol/items.md](ideas-build/qol/items.md)
- Expected: The 85 quality-of-life ideas Zack picked on 2026-12-15 ("Build these Olympus QoL ideas")
- Evidence: mock-ups https://claude.ai/artifact/HdGBPCVnaT81sFtN5K7kLd
- Acceptance: every row in items.md is merged, or is listed there as skipped with the reason
- Size: large
- Notes: workers follow ideas-build/qol/BRIEF.md. Archive this entry when all groups are merged.

### ADD-020 · Browser client: the client pages as a real app (6 batches)
- Kind: ADD
- Status: in-progress
- Priority: P2
- Area: Accounts and access
- Where: `Olympus.Browser`, served at `/app/` by the sync service
- Expected: The browser client becomes a real app (Zack, 2026-12-15: "go" to batch 1)
- Evidence: D341, D342, D363
- Acceptance: all six batches are merged and the server runs them
- Size: large
- Notes: Batch 1 done (D363): own project, navigation, in-memory session with idle sign-out, loading, empty and problem states, phone layout.
  After Zack's first use (2026-12-16, D-NEW): the desktop app's look from the shared library `Olympus.Look`; HTML sign-in form; no zoom on phones.
  Batch 2: planned visits and follow-ups on the dashboard, real unit pages. Batch 3: reports, through the desktop uploading the sent PDF.
  Batch 4: client actions (start a conversation, answer a visit or follow-up, requests). Batch 5: Daily QC. Batch 6: hardening (screen readers,
  password managers and dictation, which the canvas does not pass on; first-load size; real phones; try the sign-out again when the
  service could not be reached). Batches 2 to 6 wait for Zack's go.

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

## Parked / won't do

One line each with the reason, e.g. `- ADD-004 · Dark-mode logo: parked until OLY-31 lands`.
