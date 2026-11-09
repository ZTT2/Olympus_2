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
- Status: open
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › opening / importing a series
- Observed: Series import is slow.
- Expected: Noticeably faster import, by optimising the C# code or by a C# wrapper around Rust code.
- Repro: always (series size not given)
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: ASK: how slow (series size, seconds) and what target would feel fast enough? Agent suggestion: profile first, then try C# fixes (parallel decode, streaming); a Rust wrapper adds a native build per platform, see CROSS_PLATFORM.md, so treat it as the last resort.

### ADD-001 · DICOM Viewer: right-click context menu and mouse-button mapping
- Kind: ADD
- Status: open
- Priority: P2
- Area: DICOM and images
- Where: DICOM Viewer › image pane
- Observed: No context menu to pick tools or manage measurements.
- Expected: Single right click opens a context menu to select tools and to interact with or delete open measurements. Middle mouse button drives window and level. Holding the right mouse button pans the image. Behaviour similar to most modern DICOM viewers.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends:
- Notes: ASK: what are the current mouse bindings (they would change)? Right click and right hold share a button: agent suggestion is menu on release if the pointer barely moved, pan if it dragged past a small threshold. ASK: which tools in the menu, and which measurement actions besides delete?

### CHG-002 · Tables: flat tree grids become hierarchical (grouped)
- Kind: CHG
- Status: open
- Priority: P2
- Area: App structure
- Where: Equipment Manager (sites, units), follow-ups, test equipment, shielding designs, dosimetry, and the same lists in the Client Report Viewer
- Observed: Most tables are a flat tree grid.
- Expected: Hierarchical grids with group headers: Sites by State then Facility; Units by modality, with Room added as a displayed column; Follow-ups by site then severity; Test equipment by instrument type; Shielding like Sites and Units, with shielding designs grouped by document type (shielding design vs verification); Dosimetry by exam type. Also applies to the Client Report Viewer.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: Split into one entry per table when planning; the first piece is a shared grouped-grid control. ASK: should groups start expanded or collapsed, show counts, and can the user still sort within a group? ASK: do the Sites and Units headers combine into one tree (State › Facility › Unit)?

### ADD-002 · Dashboard: cycling charts, including a unit-status pie chart
- Kind: ADD
- Status: open
- Priority: P2
- Area: App structure
- Where: Dashboard › the section currently showing equipment by modality
- Observed: Only the equipment by modality graph is shown.
- Expected: Left and right arrows switch between several charts and graphs in that spot, and the section title changes with the chart. At least one is a pie chart of units by status: done, due soon, overdue, in progress.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends: ADD-003
- Notes: ASK: which other charts do you want besides the pie chart (or should the agent propose some)?

### ADD-003 · Units: "in progress" sub-statuses
- Kind: ADD
- Status: open
- Priority: P2
- Area: Due dates, visits and the schedule
- Where: Units (status shown on Dashboard and Equipment Manager)
- Observed: No in-progress status exists.
- Expected: In progress has sub-statuses such as scheduled, currently being tested, and report being finalized.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: Likely a schema change (migration risk). ASK: is the status set manually, or derived from existing data (calendar task = scheduled, open test session = being tested, unsigned session = finalizing)? Derived is safer; agent to check what the glossary and model already offer. ASK: full list of sub-statuses, "such as" suggests more.

### CHG-003 · Version number: bump on every commit
- Kind: CHG
- Status: open
- Priority: P2
- Area: App structure
- Where: Settings page › About Olympus (version label)
- Observed: Shows 2.0.0 and never changes (set in `Olympus_2.csproj`; `SyncOptions.MinimumAppVersion` also says 2.0.0).
- Expected: Agents update the version with each commit using industry-standard semantic versioning patch increments.
- Repro: always
- Evidence:
- Acceptance:
- Size: small
- Depends:
- Notes: ASK: bump patch on every commit, or once per PR/merge? Parallel worktrees will conflict on the version line if it is per commit. ASK: do minor/major bumps stay manual? Needs a CLAUDE.md rule, and build settings changes need the board to merge (§4.2). Check that bumping does not drop below the sync service's MinimumAppVersion.

### ADD-004 · Test intervals: custom interval per modality
- Kind: ADD
- Status: open
- Priority: P2
- Area: Due dates, visits and the schedule
- Where: Admin page › test intervals
- Observed: Modalities cannot take an irregular interval.
- Expected: A custom interval setting for modalities with odd exceptions, for example mammography at 14 months.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: medium
- Depends:
- Notes: ASK: custom per modality (as written), or also per unit? ASK: how are intervals entered now (months only)? Possible schema change.

### CHG-004 · Test suite: full audit
- Kind: CHG
- Status: open
- Priority: P2
- Area: Testing
- Where: `Tests/Olympus_2.Tests` (unit and integration tests)
- Observed: Tests not audited; some may be unimportant, inaccurate or obsolete.
- Expected: Every test is important, accurate and still applicable, with complete coverage and the shortest possible full-suite run time.
- Repro: n/a
- Evidence:
- Acceptance:
- Size: large
- Depends:
- Notes: ASK: is deleting or merging tests allowed on the agent's judgement, or should it list proposed removals for approval first? Agent suggestion: record the baseline run time and slowest tests first, then audit by area in batches.

## Parked / won't do

One line each with the reason, e.g. `- ADD-004 · Dark-mode logo: parked until OLY-31 lands`.
