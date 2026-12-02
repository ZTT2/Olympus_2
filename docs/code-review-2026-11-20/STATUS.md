# Status: plan to address the code review of 20 November 2026

The running record for [plan.md](plan.md). Written **only by the lead, after a merge** (plan rule 7); branches never edit it, except the WP-00 branch that creates it.

- Go-ahead: 24 November 2026 (plan §3.1, N10): the core set, in plan order; the lead asks before Phase 2, 3, 3b and 5.
- States: not started / branch pushed `<branch>` / merged `<hash>` / closed: reason. A WP counts for another WP's "After" only when merged.

## Work packages

| WP | What | Core | State | P3 fold-ins |
|---|---|---|---|---|
| WP-00 | Clean gate, the plan and its status file in the repository | yes | merged `52cebe9` | - |
| WP-00t | Triage of the P3 findings | - | done: see "P3 triage" below (sweep 471, fold 23, needs owner 13, close 2) | - |
| WP-01a | Lead equivalent: review list, notes and Recalculate for saved designs | yes | merged `5c22708` | - |
| WP-01b | Lead equivalent: Custom preshielding | yes | merged `5c22708` | - |
| WP-01c | Verification: a lead specification on a non-lead barrier is converted to the check energy | yes | merged `5c22708` | - |
| WP-02 | A backup can never be written over the live database | yes | merged `a160ce2` | - |
| WP-14 | Tube-output field: correct the example value | yes | merged `fb5d813` | - |
| WP-36 | TestSessionEditorViewModel.cs: one type per file | yes | merged `03ac52f` | - |
| WP-03a | Audit every shielding design input and barrier value | yes | merged `46a1c31` | - |
| WP-03b | Audit amended shielding verifications | yes | merged `3cc2ee9` | - |
| WP-03c | Key images of a signed test | yes | merged `5c22708` | - |
| WP-03d | Audit completeness: cascades, restore, missing fields, accounts, dose reports | yes | merged `5c22708` | - |
| WP-03e | Approved designs are locked; a signed verification keeps its plan | yes | merged `5c22708` | - |
| WP-04 | Access and uniqueness rules checked in the managers | yes | merged `5c22708` | - |
| WP-05 | One transaction per user action | yes | merged `5c22708` | - |
| WP-06 | Editors work on a copy; site photos cannot overwrite each other | yes | merged `5c22708` | - |
| WP-07 | Typed numbers and stored numbers | - | merged `e58d32c` (batch 3) | - |
| WP-07b | Thickness text: no silent reading of ambiguous entries | yes | merged `5c22708` | - |
| WP-07m | Meter import keeps units | yes | merged `5c22708` | - |
| WP-08 | Failures that vanish: data files, key images, imports, underlay, Open | yes | merged `5c22708` | - |
| WP-08b | Phantom material overrides take effect (only if you choose it) | - | not built: Q8 default (neither) | - |
| WP-09a | Start from last follows the retest chain | yes | merged `5c22708` | - |
| WP-09b | One rule for a free test id | - | merged `cb3a09f` (batch 1) | - |
| WP-09c | Open Suite and Edit Draft reach the draft; notes boxes keep what is typed | - | merged `1f8f650` | - |
| WP-09d | Editing a test id keeps its own input page and nobody else's | - | merged `3314a06` | - |
| WP-09e | Column formula editor validates with the real context | - | merged `2ad3b5a` | - |
| WP-09f | Test Suites commands report their failures | - | merged `870b15e` (batch 3) | - |
| WP-09g | One owner for the suite and template file pickers | - | merged `96ffe6a` (batch 4) | - |
| WP-10a | Shell: deferred navigation keeps its wiring; pages are released | - | merged `5a27f18` (batch 1) | - |
| WP-10b | DICOM viewer: events from hosted dialogs, capture loss, save errors | - | merged `d67f1ca` (batch 2) | - |
| WP-10c | Simulation dialogs: newer-schema rows, delete order | - | merged `802c741` (batch 1) | - |
| WP-10d | List shortcuts leave keys to focused buttons and combo boxes | - | merged `653d331` (batch 1) | - |
| WP-10e | Guarded paste in input page entry | - | merged `b5843bb` (batch 2) | - |
| WP-10f | Floorplan: capture loss mid-draw | - | merged `e5405c2` (batch 2) | - |
| WP-11a | Simulation pipeline: iterative cache key, slice thickness, ADMIRE-style on empty slices | - | merged `cbdaef3` (batch 3) | - |
| WP-11b | Simulated series tags, long names, GPU probe, noise-free CNR | - | merged `c4ac236` (batch 3) | - |
| WP-11c | Simulation: cancel of Acquire Again, slice cap in Reconstruct, version check | - | merged `e27899b` (batch 4) | - |
| WP-12 | Sync service: sign-in back-off; the backup job survives a file error | - | merged `765ca77` (batch 2) | - |
| WP-13 | Database selector says what it does | - | merged `70206b3` (batch 3) | - |
| WP-15 | Client accounts see only Approved shielding designs | - | merged `5e4c691` (batch 3) | - |
| WP-16 | QC checks have working days | - | merged `1da8fdd` | - |
| WP-17 | Nine user-visible bugs promoted from the P3 list | - | merged `23bbe58` (batch 3) | - |
| WP-37 | Page ids are fixed: delete the unreachable rename | - | merged `ca7a779` (batch 3) | - |
| WP-20 | Baselines, test data that can show the cost, and the "not worth it" rule | - | merged `8fa96ea` | - |
| WP-21a | Formulas parsed once | - | closed: measured, not worth it (single edit 0.0 ms, page-cell edit 7-8 ms per keystroke) | - |
| WP-21b | Test entry reuses its graph and reads only what evaluation needs | - | closed: measured, not worth it (dialog open 6.6 ms; live preview refresh 24 ms, a one-shot command) | - |
| WP-21c | Bulk fills evaluate once | - | closed: measured, not worth it (170 ms after WP-21d) | - |
| WP-21d | View Suite builds its pages once; page-cell edits refresh one row | - | merged `518e677` | - |
| WP-21e | Resolving a unit's suite: one connection, each read once | - | closed: measured, not worth it (1.9 ms) | - |
| WP-22a | Test designer: one validation per edit, no repeated suite work | - | merged `c7581a2` | - |
| WP-22b | Test Suites page: selection cascade fires once; loads report errors | - | merged `7d95bf5` (batch 4) | - |
| WP-22c | Report Templates: properties pane reloads once per edit | - | merged `98dccdf` (batch 6) | - |
| WP-23 | Fewer queries: QC, Follow-ups, Studies | - | merged `160bcf8` | - |
| WP-24 | Photos decoded off the UI thread | - | merged `6ee1806` | - |
| WP-25 | Floorplan: redraw and resync only when something changed | - | closed: measured, not worth it (drag step 8.8 ms, property edit 0.4 ms; design open 74 ms is not a finding) | - |
| WP-26 | Simulation pages: parse snapshots once, quiet progress ticks | - | closed: measured, not worth it (Set-up edit 4.2 ms, progress tick 0.0 ms) | - |
| WP-27 | Simulation numerics without changing a single bit | - | closed: not measured over threshold (reconstruction stage not in the WP-20 lines; needs a WebGPU machine) | - |
| WP-30 | One guarded drag start | - | merged `30d1727` (batch 5) | - |
| WP-31 | One site-picker helper and one unit-count block | - | merged `a67a2dc` (batch 6) | - |
| WP-32 | Shared reference-field sections and templates | - | merged `b553872` (batch 7) | - |
| WP-33a | A status badge control | - | merged `4923f71` (batch 5) | - |
| WP-33b | One helper for "is a dialog open", Run and the file pickers | - | merged `7a7c63b` (batch 6) | - |
| WP-33c | Shared Set-up chrome for the simulation arrangements | - | merged `b6bc5e3` (batch 7) | - |
| WP-34a | One set of PropertyKind rules for the editor and the validator | - | merged `c47a8c8` (batch 5) | - |
| WP-34b | One QC status rule | - | built in batch 17 (owner chose Q18 (a), D136: `QcStanding.IsOutOfLimit`) | - |
| WP-34c | One mapping from the shielding design form to a design | - | merged `a5d0d68` (batch 7) | - |
| WP-34d | "Add test" in one place | - | merged `e37c853` (batch 6) | - |
| WP-35 | One photon-transport loop, same random-number stream (only if you choose it) | - | not built: Q15 default (a) | - |
| WP-60 | Helpers with no possible behaviour change | - | merged `dbdd360` (batch 8) | - |
| WP-61 | Test-only code moves out of the app | - | merged (batch 9, `e583696`) | - |
| WP-62 | Finish the move to the `Db` helpers | - | merged (batch 9, `e583696`) | - |
| WP-63 | One set of small text helpers | - | merged (batch 10, `e54bb66`) | - |
| WP-64 | Suite model and designer: shared pieces | - | merged (batch 9, `e583696`) | - |
| WP-65 | View-model bases and shared view pieces | - | merged (batch 11, `f78b3fa`) | - |
| WP-40 | Shared test support | yes | merged `e2ebe52` | - |
| WP-41 | Tests free of clock, platform and machine state | - | merged `739c0d2` (batch 8) | - |
| WP-42 | Tests that cannot fail or assert the wrong thing | - | merged `9036a36` | - |
| WP-50 | P3 sweep, by review slice, from the WP-00t triage table | - | merged: all 28 slices (batches 9 to 15) | - |

## P1 and P2 findings

Review findings (A.., T..) and the audit's (M..). Line numbers in the notes are from `0d8c37f`.

| Finding | Severity | Owner | State |
|---|---|---|---|
| A01-01 | P2 | WP-13 | fixed |
| A02-02 | P2 | - | closed: refuted by the review's verification |
| A02-04 | P2 | WP-30 | fixed |
| A02-11 | P2 | WP-10b | fixed |
| A02-17 | P2 | WP-10f | fixed |
| A02-26 | P2 | WP-25 | open |
| A02-32 | P2 | WP-10d | fixed |
| A04-11 | P2 | WP-23 | fixed |
| A04-12 | P2 | WP-34b | fixed (D136) |
| A04-17 | P2 | WP-03b | fixed in `3cc2ee9` |
| A04-23 | P2 | WP-03c | fixed in `5c22708` |
| A04-24 | P2 | - | closed: refuted by the review's verification |
| A05-01 | P2 | WP-04 | fixed in `5c22708` |
| A05-02 | P2 | WP-03a | fixed in `46a1c31` |
| A06-01 | P2 | WP-26 | open |
| A06-03 | P2 | WP-34a | fixed |
| A07-01 | P2 | WP-21a | open |
| A07-02 | P2 | WP-21a | open |
| A08-01 | P2 | WP-09b | fixed |
| A08-10 | P2 | WP-21e | open |
| A09-01 | P2 | WP-09a | fixed in `5c22708` |
| A09-02 | P2 | WP-12 | fixed |
| A09-03 | P2 | WP-12 | fixed |
| A14-01 | P2 | WP-02 | fixed in `a160ce2` |
| A14-12 | P2 | WP-08 | fixed in `5c22708` |
| A14-15 | P2 | WP-07m | fixed in `5c22708` |
| A14-17 | P2 | WP-08 | fixed in `5c22708` |
| A14-18 | P2 | WP-24 | fixed |
| A14-21 | P2 | WP-01a | fixed in `5c22708` |
| A14-22 | P2 | WP-08 | fixed in `5c22708` |
| A15-01 | P2 | - | closed: by design as a pass rule |
| A15-02 | P2 | WP-07b | fixed in `5c22708` |
| A15-13 | P2 | WP-08 | fixed in `5c22708` |
| A15-14 | P2 | WP-11b | fixed |
| A15-20 | P2 | WP-08 | fixed in `5c22708` |
| A16-09 | P2 | WP-08b | open |
| A16-10 | P2 | WP-11b | fixed |
| A17-01 | P2 | WP-10a | fixed |
| A17-19 | P2 | WP-31 | fixed |
| A17-23 | P2 | WP-23 | fixed |
| A18-01 | P2 | WP-10a | fixed |
| A18-08 | P2 | WP-21d | closed: measured, not worth it (7.8 ms per cell edit, rule 16) |
| A18-14 | P2 | WP-23 | fixed |
| A18-18 | P2 | WP-32 | fixed |
| A18-19 | P2 | WP-07 | fixed |
| A18-21 | P2 | WP-32 | closed: not built (labels only; revisit with a fourth list kind) |
| A18-22 | P2 | WP-10b | closed: not reproduced (test pins it) |
| A18-28 | P2 | WP-08 | fixed in `5c22708` |
| A18-29 | P2 | WP-34c | fixed |
| A18-31 | P2 | WP-25 | open |
| A19-01 | P2 | WP-05 | fixed in `5c22708` |
| A19-02 | P2 | WP-06 | fixed in `5c22708` |
| A19-03 | P2 | WP-06 | fixed in `5c22708` |
| A19-04 | P2 | WP-31 | fixed |
| A19-05 | P2 | WP-21d | fixed |
| A20-01 | P2 | WP-06 | fixed in `5c22708` |
| A20-02 | P2 | WP-04 | fixed in `5c22708` |
| A20-03 | P2 | WP-05 | fixed in `5c22708` |
| A20-04 | P2 | WP-21b | open |
| A20-05 | P2 | WP-21c | closed: measured, not worth it (170 ms) |
| A20-06 | P2 | WP-36 | fixed in `03ac52f` |
| A21-01 | P2 | WP-22c | fixed |
| A21-02 | P2 | WP-26 | open |
| A21-03 | P2 | WP-04 | closed: refuted as an access bug; hardening in WP-04 |
| A22-01 | P2 | WP-09f | fixed |
| A22-08 | P2 | WP-22a | fixed |
| A22-10 | P2 | WP-09e | fixed |
| A22-11 | P2 | WP-09e | fixed |
| A22-15 | P2 | WP-09f | fixed |
| A22-17 | P2 | WP-22b | closed: measured, not worth it (Releases refresh 1.0 ms) |
| A22-18 | P2 | WP-09f | fixed |
| A22-20 | P2 | WP-22a | fixed |
| A22-24 | P2 | WP-22a | fixed |
| A22-25 | P2 | WP-34d | fixed |
| A22-26 | P2 | WP-09c | closed: not reproduced (tests pin it) |
| A23-01 | P2 | WP-09c | fixed |
| A23-02 | P2 | WP-09f | fixed |
| A23-03 | P2 | WP-09d | fixed |
| A23-04 | P2 | WP-05 | fixed in `5c22708` |
| A23-06 | P2 | WP-22a | fixed |
| A23-08 | P2 | WP-22b | fixed |
| A23-09 | P2 | WP-22b | fixed |
| A24-10 | P2 | WP-10c | fixed |
| A24-15 | P2 | WP-23 | fixed |
| A24-16 | P2 | WP-10c | fixed |
| A24-19 | P2 | WP-26 | open |
| A24-20 | P2 | WP-26 | open |
| A24-24 | P2 | WP-23 | closed: measured, not worth it (179-190 ms; 153 ms after WP-23) |
| A24-25 | P2 | WP-26 | open |
| A25-01 | P2 | WP-10b | fixed |
| A25-02 | P2 | WP-10e | fixed |
| A25-03 | P2 | WP-31 | fixed |
| A25-04 | P2 | WP-32 | fixed |
| A25-05 | P2 | WP-33a | fixed |
| A26-11 | P2 | WP-33b | fixed |
| A27-01 | P2 | WP-09g | fixed |
| A28-01 | P2 | WP-33c | fixed |
| A10-01 | P2 | WP-11b | fixed |
| A10-02 | P2 | - | closed: refuted by the review's verification |
| A10-08 | P2 | WP-27 | open |
| A10-09 | P2 | WP-27 | open |
| A11-01 | P2 | WP-11a | fixed |
| A11-02 | P2 | WP-11a | fixed |
| A11-03 | P2 | - | closed: refuted by the review's verification |
| A11-04 | P2 | WP-11b | fixed |
| A13-01 | P2 | WP-11a | fixed |
| A13-02 | P2 | - | closed: refuted by the review's verification |
| A13-03 | P2 | WP-35 | open |
| T02-03 | P2 | - | closed: audit: a Windows-only guard exists |
| T03-01 | P2 | WP-41 | fixed |
| T03-02 | P2 | WP-42 | fixed |
| T03-04 | P2 | WP-41 | fixed |
| T05-04 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T07-01 | P2 | WP-42 | fixed |
| T08-01 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T08-02 | P2 | WP-41 | fixed |
| M03-1 | audit | WP-03d | fixed in `5c22708` |
| M03-2 | audit | WP-03e | fixed in `5c22708` |
| M03-3 | audit | WP-03d | fixed in `5c22708` |
| M03-4 | audit | WP-03d | fixed in `5c22708` |
| M03-5 | audit | WP-03d | fixed in `5c22708` |
| M03-6 | audit | WP-03d | fixed in `5c22708` |
| M03-7 | audit | WP-03d | fixed in `5c22708` |
| M03-8 | audit | WP-03d | fixed in `5c22708` |
| M04-2 | audit | WP-15 | fixed |
| M04-3 | audit | WP-03d | fixed in `5c22708` |
| M04-5 | audit | WP-03d | fixed in `5c22708` |
| M05-2 | audit | WP-16 | fixed |
| M07-1 | P1 | WP-01c | fixed in `5c22708` |
| M07-2 | audit | WP-01c | fixed in `5c22708` |
| M07-3 | audit | WP-14 | fixed in `fb5d813` |
| M08-1 | audit | WP-11c | open |
| M08-2 | audit | WP-11c | open |
| M08-3 | audit | WP-11c | open |
| M09-2 | audit | WP-03d | fixed in `5c22708` |

Severities the audit corrected: A14-02 and A20-06 are P3 (still owned by WP-02 and WP-36). The audit's findings are described in `Claude outputs/audit-2026-11-24/00-audit-report.md` (not tracked by git) and in the WP text.

## Test gate (WP-00)

Run on 24 November 2026 (Alaska time) on `claude/wp-00-gate` at `4fc4300` (code = `586673a`, version 2.10.0), Windows, machine language en-US: `dotnet build Olympus_2.sln` 0 warnings, 0 errors; full `dotnet test`: **7,433 passed, 0 failed, 4 skipped** (Olympus_2.Tests 6,824 passed and 4 skipped in 12 min 36 s; Olympus.Simulation.Tests 561; Olympus.SyncService.Tests 48). The failures CONTEXT.md noted on 20 November (`ComputeSetupTests`, `ReferenceModelSeederTests`) did not occur; nothing was fixed or skipped. From here on the gate is "every test passes". Not run under another machine language (WP-07 adds scoped culture tests).

## Baselines (WP-20)

Run on 26 November 2026, `8fa96ea`, Release: `dotnet build Tests\Olympus_2.Tests -c Release`, then `dotnet Tests\Olympus_2.Tests\bin\Release\net10.0\Olympus_2.Tests.dll -explicit only -parallel none -class Olympus_2.Tests.Perf.BaselineTestEntryTests -class Olympus_2.Tests.Perf.BaselineDesignerTests -class Olympus_2.Tests.Perf.BaselinePagesTests` (about 65 s; lines also go to `%TEMP%\olympus-baselines.txt`). Machine: AMD Ryzen 7 9800X3D, 61.6 GB RAM, Windows 11 Pro 10.0.26200, .NET 10.0.11. Median of 5 runs after a warm-up; a second run by the lead agreed within 10-30 %.

| WP | Measure | Median ms | Rule | Verdict |
|---|---|---|---|---|
| WP-21a/b | test entry single edit; page-cell edit | 0.0; 7.8 | 16 / keystroke | not worth it |
| WP-21b | open testing dialog (X-ray room); live preview refresh | 6.6; 24.6 | 50 / 200 | not worth it |
| WP-21c | Copy Previous, X-ray room (332 page readings); meter import | 204 (185-211); 0.0; after WP-21d: 170 | 200 one-shot | not worth it |
| WP-21d | View Suite, build the dialog | 379-423; after WP-21d: 5.5 | 200 one-shot | done |
| WP-21e | resolve a unit's suite | 1.9 | 50 | not worth it |
| WP-22a | designer edit: test form; page editor; scope | 159; 126; 37 (varies up to 2x); after WP-22a: 0.2; 0.1; 0.2 (one validation per pause, 20-50) | 16 / keystroke | done |
| WP-22b | Test Suites load; select suite + open draft; Releases refresh | 3.1; 211; 2.3; after WP-22a: 1.6; 45; 1.0 | 50 / 200 | not worth it (speed); WP-22b keeps its behaviour fixes |
| WP-22c | Report Templates properties pane | not measured | - | open |
| WP-23 | QC page load; record a value; Follow-ups load; Studies list; study screen | 280-292; 258-268; 58 (44.6 earlier); 203-263; 179-190 ; after WP-23: QC 45, record 48, Follow-ups 20, Studies 60-65, study screen 153 | 50 / 200 | done |
| WP-24 | 30 site photos at 12 MP, cache empty (UI thread) | 440-451; after WP-24: 13.9 page open, 1.2 requests (bitmaps all in 223 wall) | 50 | done |
| WP-25 | floorplan drag step; property edit; open (100 barriers) | 8.8; 0.4; 74 | 16 | not worth it |
| WP-26 | Set-up edit; job progress tick | 4.2; 0.0 | 16 | not worth it |

Not measured: meter import into page tables (needs the file picker), canvas redraw per drag step, rendered photo display.

## Lists handed over by WP reports

- All seven work packages below were merged into `master` on 25 November 2026 as one fast-forward (tip `3cc2ee9`, version 2.10.5). Last full check, on WP-03b: 7,476 passed, 0 failed, 5 skipped, 0 warnings.
- WP-02: second-model review found nothing serious; three points applied (the `-journal` file of a partial backup is cleaned up, the move into place is tried three times, the partial name is 8 hex characters). Not covered: Windows short (8.3) names, `subst` drives and hard links to the live file are not recognised by the path check; the `-wal`/`-shm` check covers the database that is open.
- WP-36: the using lines were pruned in five of the eight new files; `TestEntryViewModel.cs`, `TestInputViewModel.cs` and `ReadingViewModel.cs` keep the full list.
- WP-40: `AdminDatabaseTests` covers 23 classes, not the 46 the plan expected (the others differ in their set-up). The Fact-to-Theory conversions and the simulation report writer are not done. Copies left in place on purpose: `IdleTimer`, the `FakeTimer` of `TestSessionEditorPagesTests`, the two `[CallerFilePath]` repository walks.
- WP-03a: audit key of a barrier is its WallId, else `<Name>#<n>`. Renaming a barrier with no WallId shows as "removed" plus "added".
- WP-03b: an old point with no stored key is read as `legacy-<row id>`; the next save stores that key. Dates are audited as dates only (a change of the time of day alone writes no row).

- The core set's remaining thirteen WPs (01a, 01b, 01c, 08, 07b, 03c, 04, 05, 03d, 03e, 06, 09a, 07m) were built as one stack and merged on 26 November 2026 with master's phantom-analysis work (2.11.0-2.12.0) in merge commit `5c22708`, version 2.12.1. Full check on the merged tree: 0 warnings, 7,995 passed, 0 failed (Olympus_2.Tests 7,356 + 12 skipped; Simulation 561; SyncService 48; PhantomQa 30).
- Architecture decisions of the fix plan were renumbered at the merge: D124 Custom preshielding by equal transmission (WP-01a/01b), D125 lead specification at the design energy (WP-01c), D126 strict thickness text (WP-07b), D127 approved designs locked and verification floor-plan snapshot (WP-03e). Master's D122/D123 are phantom analysis.
- Q11 default (b) kept (WP-09a): the editor's Previous values and the report's Previous/Change columns are unchanged.
- Scans of the installation's backup copy (rule 14): WP-07b 38 thickness texts, 0 read differently; WP-04 no shared serial numbers or site names; WP-08 the installation's radionuclide-data.json is the empty template (nothing starts or stops applying).
- Each WP had an independent second-model review before merge; review fixes are in the WP commits.
- Batch 17 (WP-67, WP-69, WP-73, WP-74, WP-75: owner decisions of 28 November) merged 29 November 2026 at `4cfd6e2`, version 2.12.82, SyncSchema.Version 8. Full check: 0 warnings, 9,292 passed, 0 failed, 15 skipped. Decisions D136 (one QC out-of-limit rule, Q18), D137 (password hashes and reset flag never sync, Q20), D138 (NCRP 147 Table 4.6 steel preshielding 7 mm table/wall cassette holder, 2 mm cross-table lateral, Dixon 1994), D139 (formula rules version per test session). WP-67: stored paths are read, written, copied and probed only inside their own folders; stored UNC/device/automount paths are never probed; linked network resources are looked up only when opened (three Opus security reviews). WP-69: owner-approved column TestSessions.FormulaRules; unamended signed sessions display and report exactly as signed; revised rules (one comparison tolerance, short-circuit and/or, first duplicate constant, validator S428) for new work and amendments, which re-resolve the test list, keep left-out rows unchanged and uncounted, and stay one transaction with their follow-ups (three Opus regulated reviews). WP-73: Q18, Q20, Q16 dead code, N7. WP-74: start-up recovery of interrupted image imports (never deletes), only Olympus's own messages on screen, approve guard. WP-75: small UX decisions (site-contact delete confirm, archive cap note, Phantoms first row, Reading Room Dark white result labels, read-only stepper keys, Edit Test press, page symbols in the viewer, client dose panel site and exam date, photo dispose, palette warning). Release notes: steel primary barriers with a table or cross-table preshielding option now get the Table 4.6 steel credit (a constants file with the old blank value picks it up, logged); Dashboard and QC page "out of limit" counts follow the grid; photos, the logo and reports whose stored path points outside this installation's Assets show as missing. A first full run had 4 failures (one fixture outside Assets after WP-67; three GPU-setting tests hit by a Settings page left open by an earlier headless session) — fixed, assertions unchanged.
- Batch 16 (WP-68, WP-70, WP-71, WP-72: owner decisions of 28 November) merged 28 November 2026 at `08f568c`, version 2.12.77. Full check: 0 warnings, 9,101 passed, 0 failed, 15 skipped. Decisions D130 (material names match exactly), D131 (audit dates yyyy-MM-dd), D132 (approved design reprints print stored values with a note), D133 (dose report notes recalculation mismatch), D134 (SSDE outside the AAPM 204 fit range flagged), D135 (uSv readings compared as uGy, noted). WP-68: signing and saving read the stored row under the write lock; a record signed or changed elsewhere is refused; follow-up issues commit with the save. WP-70: A04-09 CT worksheet asks for both AP and lateral and refuses phantoms other than 16/32 cm while typing; A05-03 reference-model renames audit each unit; A05-07 ForgetUser keeps task authors; A06-11 missing simulated-unit physics members take the default. WP-71: exact material names (every stored material in the 25 November backup is exactly "Lead"); sync access log fail-closed with a clean 500; invariant audit dates; unreadable library rows listed. WP-72: approved/archived design reprints, dose report note, SSDE fit-range flag, uSv note. All four had an independent Opus review.
- Batch 15 (WP-50 slices A08 A09) merged 28 November 2026 at `623d2d7`, version 2.12.73. Full check: 0 warnings, 9,008 passed, 0 failed, 15 skipped. The WP-50 sweep is complete. Scan of the 25 November backup copy (rule 14) for A08-20: 0 of 3,930 text values in the 20 suite versions has leading or trailing spaces, so no stored hash is affected; copy deleted.
- Batch 14 (WP-66, WP-50 slices A02-A07) merged 28 November 2026 at `4099e1b`, version 2.12.71. Full check: 0 warnings, 8,262 + 615 + 90 + 31 passed, 1 failed (RoadmapFeatureTests recorded a weekly QC check on the coming Sunday, which A04-14 now refuses as a future date; the test now records today, assertion unchanged, green). WP-66: delete-side folder guards (GlobalConfig.IsUnder/IsDirectlyIn): image series only Images/{unit}/{uid}; design files and revision copies directly in Assets/Shielding (never Verifications); logo, resources, reports, site/unit photos and discarded verification photos each in their own folder; refused deletes are logged, rows and audit unchanged; 44 tests; independent Opus security review findings fixed. Release notes: Escape on the floorplan with the Select tool reaches Cancel; new barrier, zone and source names skip numbers left by a deletion; colour swatches work from the keyboard; QC Record refuses a future date; a stale instrument edit or a deleted dose report now says so instead of saving nothing.
- Batch 13 (WP-50 slices A01 A22 A26 A27 A28) merged 27 November 2026 at `09f030a`, version 2.12.64. Full check: 0 warnings, 8,908 passed, 0 failed, 15 skipped. Sweeps: A01 8 fixed 7 closed (Light pass markers, ambiguous page cells and dark formula errors now meet 4.5:1; a stored relative asset path can no longer climb out of Assets with ".."); A22 9 fixed 7 closed, with review fixes (the page editor now gets the published versions, so the published-id lock and W512 work in the app); A26 5 fixed 8 closed; A27 7 fixed 10 closed; A28 1 fixed 1 closed. **Found by the A01 sweep, worse than P3:** deletes act on stored paths with no folder check. P1: deleting an image series deletes ImageSeries.Folder recursively, so a doctored value (a database restored from another computer today; sync later) can delete all of Assets, the data folder or any folder. P2: deleting a shielding design deletes the floorplan files named in the row and its FloorplanData; changing the practice logo deletes LogoPath. WP-66 (delete-side folder guards, no stored data change) is in progress.
- Batch 12 (WP-50 slices A21 A23 A24 A25) merged 27 November 2026 at `52e8d4d`, version 2.12.59. Full check: 0 warnings, 8,878 passed, 0 failed, 15 skipped. Sweeps: A21 9 fixed 9 closed; A23 3 fixed 10 closed; A24 14 fixed 7 closed; A25 3 fixed 9 closed. Release notes: A24-30 the simulation set-up and unit number boxes read typed numbers like Reconstruct (a decimal comma on a comma computer); A24-09 the kernel picker opens on a kernel the unit offers when Br40f is missing; A23-05 Remove Input is refused while a limit, Condition or Applies-when reads the input.
- Batch 11 (WP-65, WP-50 slices A19 A20) merged 27 November 2026 at `f78b3fa`, version 2.12.55. Full check: 0 warnings, 8,866 passed, 0 failed, 15 skipped. Phase 3b is complete. WP-65: UnitTabViewModel base, RequiredFields, shared pickers and designer shortcuts, Views/Shared/OpenSiteBand; 44 renders identical; complexity about -42 (WP-33b had done most of S08); independent Opus review: approve. Sweeps: A19 5 fixed 13 closed; A20 13 fixed 6 closed, with three review fixes (start-cursor test restored, report temp folders removed when the viewer closes, release-pin load error now shown).
- Batch 10 (WP-63, WP-50 slices A14 A15 A17 A18) merged 27 November 2026 at `e54bb66`, version 2.12.52. Full check: 0 warnings, 8,839 passed, 0 failed, 15 skipped. WP-63: TextTools (NullIfBlank, TextOr, Plural, Norm, ContainsText) and Cleanup replace about 30 helper copies and about 130 inline sites; stored bytes pinned (TextHelperStoredBytesTests); independent Opus review: approve. catch-count 35 -> 32 (WP-63 and A17). Sweeps: A14 6 fixed 13 closed; A15 7 fixed 9 closed; A17 7 fixed 14 closed; A18 11 fixed 7 closed. Release notes: A18-10 a busy database at sign-in says "Could not sign in right now" instead of "Incorrect username or password"; A18-12 Exit on the sign-in screen asks "Exit Olympus?" like the main window; A14-10 the dose report title date no longer follows a Buddhist-calendar culture; A14-13 photos are shown upright (EXIF orientation).
- Batch 9 (WP-61, WP-62, WP-64, WP-50 slices A10 A11 A12 A13 A16) merged 27 November 2026 at `e583696`, version 2.12.47. Full check: 0 warnings, 8,777 passed, 0 failed, 15 skipped. WP-62: every raw command and all 39 last_insert_rowid sites use Db.Insert / Scalar / QueryFirst; stored bytes pinned per manager (typeof and quote of every column, audit rows included); independent Opus regulated review: approve. WP-64: all 14 seeded suite hashes and stored override JSON unchanged; complexity of the touched files 1078 -> 999. Sweeps: A10 5 fixed 11 closed; A11 7 fixed 6 closed; A13 8 fixed 7 closed; A16 11 fixed 6 closed (summaries in Claude outputs/sweep). Release notes: A11-09 the parametric cylinder hole limit is now 16 mm (was 20; keeps PMMA round the peripheral holes), so a saved phantom with an 18 or 20 mm hole is refused on its next edit; A11-12 OS-SART reconstruct and calibration cache entries recompute once.
- Batch 8 (WP-41, WP-60) merged 27 November 2026, version 2.12.39. Full check: 0 warnings, 8,709 passed, 0 failed. WP-41 found and fixed an app bug: UserNotices.Raised showed its toast on the raising thread, so a GPU lost during a simulation job could throw "the calling thread cannot access this object". WP-60: Db.EnsureColumns and five more helpers, 14 members with no caller deleted; complexity of the changed files 2842 -> 2730.
- Batch 7 (WP-32, WP-33c, WP-34c) merged 27 November 2026 at `a9048ab`, version 2.12.37. Full check: 0 warnings, 8,680 passed, 1 failed (SiemensStyleIrJobTests cancel timing under load, passes alone; WP-41 raised its wait). WP-32 and WP-33c render pixel-identical (48 and 40 pairs); WP-33c unified the drifted simulation hint wording (unit dialog, one ribbon tooltip). WP-34c: a failed design save restores the floorplan files it overwrote.
- Batch 6 (WP-33b, WP-34d, WP-22c, WP-31) merged 27 November 2026 at `560579a`, version 2.12.34. Full check: 0 warnings, 8,653 passed, 0 failed. WP-31: 20 before/after renders identical. WP-22c: one edit reloads the properties pane once (was about 6).
- WP-00t: the 525 P3 findings outside the test projects are triaged in the "P3 triage (WP-00t)" section below: 16 already named in a WP, sweep 471, fold into WP-32/33c/34c/60-65 23, needs owner 13 (8 dead-code items listed there with what each would have done, for your decision; 5 product decisions), close 2 (A02-09, A18-06).
- Batch 5 (WP-30, WP-33a, WP-34a) merged 27 November 2026, version 2.12.30. Full check: 0 warnings, 8,631 passed, 0 failed. WP-33a: before/after renders of 68 views identical. WP-34a scan of the 25 November backup copy: 2 template versions, none fails the shared rules.
- Batch 4 (WP-09g, WP-11c, WP-22b) merged 27 November 2026 at `c811f43`, version 2.12.27. Full check: 0 warnings, 8,591 passed, 0 failed. WP-22b also fixes a pre-existing data-loss path: reselecting a draft opened the list's cached definition, and the next edit could overwrite newer saved work.
- Batch 3 (WP-13, WP-37, WP-11a, WP-11b, WP-15, WP-09f, WP-07, WP-17) merged 27 November 2026 at `8ab84f0`, version 2.12.24. Full check: 0 warnings, 8,559 passed, 0 failed. Scans of the 25 November backup copy (rule 14): WP-11a/Q17 1 reconstruction, none affected; WP-07 no stored number, list, focal-spot text or test input holds a comma, so Q5b has nothing to decide. WP-17's A17-21 commit (`082109f`) also carries A24-17. WP-11b: Reconstruct... series now share their acquisition's study, patient and frame of reference (derived from the study id); series written earlier keep random UIDs. Release note: Ground truth and Phantom QA say "Not measurable - noise is off" for CNR and low-contrast d' of a simulated series made without quantum noise.
- Batch 2 (WP-10e, WP-10f, WP-10b, WP-12) merged 27 November 2026 at `b6d4f30`, version 2.12.16. Full check: 0 warnings, 8,175 passed, 2 failed (SiemensStyleIrJobTests cancel timing and the UiStyleServiceTests Dashboard clock text, both known flakes that pass alone). WP-12 adds the sync service settings `Sync:SetupSecret` (32+ characters) and `Sync:TrustedProxies`, and a `refresh.key` file in its data folder (see Olympus.SyncService/README.md).
- Batch 1 (WP-09b, WP-10a, WP-10d, WP-10c) merged 27 November 2026 at `c684b73`, version 2.12.13: one full check on the merged tree, 0 warnings, 8,123 passed, 0 failed. Outline copies are now "a22" (was "a2Copy"), library copies "cc2" (was "cc_2").
- WP-22a merged 27 November 2026 as `c7581a2`, version 2.12.9: decision D129 (the designer validates once, 300 ms after the last edit; §13 edited). Full check: 0 warnings, 8,085 passed, 0 failed. Re-measure of all baselines on `c7581a2` (Release): every Phase 2 line is under its rule; open: WP-22b's behaviour fixes (after WP-09f, WP-09g) and WP-22c (not measured, after WP-34a).
- WP-09e merged 27 November 2026 as `2ad3b5a`, version 2.12.8. Full check: 0 warnings, 8,066 passed, 1 failed (UiStyleServiceTests, the known Dashboard clock-text flake; 51/51 alone). In a make/model layer the page editor still checks formulas against the base suite's scope (Later).
- WP-09d merged 27 November 2026 as `3314a06`, version 2.12.7. An id another test has or had is refused with a message under the id box. Full check: 0 warnings, 8,060 passed, 0 failed.
- WP-09c merged 27 November 2026 as `1f8f650`, version 2.12.6. Full check: 0 warnings, 8,054 passed, 0 failed.
- WP-23 merged 27 November 2026 as `160bcf8`, version 2.12.5. QC rules in one pure function (`QcStanding.Evaluate`); site read is 3 queries; unit selection reads fresh. Studies' cost was the row detail line parsing the phantom snapshot twice per study. Full check: 0 warnings, 8,048 passed, 0 failed.
- WP-16 merged 27 November 2026 as `1da8fdd`, version 2.12.4: decision D128, column `QcChecks.WorkingDays` (bit mask Mon=1 ... Sun=64; upgrade gives existing daily checks Monday to Friday), SyncSchema version 7. Full check: 0 warnings, 8,035 passed, 0 failed (Olympus_2.Tests 7,396 + 12 skipped).
- WP-21d merged 26 November 2026 as `518e677` (merge `c1934af`), version 2.12.3: A19-05 only (A18-08 closed as measured). Full check: 0 warnings, 8,008 passed, 1 failed: WP-42's `Abandoned_loads_are_skipped` asserted before every request had settled (under load a slot's pool task started after frame 100); fixed in the same commit, 5/5 green alone.
- WP-42 merged 26 November 2026 as `9036a36` (test-only, no bump): T03-02, T07-01 and the P3s T02-06, T03-03, T06-01, T06-02, T06-05, T07-02, T07-03, T08-03, T08-04, T08-05, T08-10. No test went red on current code. Full check: 7,362 + 639 passed, 6 failed (ComputeSetupTests, flaky, pass alone).
- WP-24 merged 26 November 2026 as `6ee1806`, version 2.12.2. Full check: 0 warnings, 8,008 passed, 0 failed (Olympus_2.Tests 7,369 + 12 skipped). PhotoLoader cache is 128 entries and 160 MB; site and Shielding cards share `CardPhotoLoads`.

## Later (out-of-scope findings from WP reports)

- The shielding design editor shows numbers with three decimals and parses them back on save, and the verification editor does the same with four: an untouched record can be stored rounded, and the new audit rows of WP-03a and WP-03b now show that as a change. Fix planned in WP-17 (A17-07, A19-09).
- The older verification audit rows (`SourceActivity`, `Background`, …) use four decimals; the new rows use the full value. A change below 0.0001 in those older rows is not logged.
- The three merged worktrees and branches (`wp-00` … `wp-03b` under `.claude/worktrees/`) can be removed.
- Verification floor-plan snapshot files are not carried by sync (known debt row in architecture.md).
- The sync catalogue's site and unit photo-path rules no longer describe the file names (architecture.md 12).
- Flaky under load, pass when rerun alone: UiStyleServiceTests.No_style_moves_a_control_on_any_page (1 px on the Dashboard, likely clock text), ComputeSetupTests (shared GPU state; seen again on WP-42's full check as 6 "thread cannot access this object" failures, 15/15 alone), DicomViewerViewModelTests.Dispose_deletes_zip_temp_folder (timing). Candidates for WP-41.
- Files over 800 lines (pre-existing): Views/ShieldingDesignEditorView.axaml (1252), ViewModels/TestSessionEditorViewModel.cs (934), Tests AccountsAndSettingsTests.cs (1028).
- Radionuclide "file now applied" notice is not one-time (no durable one-time notice mechanism); NM report date is the file's last-write date.
- The design revision number has no unique index; two machines can create the same revision number. Thickness text: "1.500 mm" (European thousands dot) still reads 1.5 mm.
- Meter import: upper-case exports (KVP, MAS) are refused rather than matched; a decimal comma in a semicolon CSV reads as not a number (safe).
- docs/architecture/10-tests-olympus2.md lacks rows for several new test classes.
- The merged worktrees and branches of the core set (wp-01a ... wp-07m, core-merge) can be removed.
- WP-16: changing a check's working days also changes how past days are shown (grid and the missed look-back use the current mask; records are not rewritten). Documented in D128 and daily-qc.md; a proper fix needs a dated history of the mask (a second column or table, outside rule 8).
- WP-23: `QualityControl.RecordsForSite` and `OutOfLimit` are used only by tests now; `ChecksFor`'s comment says daily first but its SQL sorts Weekly first (test pins the actual order).
- WP-22a: a shared input page's formula problem carries no item path in SuiteProblem, so the page editor's and the Input Pages card's lists miss it (the inline error shows; Publish is blocked by the suite check). Pre-existing. In a make/model layer the page editor checks formulas against the base scope.
- Full test runs: use `--blame-hang-timeout` of at least 15 minutes; `UiStyleServiceTests.No_style_moves_a_control_on_any_page` takes about 3 minutes. `EditGuardViewModelTests` showed one "thread cannot access this object" cleanup failure (as ComputeSetupTests did); WP-41 candidate.
- WP-10b: a truncated DICOM file without black-out was saved as a series without error (the saver does not check the file is whole); a save failure of type ArgumentException shows raw .NET text; A02-12 (no capture for middle/right-button and Pan drags) is open.
- WP-12: `/auth/password` does not check `PasswordChangeRequired` (pre-existing). On Windows `refresh.key` gets no ACL of its own: keep the sync data folder private.
- SiemensStyleIrJobTests.Cancelling_inside_an_image_loop_starts_no_other_loop is flaky under load (passes alone); WP-41 candidate.
- WP-11a: a Set-up warning for slices outside the phantom; scan tests copy only the .db (backups have no WAL).
- WP-11b: d' noise on noise-on studies includes fixed scatter and BHC bias (reference is scatter-free); a deleted reconstruction can make a later Reconstruct... reuse a series number; ComputeSetup.RunProbe can leak a device if logging throws after Run.
- WP-07 typed-input sites still on today's reader (15): PropertyFieldViewModel.CommitWidths (splits on ",") and NumberText setter, equipment activity and max reading, QC value and limits, dose worksheet typing, shielding design ParseNumber, BarrierRowViewModel, body transmission, VerificationText fields, TestFormat.TryParse users, LivePreviewViewModel, PageCellEditorViewModel, ReconstructViewModel, BoardEditorViewModel integers, shielding RevisionText. Field hints show "e.g. 70; 80; 100" with points on a comma computer; the CT protocols view shows no check mark; a list holding the "7,5" chip gets "7,5; 8" when an item is added (reads as today, no longer marked).
- WP-09f: ReleasesViewModel Refresh and LoadItems still unguarded (the tab constructor can throw); SuiteSeedBannerViewModel.TryAgain catches only IO and access errors.
- WP-15: DashboardCharts.DesignStatuses counts all statuses (physicist-only page).
- WP-17: A17-20's dialog-to-EditorCancelled wiring is untested (event raised by reflection).
- WP-11c: DialogFooter's message column is narrow (messages wrap to 3-4 lines); the Reconstruct name preview reads a bare "Name:" while invalid; an Acquire Again running when Olympus is killed becomes Interrupted at start-up, not Complete.
- WP-22b: the flush-failure-during-reload test was not written (not reachable while Reload keeps the selection).
- WP-33a: the QC grid still builds five StatusBadge controls per row with one visible (view-model booleans kept by plan).
- WP-34a: architecture.md section 12 duplication row still lists the per-PropertyKind rules (the reader copy stays on purpose: reword); ReportDesignerTests:623 and TemplateDraftTests:411 pass the old placement text as strings.
- WP-33b: the two near-identical tunnel key handlers of Test Suites and Report Templates remain.
- WP-41: MainViewModel never unsubscribes its static events (Raised, InfoRaised, CurrentUserUpdated, DatabaseRestored); harmless in the app (one window), accumulates across tests; an IDisposable plus 9 test construction sites.
- For your decision (sweeps): A04-09 a CT worksheet with only AP or only lateral gives no SSDE and no message, phantom 16.4 rounds to 16; A04-18/19 signed save order (issues opened after commit, no SignedDate IS NULL guard on Sign); A05-03 renaming a reference model rewrites units' make/model with no unit audit rows; A05-07 ForgetUser rewrites approved-by on archived tasks; A06-11 a stored simulated-unit physics row missing a member reads false/Off, not the default; A06-13 Duplicate refuses a study whose phantom and unit were both deleted; A07-05 comparison tolerances, A07-06 and/or short-circuit, A07-09 first vs last duplicate constant (each changes results); A08-17 one unreadable library row breaks the library tab; A08-20 untrimmed suite text breaks the import hash (none stored today); A09-07 access-log write failure fail-open or closed; A09-09 audit text uses the current culture's calendar; A09-19 provenance tags in generated physics tables. WP-66 follow-ups: PhantomAnalysisStore writes into a stored series folder; SeriesZipExporter reads stored file paths; copy-in of revision and floorplan files; UNC paths in ResolveAssetPath.
- For your decision (sweeps): A01-03 Db.Value writes DateTime with the suffix of its Kind (UtcNow "Z", Today an offset, .Date unspecified), signed dates included; normalising changes new rows. A01-19 Users.State is declared DATETIME (affinity of new databases). A01-04 NcrpTableA1 and NcrpCtData fit lookups are case-sensitive, Tables 4.5 and 4.7 are not (physics). Reading Room Dark result labels are 3.1-4.0:1. A01-10 PanelGap and the status tint keys stay (theme file format). A03-11 the task archive shows only the newest 500 with no note; A03-14 a read-only stepper swallows arrow keys. A27-17 (untested): pressing the Edit Test button in the outline can start a row drag; one-line guard in OutlinePane.OnPointerPressedOnRow. A27-05 table and column labels commit per keystroke, page and cell labels on lost focus. Path follow-ups outside WP-66: ResolveAssetPath accepts UNC paths (File.Exists connects to the host); photo and floorplan copy-in accept any readable local file.
- For your decision (sweeps): A25-07 the Dosimetry pane shows MRN, exam date, exam type and site, the client viewer's dose panel a title/patient line and no site or exam date; A24-14 the Phantoms tab does not select its first row (the Units tab does); A26-05 the Shielding page keeps its own site band. A24-12: New Study disposes its view model when its view detaches.
- For your decision (sweeps): A19-18 deleting a site contact asks no confirmation; A20-08 the suite viewer shows raw page references for page formula variables; A20-20 UserMessages.For shows any InvalidOperationException/ArgumentException text (ForOwn is the strict opt-in). SiteEditorViewModel.SetPhoto does not dispose the photo it replaces (A20-24 fixed the unit editor). ShieldingDocumentRow.Children still refreshes item by item (A19-13).
- WP-63: no stored-bytes test for DoseReports, ImageSeries, ReferenceComponents, the simulation managers, TestLibrary, PracticeBrand, TestIssues and SuiteJson text paths (helper bodies identical); PageClipboard.Normalize(null) now returns "" (was a NullReferenceException).
- For your decision (sweeps): A15-05 "Lead" is compared ignoring case in 3 physics files and exactly in 6 (no stored "lead" found); A15-22 a crash between registering an ImageSeries and moving it out of Images/.staging leaves a row pointing at a missing folder (needs a design); A15-11 DicomHeader.Dlp/Kar kept for a future RDSR import.
- After batch 17: VerificationPhotoStore.MoveIntoPlace accepts any file under Assets while Resolve accepts only the verification folder (a doctored row could copy another Assets file into a verification on its next save); about 15 tests create a SettingsViewModel without disposing it (no window, harmless); QualityControl.OutOfLimit(unit, since) is used only by a test; macOS /Volumes and Windows mapped drives are not treated as network paths (documented).
- WP-62: Db.Command binds NULL where raw AddWithValue(name, null) threw (every caller guarded); no test for EquipmentManager's "already exists" 0 path or for an approved design being refused; the 42 Db.Query(...).FirstOrDefault() sites could move to QueryFirst.
- WP-50 A10: rows for GeometryGuardTests, StageResultFormatBoundsTests and GpuPipelineCacheTests not added to docs/architecture/11-tests-simulation.md. A11-16: Resolution's reference index unchanged. A16-11: WritePreviews keeps its narrow catch (not reproduced).
- WP-60: A12-16 (KernelScatter.Estimate's unconfigured Parallel.For) not done: adding a thread cap changes behaviour; Philox4x32.ToUnitFloat is used only by tests.
- WP-33c: the NoSetupText blocks stay per host (one constant, visibility differs).
- ChoiceChip's selected state is faint in the reference-model and reference-component editors (WP-16 gave the working-day toggles their own DayChip style).
- WP-24: leaving the Equipment or Shielding page does not cancel its queued photo decodes (no page-leave hook on PageViewModel); they finish and are cached, at most about 130. Site-card photos decode at 640 px, slightly soft above 175 % display scaling. Two sites sharing one photo path: only the first card gets the bitmap until the next rebuild (pre-existing). For WP-31.

## P3 triage (WP-00t)

Source: `docs/code-review-2026-11-20/` (review files 01-06, plan.md, STATUS.md). Documents only; nothing was fixed. Decisions use the finding text and file overlap only.

### Rules used

- Population: 525 P3 findings in 01-06 (07-tests.md, 67, belongs to WP-40 to WP-42). 16 are already named in a WP in plan.md and are left out (section 4); 509 are triaged.
- **fold** only into WPs whose STATUS state is "not started" and that are built by default: WP-32, WP-33c, WP-34c, WP-60 to WP-65 (scope text: plan.md 4.4 and 4.4b), plus WP-41 (no P3 of 01-06 sits in a test file, so none). Never WP-08b, WP-34b, WP-35.
- The 8 rows first folded into WP-22c, WP-31 and WP-33b were moved to the sweep by the lead: those WPs were merged before the triage (27 November 2026).
- WP-60 to WP-65 promise no behaviour change, so a BUG on one of their files is not folded; it stays in the sweep.
- Where a merged WP probably already settled a finding, the reason says "may already be settled by WP-nn". The sweep settles "not true any more", not this triage.
- **needs owner**: dead code that Q16 keeps for the user (physics, sync scaffolding, planned stages) and decisions that are not mine to make (physics or report-content choices, Q18). Other test-only dead members go to the sweep, which deletes them with their tests.
- **close**: only the two the audit refuted (plan.md section 1). The review files themselves mark no other P3 as by design or refuted.
- Table columns: file = first one or two file names of the "Where" line. Reason = the finding title, then the sweep rule for its kind unless a fold, owner or hint applies.

### 1. Counts

| bucket | count |
|---|---|
| fold | 31 |
| sweep | 463 |
| needs owner | 13 |
| close | 2 |
| **triaged** | **509** |
| left out (already named in a WP) | 16 |
| **P3 outside tests** | **525** |

Fold by target:

| WP | fold-ins |
|---|---|
| WP-32 | 1 |
| WP-33c | 6 |
| WP-34c | 1 |
| WP-60 | 3 |
| WP-61 | 3 |
| WP-62 | 3 |
| WP-63 | 1 |
| WP-64 | 2 |
| WP-65 | 3 |

Per slice:

| slice | fold | sweep | owner | close | total |
|---|---|---|---|---|---|
| A01 | 1 | 17 | 0 | 0 | 18 |
| A02 | 0 | 28 | 0 | 1 | 29 |
| A03 | 1 | 15 | 0 | 0 | 16 |
| A04 | 1 | 21 | 3 | 0 | 25 |
| A05 | 2 | 23 | 0 | 0 | 25 |
| A06 | 0 | 11 | 1 | 0 | 12 |
| A07 | 1 | 16 | 0 | 0 | 17 |
| A08 | 2 | 20 | 1 | 0 | 23 |
| A09 | 0 | 17 | 1 | 0 | 18 |
| A10 | 0 | 16 | 1 | 0 | 17 |
| A11 | 0 | 13 | 1 | 0 | 14 |
| A12 | 2 | 21 | 1 | 0 | 24 |
| A13 | 2 | 15 | 1 | 0 | 18 |
| A14 | 0 | 19 | 3 | 0 | 22 |
| A15 | 1 | 18 | 0 | 0 | 19 |
| A16 | 0 | 17 | 0 | 0 | 17 |
| A17 | 2 | 19 | 0 | 0 | 21 |
| A18 | 2 | 18 | 0 | 1 | 21 |
| A19 | 1 | 14 | 0 | 0 | 15 |
| A20 | 1 | 18 | 0 | 0 | 19 |
| A21 | 2 | 16 | 0 | 0 | 18 |
| A22 | 0 | 16 | 0 | 0 | 16 |
| A23 | 0 | 13 | 0 | 0 | 13 |
| A24 | 0 | 21 | 0 | 0 | 21 |
| A25 | 2 | 10 | 0 | 0 | 12 |
| A26 | 2 | 12 | 0 | 0 | 14 |
| A27 | 0 | 17 | 0 | 0 | 17 |
| A28 | 6 | 2 | 0 | 0 | 8 |

### 2. Tables by review slice

#### A01

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A01-02 | PERF | DatabaseSchema.cs, EquipmentManager.cs (+3) | sweep | WP-50-A01 | IX_Units_Site is bypassed because Units.SiteID is TEXT and every query casts i...: speed: close unless on a path WP-20 measured over threshold |
| A01-03 | BUG | Db.cs | sweep | WP-50-A01 | Db.Value stores DateTime as "O" text whose suffix depends on DateTime.Kind: bug: fix only if a test reproduces it, else close as not reproduced |
| A01-04 | CONSISTENCY | NcrpCtData.cs, NcrpTableA1.cs (+3) | sweep | WP-50-A01 | Five near-identical Archer-fit structs, copied field by field between layers: consistency: close unless the copies already disagree |
| A01-05 | DEAD | ShieldingOptions.cs | sweep | WP-50-A01 | ShieldingOptions.AvailableCalculationMethods is a copy of CalculationMethods; ...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A01-06 | PERF | Modalities.cs, ShieldingOptions.cs | sweep | WP-50-A01 | Modalities.Is allocates an array per call and Normalize calls it 14 times: speed: close unless on a path WP-20 measured over threshold |
| A01-07 | BUG | GlobalConfig.cs | sweep | WP-50-A01 | ResolveAssetPath follows ".." segments out of the Assets folder: bug: fix only if a test reproduces it, else close as not reproduced |
| A01-08 | BUG | Controls.axaml, Theme.axaml (+1) | sweep | WP-50-A01 | Some status text colours miss the 4.5:1 rule the theme states (Light theme): bug: fix only if a test reproduces it, else close as not reproduced |
| A01-09 | BUG | Theme.axaml, FormulaEditor.cs (+1) | sweep | WP-50-A01 | Dark FormulaErrorColor text is about 2.5:1 on the card: bug: fix only if a test reproduces it, else close as not reproduced |
| A01-10 | DEAD | Theme.axaml | sweep | WP-50-A01 | Theme tokens nothing consumes: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A01-11 | CONSISTENCY | Theme.axaml | sweep | WP-50-A01 | Tokens are named per call-site, so one value has several names: consistency: close unless the copies already disagree |
| A01-12 | CONSISTENCY | Controls.axaml | sweep | WP-50-A01 | Controls.axaml still holds literal sizes that duplicate existing tokens: consistency: close unless the copies already disagree |
| A01-13 | CONSISTENCY | Controls.axaml | sweep | WP-50-A01 | Copy-pasted style blocks in Controls.axaml: consistency: close unless the copies already disagree |
| A01-14 | DEAD | App.axaml, App.axaml.cs (+4) | sweep | WP-50-A01 | Stale comments that contradict the code: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A01-15 | CONSISTENCY | Controls.axaml, DicomViewerViewModel.cs (+1) | sweep | WP-50-A01 | ImportedSeriesRowTemplate hard-codes the warning text instead of binding it: consistency: close unless the copies already disagree |
| A01-16 | SPAGHETTI | App.axaml.cs | sweep | WP-50-A01 | App.OnFrameworkInitializationCompleted does DI, storage start-up, sweeps, exit...: structure: cheap split or close |
| A01-17 | CONSISTENCY | Db.cs, AppSettings.cs | fold | WP-62 | Db and AppSettings keep parallel connection/transaction overloads with duplica...: Db.cs parallel overloads: WP-62 adds Db.Insert/Scalar/QueryFirst in the same file; dedupe with it |
| A01-18 | DEAD | Controls.axaml | sweep | WP-50-A01 | TabControl.Strip template carries a permanently hidden second content presente...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A01-19 | CONSISTENCY | DatabaseSchema.cs | sweep | WP-50-A01 | Users.State is declared DATETIME: consistency: close unless the copies already disagree |

#### A02

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A02-01 | CONSISTENCY | BlockCanvas.Input.cs, LayoutEditor.cs | sweep | WP-50-A02 | BlockCanvas re-implements LayoutEditor's private Subtree walk: consistency: close unless the copies already disagree |
| A02-03 | PERF | BlockCanvas.cs | sweep | WP-50-A02 | Each of Facts / PageMap / MarkersStale / Host triggers a full canvas rebuild: speed: close unless on a path WP-20 measured over threshold |
| A02-05 | CONSISTENCY | ColorPickerButton.cs | sweep | WP-50-A02 | ColorPickerButton hard-codes fonts and colours instead of theme tokens: consistency: close unless the copies already disagree |
| A02-06 | BUG | ColorPickerButton.cs | sweep | WP-50-A02 | ColorPickerButton basic colour swatches cannot be chosen by keyboard: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-07 | BUG | BoardView.axaml.cs | sweep | WP-50-A02 | BoardView keeps a CollectionChanged subscription on the VM after it leaves the...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-08 | DEAD | DialogKeys.cs | sweep | WP-50-A02 | DialogKeys comment says a footer without Primary leaves Enter alone; the code ...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A02-09 | BUG | DialogHeader.cs | close | - | DialogHeader restores the host's close button when ANY header detaches (no cou...: refuted by the audit (plan.md section 1: nested dialogs have their own host) |
| A02-10 | BUG | DateField.cs | sweep | WP-50-A02 | DateField.CommitPending accepts current-culture dates the picker itself would ...: may already be settled by WP-07 (merged): typed numbers and culture |
| A02-12 | BUG | DicomImageCanvas.cs | sweep | WP-50-A02 | Middle/right/Pan-tool drags take no pointer capture, so a release outside the ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-13 | BUG | DicomImageCanvas.cs | sweep | WP-50-A02 | Ctrl + horizontal wheel zooms the image out: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-14 | BUG | DicomImageCanvas.cs, DicomImageCanvas.Tools.cs | sweep | WP-50-A02 | DicomImageCanvas never detaches from its pane or frees its bitmap: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-15 | PERF | DicomImageCanvas.cs, ImageRenderer.cs (+1) | sweep | WP-50-A02 | Window/level drag and every redraw allocate full buffers and many brushes: speed: close unless on a path WP-20 measured over threshold |
| A02-16 | DEAD | DragThreshold.cs | sweep | WP-50-A02 | DragThreshold's summary describes a single use that is no longer true: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A02-18 | CONSISTENCY | FloorplanCanvas.cs | sweep | WP-50-A02 | Grid snapping logic is written three times; Snap re-implements SnapGrid: consistency: close unless the copies already disagree |
| A02-19 | PERF | FloorplanCanvas.Input.cs, FloorplanCanvas.cs | sweep | WP-50-A02 | Every pointer move re-runs hit tests, snaps and string formatting with fresh a...: speed: close unless on a path WP-20 measured over threshold |
| A02-20 | BUG | FloorplanCanvas.Input.cs | sweep | WP-50-A02 | New source / zone names use Count+1 and can duplicate after a deletion: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-21 | BUG | FloorplanCanvas.Input.cs | sweep | WP-50-A02 | Escape is always consumed by the canvas, even when the Select tool is already ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-22 | DEAD | FloorplanCanvas.Input.cs | sweep | WP-50-A02 | No-op _ = model; and redundant WallLabel computation in BeginSelectDrag: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A02-23 | BUG | FloorplanItemRenderer.cs | sweep | WP-50-A02 | FloorplanItemRenderer.ImageCache keeps failed loads forever and is never refre...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-24 | CONSISTENCY | FloorplanItemRenderer.cs | sweep | WP-50-A02 | Chair and UptakeChair symbols are the same drawing pasted twice inside a 280-l...: consistency: close unless the copies already disagree |
| A02-25 | PERF | FloorplanMarkers.cs | sweep | WP-50-A02 | Marker renderer looks up theme resources and builds FormattedText for every ma...: speed: close unless on a path WP-20 measured over threshold |
| A02-27 | SPAGHETTI | FloorplanRenderer.cs | sweep | WP-50-A02 | FloorplanRenderer.Render is a ~170-line method doing seven layers inline: structure: cheap split or close |
| A02-28 | CONSISTENCY | FloorplanRenderer.cs, ShieldingReportService.cs (+4) | sweep | WP-50-A02 | Barrier type "Primary" is a string literal compared in many places: consistency: close unless the copies already disagree |
| A02-29 | BUG | FormulaEditor.cs | sweep | WP-50-A02 | FormulaEditor accepts a completion on any Tapped inside the list, including th...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-30 | PERF | FormulaEditor.cs | sweep | WP-50-A02 | Each keystroke rebuilds the whole highlight three times and re-tokenises twice: speed: close unless on a path WP-20 measured over threshold |
| A02-31 | CONSISTENCY | FormulaEditor.axaml, ColorPickerButton.cs | sweep | WP-50-A02 | Monospace font stack is hard-coded in four places with two different lists: consistency: close unless the copies already disagree |
| A02-33 | BUG | FormulaEditor.cs, MathBlock.cs | sweep | WP-50-A02 | FormulaEditor and MathBlock do not repaint when a colour-only theme is applied...: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-34 | BUG | GantrySchematic.cs | sweep | WP-50-A02 | GantrySchematic tick loop never ends for a huge ScanPlaneZ: bug: fix only if a test reproduces it, else close as not reproduced |
| A02-35 | DEAD | GantrySchematic.cs | sweep | WP-50-A02 | GantrySchematic sets an automation name that its own peer overrides: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A03

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A03-02 | PERF | SitePicker.axaml.cs | sweep | WP-50 | SitePicker rebuilds every card on each filter keystroke, twice: SitePicker card rebuild: the SitePickerCards helper of WP-31 owns the filter and summary |
| A03-03 | BUG | BlockPalettePane.axaml.cs, ViewerSeriesTab.axaml.cs (+1) | sweep | WP-50-A03 | async void drag and drop handlers can crash the app on a failed drag/import: bug: fix only if a test reproduces it, else close as not reproduced |
| A03-04 | CONSISTENCY | BlockPalettePane.axaml.cs, ViewerSeriesTab.axaml.cs (+1) | sweep | WP-50-A03 | The "remember press, start drag after threshold" gesture is copy-pasted: may already be settled by WP-30 (merged): guarded drag start |
| A03-05 | CONSISTENCY | ReportPreviewPane.axaml.cs, DocumentViewerView.axaml.cs | sweep | WP-50-A03 | Ctrl+wheel zoom and middle-drag wiring duplicated between the report preview a...: consistency: close unless the copies already disagree |
| A03-06 | CONSISTENCY | SitePicker.axaml, UnitPerformancePanel.axaml (+4) | sweep | WP-50-A03 | Status badge markup hand-copied in several views while StatusBadgeCell builds ...: may already be settled by WP-33a (merged): status badge control |
| A03-07 | CONSISTENCY | SeriesPicker.axaml.cs, ViewerRibbonTabs.axaml.cs | sweep | WP-50-A03 | Two different ways to hand focus back to the viewer pane: consistency: close unless the copies already disagree |
| A03-08 | CONSISTENCY | ViewerRibbonTabs.axaml | sweep | WP-50-A03 | Built-in and custom window/level preset rows are near-duplicate templates: consistency: close unless the copies already disagree |
| A03-09 | PERF | MathRenderer.cs | sweep | WP-50-A03 | MathRenderer recomputes metrics (and creates FormattedText) on every paint; on...: speed: close unless on a path WP-20 measured over threshold |
| A03-10 | PERF | QcMarks.cs, QcDayStrip.cs (+1) | sweep | WP-50-A03 | QC canvases rebuild their palette per instance and allocate pens/texts per cel...: speed: close unless on a path WP-20 measured over threshold |
| A03-11 | PERF | BoardsView.axaml, CalendarTaskRepository.Boards.cs (+1) | sweep | WP-50-A03 | Archive list is not virtualised and its 500-row cap is invisible: speed: close unless on a path WP-20 measured over threshold |
| A03-12 | BUG | UnitTestingPanel.axaml, UnitTestingPanel.axaml.cs | sweep | WP-50-A03 | Double-clicking anywhere in the sessions grid opens the selected test: bug: fix only if a test reproduces it, else close as not reproduced |
| A03-13 | DEAD | ReadoutStepper.axaml.cs | sweep | WP-50-A03 | ReadoutStepper LargeChange is never set, and the tooltips hard-code "x10": dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A03-14 | BUG | ReadoutStepper.axaml.cs | sweep | WP-50-A03 | A read-only ReadoutStepper swallows arrow/Page/Home/End keys: bug: fix only if a test reproduces it, else close as not reproduced |
| A03-15 | DEAD | MathRenderer.cs | sweep | WP-50-A03 | MathRenderer.PaintStretched has bracket cases the typesetter never produces: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A03-16 | CONSISTENCY | StatusBadgeCell.cs, UserEditorView.axaml (+5) | sweep | WP-50-A03 | Literal sizes and fonts where the rest of the UI uses theme tokens: consistency: close unless the copies already disagree |
| A03-17 | CONSISTENCY | ViewerSidePanelWindow.axaml.cs | sweep | WP-50-A03 | Working-area clamp duplicated in ViewerSidePanelWindow: consistency: close unless the copies already disagree |

#### A04

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A04-01 | BUG | TaskBoardManager.cs | sweep | WP-50-A04 | SaveBoard leaves the caller's model pointing at rolled-back rows: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-02 | PERF | TaskBoardManager.cs | sweep | WP-50-A04 | Every single-board read loads every column of every board: speed: close unless on a path WP-20 measured over threshold |
| A04-03 | PERF | DoseReports.cs | sweep | WP-50-A04 | DoseReports.ForSites runs one unit query per report: speed: close unless on a path WP-20 measured over threshold |
| A04-04 | BUG | DoseReports.cs | sweep | WP-50-A04 | DoseReports.Save does not check that an existing report or its units exist: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-05 | CONSISTENCY | DoseCalculator.cs | sweep | WP-50-A04 | Radiograph and fluoroscopy ESD are the same formula written twice: consistency: close unless the copies already disagree |
| A04-06 | BUG | DoseCalculator.cs | needs owner | owner | SSDE conversion fit is applied outside the effective-diameter range it was der...: physics decision: reject or flag SSDE diameters outside the published fit range |
| A04-07 | BUG | DoseWorksheet.cs, DoseCalculator.cs | sweep | WP-50-A04 | Worksheet error messages lose the field name for most inputs: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-08 | SPAGHETTI | DoseWorksheet.cs | sweep | WP-50-A04 | DoseWorksheet.Calculate is a 115-line switch with string keys repeated from Fi...: structure: cheap split or close |
| A04-09 | BUG | DoseWorksheet.cs | sweep | WP-50-A04 | CT worksheet silently skips SSDE when only one of AP/lateral is entered, and r...: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-10 | BUG | DoseWorksheet.cs, DoseReports.cs (+1) | sweep | WP-50-A04 | Dose inputs are persisted as typed text and re-parsed with the current culture: may already be settled by WP-07 (merged): typed numbers and culture |
| A04-14 | BUG | QualityControl.cs | sweep | WP-50-A04 | QC writes do not check the row state they audit: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-15 | BUG | QcTrend.cs | sweep | WP-50-A04 | Trend axis labels collapse to identical text for small value ranges: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-16 | DEAD | QualityControl.cs | needs owner | owner | QualityControl class comment says a missed check is shown as missed "until a r...: comment or rule? depends on Q18 (what "missed" / "out of limit" means), which has no answer yet |
| A04-18 | BUG | ShieldingVerificationManager.cs, TestIssues.cs | sweep | WP-50-A04 | Follow-up issues are opened in a separate transaction after the verification c...: may already be settled by WP-05 (merged): one transaction per action |
| A04-19 | BUG | ShieldingVerificationManager.cs | sweep | WP-50-A04 | Save and Sign read the stored row outside their transaction: may already be settled by WP-05 (merged): one transaction per action |
| A04-20 | PERF | ShieldingVerificationManager.cs, ShieldingViewModel.cs | sweep | WP-50-A04 | GetForDesigns issues one query per design; LatestForDesign loads every verific...: speed: close unless on a path WP-20 measured over threshold |
| A04-21 | DEAD | ShieldingVerificationManager.cs, ShieldingVerification.cs | sweep | WP-50-A04 | Members used only by tests, and an unreachable branch, in the shielding verifi...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A04-22 | BUG | ShieldingVerification.cs, ShieldingVerificationCalculator.cs (+1) | needs owner | owner | Reference-reading conversion treats µSv as µGy: physics decision: apply an H*(10)/Ka factor for Sv readings or widen the tolerance |
| A04-25 | PERF | ImageSeriesManager.cs | sweep | WP-50-A04 | Every series read stats the file system, and access checks load a whole series...: speed: close unless on a path WP-20 measured over threshold |
| A04-26 | BUG | ImageSeriesManager.cs | sweep | WP-50-A04 | Register can create an Artifact record that is a baseline: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-27 | CONSISTENCY | ImageSeriesManager.cs, ShieldingVerificationManager.cs | fold | WP-62 | Three places hand-roll a transaction reader instead of Db.Query(tx, ...): hand-rolled transaction readers in ImageSeriesManager and ShieldingVerificationManager: the raw command sites WP-62 moves to Db.Query(tx, ...) |
| A04-28 | BUG | WindowPresetManager.cs | sweep | WP-50-A04 | WindowPresetManager.Save reports every constraint failure as "name already exi...: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-29 | DEAD | WindowLevel.cs | sweep | WP-50-A04 | Unreachable guard in WindowLevel.Map: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A04-30 | BUG | ColourLut.cs, LutFiles.cs | sweep | WP-50-A04 | ColourLuts swallows standard-palette load errors silently and retries (re-read...: bug: fix only if a test reproduces it, else close as not reproduced |
| A04-31 | PERF | ImageTextLayout.cs, DicomImageCanvas.cs | sweep | WP-50-A04 | Image text layout allocates its own measurement cache on every render: speed: close unless on a path WP-20 measured over threshold |

#### A05

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A05-03 | BUG | ReferenceDataManager.cs | sweep | WP-50-A05 | Reference-model rename rewrites Units.Make/Model with no unit audit rows: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-05 | BUG | ReferenceComponents.cs | sweep | WP-50-A05 | RemoveFitted audit text records the component's row id, not its name: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-06 | BUG | ServiceCalls.cs, CalendarTaskRepository.Boards.cs | sweep | WP-50-A05 | "Open work" lookups swallow every SqliteException and report "none": may already be settled by WP-08 (merged): failures that vanish |
| A05-07 | BUG | CalendarTaskRepository.Boards.cs | sweep | WP-50-A05 | Deleting an account silently re-attributes "created by" and "approved by" on a...: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-08 | BUG | EquipmentManager.cs | sweep | WP-50-A05 | Edit paths skip the uniqueness rule that the add paths enforce: may already be settled by WP-04 (merged): access and uniqueness in managers |
| A05-09 | BUG | ClientAccess.cs | sweep | WP-50-A05 | "Is inside the Reports folder" test is a plain string prefix: may already be settled by WP-04 (merged): access and uniqueness in managers |
| A05-10 | BUG | CalendarTaskRepository.Boards.cs | sweep | WP-50-A05 | MoveTask into a Done column treats a negative index as "top", contrary to its ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-11 | BUG | Floorplan.cs | sweep | WP-50-A05 | FloorplanChangeTracker leaks element subscriptions on a collection Reset: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-12 | BUG | User.cs, UserEditorViewModel.cs | sweep | WP-50-A05 | AccessLevels.FromName turns an unknown or blank name into Physicist: bug: fix only if a test reproduces it, else close as not reproduced |
| A05-13 | CONSISTENCY | ReferenceDataManager.cs, ShieldingManager.cs (+4) | fold | WP-62 | Five managers re-implement the null/date/string helpers that Db already provid...: managers re-implementing Db helpers: WP-62 text covers the Db(string?) and Db(object?) variants one by one |
| A05-14 | CONSISTENCY | CalendarTaskRepository.Boards.cs, ServiceCalls.cs (+4) | sweep | WP-50-A05 | Five different ways to tolerate a missing table or column: consistency: close unless the copies already disagree |
| A05-15 | CONSISTENCY | ReferenceData.cs, ReferenceComponents.cs (+1) | sweep | WP-50-A05 | ReferenceModel and ReferenceComponent (and their managers) are near-copies: consistency: close unless the copies already disagree |
| A05-16 | CONSISTENCY | CalendarTaskRepository.cs, CalendarTaskRepository.Boards.cs (+1) | sweep | WP-50-A05 | CalendarTaskRepository repeats the calendar-overlap query and keeps two copies...: consistency: close unless the copies already disagree |
| A05-17 | CONSISTENCY | CalendarTaskRepository.cs, UserManager.cs (+2) | sweep | WP-50-A05 | Assignable-user list duplicates UserManager.GetUsers and disagrees on null acc...: consistency: close unless the copies already disagree |
| A05-18 | CONSISTENCY | ShieldingManager.cs, CalendarTaskRepository.cs | fold | WP-60 | ShieldingManager.EnsureColumn bypasses the Db.HasColumn migration convention...: ShieldingManager.EnsureColumn is named in WP-60 (S17-2, Db.EnsureColumns) |
| A05-19 | CONSISTENCY | User.cs, CalendarTask.cs (+1) | sweep | WP-50-A05 | Small near-duplicate functions that could be one: consistency: close unless the copies already disagree |
| A05-20 | SPAGHETTI | ClientAccess.cs, EquipmentManager.cs (+4) | sweep | WP-50-A05 | Unrelated responsibilities share files and layers: structure: cheap split or close |
| A05-21 | PERF | ReferenceDataManager.cs, ReferenceComponents.cs (+2) | sweep | WP-50-A05 | Get-by-id helpers load and parse the whole table: speed: close unless on a path WP-20 measured over threshold |
| A05-22 | PERF | SiteVisit.cs | sweep | WP-50-A05 | Site visit planning scans all units and issues one query per unit: may already be settled by WP-23 (merged): fewer queries |
| A05-23 | PERF | ShieldingManager.cs | sweep | WP-50-A05 | Design list query pulls the floorplan JSON of every design: speed: close unless on a path WP-20 measured over threshold |
| A05-24 | PERF | CalendarTask.cs, CalendarTaskRepository.cs (+1) | sweep | WP-50-A05 | "Thumbnail" is a full-size decode of the attachment: may already be settled by WP-24 (merged): photos off the UI thread |
| A05-25 | PERF | ShieldingDesign.cs | sweep | WP-50-A05 | ShieldingBarrier conclusions re-run the thickness parser per property read: speed: close unless on a path WP-20 measured over threshold |
| A05-26 | DEAD | CTReport.cs, FluoroscopyReport.cs (+4) | sweep | WP-50-A05 | Six empty "report" placeholder classes: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A05-27 | DEAD | Units.cs, ShieldingReportService.cs | sweep | WP-50-A05 | Units.FacilityName and Units.SubfacilityName are never populated: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A05-28 | DEAD | CalendarTaskRepository.cs, CalendarTests.cs (+8) | sweep | WP-50-A05 | Members only tests reach, an unreachable branch, a stale comment: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A06

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A06-02 | BUG | DraftAutosave.cs, StudyScreenViewModel.Setup.cs (+1) | sweep | WP-50-A06 | DraftAutosave.Save clears the pending value before saving, so a failed autosav...: bug: fix only if a test reproduces it, else close as not reproduced |
| A06-04 | CONSISTENCY | TemplateValidator.cs, LayoutEditor.cs | sweep | WP-50-A06 | Page/style limits and id/colour regexes are literals in two files: may already be settled by WP-34a (merged): PropertyKind / template limits |
| A06-05 | CONSISTENCY | BlockTargets.cs, LayoutEditor.cs (+3) | sweep | WP-50-A06 | The block tree is walked and indexed five different ways: consistency: close unless the copies already disagree |
| A06-06 | CONSISTENCY | LayoutEditor.cs, LayoutJson.cs (+5) | sweep | WP-50-A06 | JSON scalar helpers are re-implemented in six places with different semantics: consistency: close unless the copies already disagree |
| A06-07 | CONSISTENCY | BlockSummaries.cs | sweep | WP-50-A06 | BlockSummaries repeats catalogue defaults that ReportBlock already applies: consistency: close unless the copies already disagree |
| A06-08 | CONSISTENCY | BlockPresets.cs | sweep | WP-50-A06 | BlockPresets.PreferredRegion is a separate switch keyed by preset key: consistency: close unless the copies already disagree |
| A06-09 | PERF | ReportLayout.cs, BlockCatalogue.cs | sweep | WP-50-A06 | Every ReportBlock property read does a linear catalogue scan: speed: close unless on a path WP-20 measured over threshold |
| A06-10 | BUG | ReportTemplateManager.cs | sweep | WP-50-A06 | ReportTemplateManager.CreateDraft checks "no draft yet" outside the transactio...: may already be settled by WP-05 (merged): one transaction per action |
| A06-11 | BUG | SimulatedUnitPhysics.cs | sweep | WP-50-A06 | SimulatedUnitPhysics.FromJson turns members a stored JSON lacks into false ins...: bug: fix only if a test reproduces it, else close as not reproduced |
| A06-12 | DEAD | SimulationManager.cs, SimulationManager.Reconstructions.cs (+1) | needs owner | Q16 | Unused overloads and placeholders in SimulationManager: mostly test-only overloads, but SharedRefusal is a Phase-13 placeholder for study sharing (planned stage): list for user; the overloads can go with their tests once you agree |
| A06-13 | BUG | SimulationManager.Actions.cs, SimulationManager.cs | sweep | WP-50-A06 | Duplicate refuses a study whose saved phantom/unit was deleted, and the guard'...: bug: fix only if a test reproduces it, else close as not reproduced |
| A06-14 | BUG | SimulationManager.Jobs.cs, SimulationManager.Reconstructions.cs | sweep | WP-50-A06 | UndoReconstruction skips a default reconstruction, so the manager can strand a...: bug: fix only if a test reproduces it, else close as not reproduced |

#### A07

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A07-03 | BUG | SuiteTestEvaluator.cs, PageEvaluator.cs | sweep | WP-50-A07 | SuiteTestEvaluator.Evaluate defaults to re-evaluating the pages for this one t...: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-04 | BUG | SuiteDependencyGraph.cs, PageEvaluator.cs (+2) | sweep | WP-50-A07 | Page dependency graph counts row-only count({data...}) references as value dep...: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-05 | BUG | FormulaEvaluator.cs | sweep | WP-50-A07 | Comparison operators use three different tolerances, so </> and <=/>=/= can al...: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-06 | BUG | FormulaEvaluator.cs | sweep | WP-50-A07 | and/or evaluate both sides, so a guard on the left cannot protect the right si...: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-07 | CONSISTENCY | FormulaEvaluator.cs, FormulaMath.cs | sweep | WP-50-A07 | Evaluator has private Min/Max that duplicate FormulaMath.Min/Max, and drop the...: consistency: close unless the copies already disagree |
| A07-08 | CONSISTENCY | FormulaValidator.cs, FormulaEditorModel.cs (+3) | sweep | WP-50-A07 | The same language tables are copied in several places (input properties, row s...: consistency: close unless the copies already disagree |
| A07-09 | CONSISTENCY | SuiteTestEvaluator.cs, PageEvaluator.cs | sweep | WP-50-A07 | The evaluation scope is assembled in three places with different duplicate-han...: consistency: close unless the copies already disagree |
| A07-10 | CONSISTENCY | FormulaParser.cs, FormulaWalker.cs (+1) | sweep | WP-50-A07 | Redundant FormulaParser.Parse overloads and ad hoc regexes: consistency: close unless the copies already disagree |
| A07-11 | DEAD | FormulaGuide.cs, ForEachKinds.cs (+10) | sweep | WP-50-A07 | Members only the tests use, or nothing uses, or unreachable branches: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A07-12 | BUG | ReportDeliveries.cs | sweep | WP-50-A07 | ReportDeliveries swallows every SqliteException and reports "nothing sent": may already be settled by WP-08 (merged): failures that vanish |
| A07-13 | BUG | ReportDeliveries.cs | sweep | WP-50-A07 | MarkSent can move the sent date after an existing acknowledgement date: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-14 | BUG | InstrumentManager.cs | sweep | WP-50-A07 | InstrumentManager.Save silently does nothing for an id that no longer exists; ...: may already be settled by WP-05 (merged): one transaction per action |
| A07-15 | SPAGHETTI | SuiteTestEvaluator.cs, FormulaEditorModel.cs (+5) | sweep | WP-50-A07 | Long order-dependent methods and dense one-line page code: structure: cheap split or close |
| A07-16 | CONSISTENCY | SuiteTestEvaluator.cs, OverrideOpBuilder.cs (+1) | fold | WP-64 | Near-duplicate blocks: min/max limit evaluation, OverrideOpBuilder diff loops,...: "Derive calls Diff" (S01-2) is named in WP-64; this finding is the same OverrideOpBuilder loop |
| A07-17 | BUG | LegacyProtocolMapper.cs, FormulaParser.cs | sweep | WP-50-A07 | Id patterns end in $, which accepts a trailing newline: bug: fix only if a test reproduces it, else close as not reproduced |
| A07-18 | PERF | SuiteTestEvaluator.cs | sweep | WP-50-A07 | Numeric test evaluation builds an outcome for every other test, every time: speed: close unless on a path WP-20 measured over threshold |
| A07-19 | CONSISTENCY | ForEachExpander.cs | sweep | WP-50-A07 | ForEachExpander.Expand rebuilds ResolvedSuite property by property: consistency: close unless the copies already disagree |

#### A08

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A08-02 | BUG | PageRevisions.cs, TestSessionEditorViewModel.Pages.cs | sweep | WP-50-A08 | Page conflict chooser can never show where a version came from: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-03 | DEAD | ReleaseBundle.cs | needs owner | Q16 | ReleaseBundle.Export never fills notices; its doc says the opposite of what th...: product choice: implement the documented "notices" for left-out pictures or remove the parameter |
| A08-04 | CONSISTENCY | PageCopier.cs, PageDemoData.cs (+7) | sweep | WP-50-A08 | Open-table defaults (Start 3, MaxRows 50) and the row-count rule are hard-code...: consistency: close unless the copies already disagree |
| A08-05 | DEAD | PageClipboard.cs, PageRowRule.cs | sweep | WP-50-A08 | PagePasteResult.DisplayedRows is computed but never read, and disagrees with P...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A08-06 | CONSISTENCY | SuiteDefinition.cs, SuiteResolver.cs (+5) | fold | WP-63 | The same helpers and settings are re-declared in many classes: the whitespace Norm copies (SuiteResolver, SuiteValidator, PageClipboard, SuiteDiff.NormItem) are WP-63 text helpers (S12-16) |
| A08-07 | CONSISTENCY | SuiteJson.Images.cs, SuiteManager.cs | sweep | WP-50-A08 | Two walkers for "the step images of a definition" that treat case and slashes ...: consistency: close unless the copies already disagree |
| A08-08 | DEAD | SuiteDefinition.cs | sweep | WP-50-A08 | SuiteDefinition.Hash duplicates SuiteJson.ComputeHash and is used only by a te...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A08-09 | CONSISTENCY | UnitAttributeReader.cs | sweep | WP-50-A08 | UnitAttributeReader.FromSnapshot re-implements FromNode: consistency: close unless the copies already disagree |
| A08-11 | BUG | ReleaseManager.cs | sweep | WP-50-A08 | Practice default can be set to a release that was retired a moment earlier: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-12 | PERF | ReleaseBundle.cs | sweep | WP-50-A08 | ReleaseBundle.Status queries per template and re-hashes drafts on every call: speed: close unless on a path WP-20 measured over threshold |
| A08-13 | BUG | SuiteValidator.cs | sweep | WP-50-A08 | Condition-read warning W507 looks at fewer formulas than S427 and W513 do: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-14 | SPAGHETTI | SuiteValidator.cs, SuiteResolver.cs | fold | WP-64 | Page validation is one 100-line method with unreadable compound conditions; er...: MergePageObject / ApplyPages string errors are the page-patch code WP-64 puts on one schema table (SuiteResolver) |
| A08-15 | CONSISTENCY | SuiteDiff.cs, ReleaseDiff.cs (+1) | sweep | WP-50-A08 | Repeated group-by-id dictionaries, copy-pasted diff methods and parallel switc...: consistency: close unless the copies already disagree |
| A08-16 | DEAD | SuiteValidator.cs, SuiteProblem.cs (+3) | sweep | WP-50-A08 | Comments that no longer match the code: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A08-17 | BUG | TestLibrary.cs | sweep | WP-50-A08 | One unreadable library row makes the whole Test Library list/Get fail: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-18 | BUG | TestLibrary.cs | sweep | WP-50-A08 | Library modality is trimmed but not normalised, and matched case-sensitively: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-19 | PERF | PageRowRule.cs, InputPageViewModel.cs (+1) | sweep | WP-50-A08 | PageRowRule.HighestStoredPosition parses every key twice and is run per table ...: speed: close unless on a path WP-20 measured over threshold |
| A08-20 | BUG | SuiteJson.cs, ReleaseBundle.cs | sweep | WP-50-A08 | The canonical writer keeps strings that the strict reader trims, so a hash may...: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-21 | CONSISTENCY | SuiteManager.cs, ReleaseManager.cs | sweep | WP-50-A08 | Duplicated Read<T> wrapper and whole-table scans to find one suite: consistency: close unless the copies already disagree |
| A08-22 | BUG | SuiteValidator.cs, PageKeys.cs | sweep | WP-50-A08 | Id regexes use $, so an id ending in a newline passes validation and then thro...: bug: fix only if a test reproduces it, else close as not reproduced |
| A08-23 | SPAGHETTI | ReleaseManager.cs | sweep | WP-50-A08 | ReleaseManager mixes storage, release lifecycle, pins, notices, coverage and t...: structure: cheap split or close |
| A08-24 | PERF | SuiteManager.cs, SuiteListViewModel.cs (+3) | sweep | WP-50-A08 | Import stores pictures through a synchronous wait on an async method, and the ...: speed: close unless on a path WP-20 measured over threshold |
| A08-25 | BUG | PageClipboard.cs | sweep | WP-50-A08 | Paste report counters can be wrong: bug: fix only if a test reproduces it, else close as not reproduced |

#### A09

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A09-04 | BUG | BackupJob.cs, SqliteRowStore.cs | sweep | WP-50-A09 | Backup file name has only millisecond resolution; two runs in the same millise...: may already be settled by WP-12 (merged): sync back-off and backup job |
| A09-05 | BUG | TokenService.cs | sweep | WP-50-A09 | TokenService.Refresh reads then writes in a deferred transaction, so a concurr...: may already be settled by WP-12 (merged): sync back-off and backup job |
| A09-06 | BUG | PasswordHasher.cs, SyncOptions.cs | sweep | WP-50-A09 | PasswordHasher.Hash accepts an iteration count that Verify later rejects as co...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-07 | BUG | AccessLogMiddleware.cs, AccessLogStore.cs | sweep | WP-50-A09 | Access-log write in finally can mask the real response and blocks the request ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-08 | BUG | TestProtocol.cs, TestProtocolService.cs | sweep | WP-50-A09 | A protocol file with a JSON null list crashes Validate() with an uncaught Null...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-09 | BUG | TestSession.cs, TestManager.cs | sweep | WP-50-A09 | Test date is written to the audit trail with the current culture: may already be settled by WP-07 (merged): typed numbers and culture |
| A09-10 | PERF | TestManager.cs | sweep | WP-50-A09 | Every session read or save re-probes the schema with several PRAGMA table_info...: speed: close unless on a path WP-20 measured over threshold |
| A09-11 | SPAGHETTI | TestManager.cs | sweep | WP-50-A09 | SaveSession is a 125-line method with three hand-synchronised column lists: structure: cheap split or close |
| A09-12 | BUG | TestManager.cs | sweep | WP-50-A09 | SaveSession with a stale session id inserts orphan results; stored row is read...: may already be settled by WP-05 (merged): one transaction per action |
| A09-13 | BUG | TestManager.cs, TestIssues.cs | sweep | WP-50-A09 | Deleting a session erases its issues without audit entries, and LinkRetest byp...: may already be settled by WP-04 (merged): access and uniqueness in managers |
| A09-14 | CONSISTENCY | TestSchedule.cs, UnitWork.cs | sweep | WP-50-A09 | Two copies of "open calendar task" lookup, one name-based and one unit-id base...: consistency: close unless the copies already disagree |
| A09-15 | DEAD | TestSchedule.cs, TestSessionFactory.cs (+1) | sweep | WP-50-A09 | Unused members in Models/Testing: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A09-16 | DEAD | AccessLevel.cs, AccountStore.cs (+5) | needs owner | Q16 | Sync service scaffolding with no production caller: sync service scaffolding (Stage 2b is planned): list for user |
| A09-17 | BUG | Program.cs, StrengthTableGenerator.Fit.cs | sweep | WP-50-A09 | IrStrengthCal's CLI does not catch InvalidOperationException, which the genera...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-18 | CONSISTENCY | Program.cs, TableGenerator.cs | sweep | WP-50-A09 | The three generator tools each carry a copy of the argument parser and the wri...: consistency: close unless the copies already disagree |
| A09-19 | BUG | Program.cs | sweep | WP-50-A09 | FormFactorGen tags every output with a fixed source/commit string and silently...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-20 | BUG | StrengthTableGenerator.cs, StrengthTableGenerator.Fit.cs | sweep | WP-50-A09 | IrStrengthCal numeric edge cases: Round with tiny values, RatioOnCurve with eq...: bug: fix only if a test reproduces it, else close as not reproduced |
| A09-21 | PERF | TokenService.cs, SqliteDatabase.cs | sweep | WP-50-A09 | Device lookups and revocation do more work than needed; auth tables lack index...: speed: close unless on a path WP-20 measured over threshold |

#### A10

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A10-03 | BUG | DeviceFactory.cs, DeviceProbe.cs | sweep | WP-50-A10 | The first-run crash sentinel is left behind when the app exits during a long f...: bug: fix only if a test reproduces it, else close as not reproduced |
| A10-04 | BUG | GpuOperator.cs, AnalyticProjectorGpu.cs (+2) | sweep | WP-50-A10 | A GPU call that fails part-way reports progress from 0 again when the CPU twin...: bug: fix only if a test reproduces it, else close as not reproduced |
| A10-05 | BUG | StageResultFormat.cs, DiskStageCache.cs | sweep | WP-50-A10 | StageResultFormat bounds element counts by 2^31 instead of the payload, and ve...: bug: fix only if a test reproduces it, else close as not reproduced |
| A10-06 | BUG | Transform3.cs | sweep | WP-50-A10 | Transform3.FromAxisAngle with a zero axis returns a scaled identity that is no...: bug: fix only if a test reproduces it, else close as not reproduced |
| A10-07 | BUG | VoxelGridGeometry.cs | sweep | WP-50-A10 | VoxelGridGeometry.Covering silently yields a wrong grid for an empty, non-fini...: bug: fix only if a test reproduces it, else close as not reproduced |
| A10-10 | PERF | TransportGpu.cs, AnalyticProjectorGpu.cs | sweep | WP-50-A10 | The GPU twins build their (large) inputs before checking that the GPU is usabl...: speed: close unless on a path WP-20 measured over threshold |
| A10-11 | PERF | DeviceDawn.cs, BackprojectorGpu.cs | sweep | WP-50-A10 | Read-backs make two or three extra full-size copies: speed: close unless on a path WP-20 measured over threshold |
| A10-12 | PERF | DeviceDawn.cs | sweep | WP-50-A10 | A new bind group and entries array is created for every dispatch and never reu...: speed: close unless on a path WP-20 measured over threshold |
| A10-13 | PERF | DeviceDawn.cs, ShaderSource.cs (+2) | sweep | WP-50-A10 | Every entry point recompiles the whole shader module, and the shader text is r...: speed: close unless on a path WP-20 measured over threshold |
| A10-14 | PERF | PhantomRasterizer.cs | sweep | WP-50-A10 | RowCandidates copies its candidate list for every voxel row: speed: close unless on a path WP-20 measured over threshold |
| A10-15 | PERF | OsimReader.cs, OsimWriter.cs (+1) | sweep | WP-50-A10 | .osim read and write convert one float at a time, while the stage file format ...: speed: close unless on a path WP-20 measured over threshold |
| A10-16 | CONSISTENCY | ParallelJosephProjectorGpu.cs, AnalyticProjectorGpu.cs (+3) | sweep | WP-50-A10 | Compiled pipelines are cached in three different ways and never released: consistency: close unless the copies already disagree |
| A10-17 | CONSISTENCY | AnalyticProjectorGpu.cs, OsSartGpu.cs (+3) | sweep | WP-50-A10 | The submit-time governor and the slab-sizing rule are written four times with ...: consistency: close unless the copies already disagree |
| A10-18 | CONSISTENCY | AnalyticProjectorGpu.Tables.cs, ParallelJosephProjectorGpu.cs (+6) | sweep | WP-50-A10 | Small helpers and tolerances are duplicated between files: consistency: close unless the copies already disagree |
| A10-19 | CONSISTENCY | TransportGpu.Tables.cs, TransportGpu.Batches.cs (+3) | sweep | WP-50-A10 | Layout constants mirrored between C# and WGSL are only checked in one place: consistency: close unless the copies already disagree |
| A10-20 | SPAGHETTI | TransportGpu.Tables.cs, OsSartGpu.cs (+1) | sweep | WP-50-A10 | Three setup methods are 85-110 lines doing several unrelated jobs: structure: cheap split or close |
| A10-21 | DEAD | AnalyticProjectorGpu.Tables.cs, VoxelGrid.cs, MaterialMixing.cs (+5, grouped) | needs owner | Q16 | Members with no production caller or reader: simulation GPU / physics members with no production caller (planned steps): list for user |

#### A11

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A11-05 | BUG | AcrCtMetrics.cs, GroundTruthTabViewModel.cs | sweep | WP-50-A11 | "Central row only" note on the wire-width metric is driven by a caller flag th...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-06 | PERF | BarPatternMeasure.cs | sweep | WP-50-A11 | Bar-pattern measurement recomputes the Hann window and trigonometry inside a 9...: speed: close unless on a path WP-20 measured over threshold |
| A11-07 | BUG | CtdiPhantoms.cs, Dose.cs (+1) | sweep | WP-50-A11 | CTDI hole named "12" sits at the display bottom (6 o'clock); frame mix-up betw...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-08 | BUG | GeneratorCommon.cs, GeneratorParameters.cs (+1) | sweep | WP-50-A11 | Two different floats can produce the same generated region id; the form accept...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-09 | BUG | ParametricPhantoms.cs, CtdiPhantoms.cs | sweep | WP-50-A11 | Cylinder-phantom hole diameter range allows a hole that breaks through the PMM...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-10 | BUG | SimulationJson.cs, SimulatedUnitDefinition.cs | sweep | WP-50-A11 | SimulationJson.CheckSchemaVersion leaks JsonException and InvalidOperationExce...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-11 | PERF | CtAcquisitionPipeline.cs, CtAcquisitionPipeline.Scatter.cs | sweep | WP-50-A11 | Per-run hashing and phantom compilation repeated several times: speed: close unless on a path WP-20 measured over threshold |
| A11-12 | CONSISTENCY | CtAcquisitionPipeline.ReconKernel.cs, CtAcquisitionPipeline.cs (+1) | sweep | WP-50-A11 | OS-SART reconstruct and HU-calibration keys include a reconstruction kernel th...: consistency: close unless the copies already disagree |
| A11-13 | CONSISTENCY | CrossSectionFormat.cs, ScatteringFactorFormat.cs | sweep | WP-50-A11 | Binary table container read/write code duplicated between xcom.bin and scatter...: consistency: close unless the copies already disagree |
| A11-14 | DEAD | ScatteringFactorTables.cs, Sources.cs (+1) | needs owner | Q16 | Unreferenced members in Reference: simulation reference-data members with no caller: physics, list for user |
| A11-15 | BUG | SliceWidthMeasure.cs | sweep | WP-50-A11 | Slice-width measure reports "0 wires / 0.0 mm" instead of "not measurable" whe...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-16 | BUG | AcrCtMetrics.cs | sweep | WP-50-A11 | SameGrid ignores slice z and first-pixel origin, yet reference slices are addr...: bug: fix only if a test reproduces it, else close as not reproduced |
| A11-17 | CONSISTENCY | AcrCt464.cs | sweep | WP-50-A11 | Module-1 insert angles are literal degrees while every other module uses Clock...: consistency: close unless the copies already disagree |
| A11-18 | CONSISTENCY | LowContrastDetectability.cs | sweep | WP-50-A11 | Low-contrast d' swallows every ArgumentException of the TTF as "no contrast" a...: consistency: close unless the copies already disagree |

#### A12

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A12-01 | PERF | AnalyticProjector.Basis.cs | sweep | WP-50-A12 | Basis grid sizes recomputed with Math.Round on every sub-ray: speed: close unless on a path WP-20 measured over threshold |
| A12-02 | BUG | Dose.cs | sweep | WP-50-A12 | FreeInAir passes the hole DIAMETER where Source expects an object RADIUS: bug: fix only if a test reproduces it, else close as not reproduced |
| A12-03 | BUG | CtdiTable.cs | sweep | WP-50-A12 | CTDI table cache key omits several DoseSimulationOptions fields: bug: fix only if a test reproduces it, else close as not reproduced |
| A12-04 | CONSISTENCY | Dose.cs, DetectorQuanta.cs | sweep | WP-50-A12 | keV/g to mGy constant defined twice: consistency: close unless the copies already disagree |
| A12-05 | BUG | CtdiTable.cs | sweep | WP-50-A12 | Directory CTDI cache: Put can lose an expensive result, shared .tmp name: bug: fix only if a test reproduces it, else close as not reproduced |
| A12-06 | PERF | DetectorQuanta.cs, Detector.cs (+1) | sweep | WP-50-A12 | Detector response computed twice per energy; CtNumberFit recomputes water mu f...: speed: close unless on a path WP-20 measured over threshold |
| A12-07 | PERF | ImageForwardProjector.cs | sweep | WP-50-A12 | ImageForwardProjector recomputes the source position (cos/sin) for every chann...: speed: close unless on a path WP-20 measured over threshold |
| A12-08 | CONSISTENCY | ProjectorSpectrum.cs | sweep | WP-50-A12 | ProjectorSpectrum.EnergyIntegrating and Detected are two copies of the same ke...: consistency: close unless the copies already disagree |
| A12-09 | CONSISTENCY | HuCalibration.cs, CtNumberReference.cs (+12) | sweep | WP-50-A12 | 1000.0 (HU scale) and mm-per-cm constants redefined in many files: consistency: close unless the copies already disagree |
| A12-10 | CONSISTENCY | IrStrengthCalibration.Solve.cs | sweep | WP-50-A12 | Bracket/bisect/interpolate loop copy-pasted between Solve and WaterCheck: consistency: close unless the copies already disagree |
| A12-11 | CONSISTENCY | IrStrengthCalibration.Admire.cs, IrStrengthCalibration.Solve.cs | sweep | WP-50-A12 | Duplicated noise-probe helpers (Fbp helper, ROI/ratio code) and hard-coded kap...: consistency: close unless the copies already disagree |
| A12-12 | PERF | JosephResponse.cs | sweep | WP-50-A12 | JosephResponse cache is unbounded, keyed by the raw pixel size, and GetOrAdd c...: speed: close unless on a path WP-20 measured over threshold |
| A12-13 | BUG | KernelScatter.cs | sweep | WP-50-A12 | Scatter kernel cache: narrow exception filter and shared .tmp name (same patte...: bug: fix only if a test reproduces it, else close as not reproduced |
| A12-14 | CONSISTENCY | CtdiTable.cs, KernelScatter.cs | sweep | WP-50-A12 | Two near-identical cache implementations (CTDI tables and scatter kernel table...: consistency: close unless the copies already disagree |
| A12-15 | PERF | KernelScatter.Generate.cs, KernelScatter.Estimate.cs | sweep | WP-50-A12 | Water-projection tables built twice in Generate; EstimateView recomputes thick...: speed: close unless on a path WP-20 measured over threshold |
| A12-16 | CONSISTENCY | KernelScatter.Estimate.cs | fold | WP-60 | EstimateView uses an unconfigured Parallel.For while every other parallel loop...: unconfigured Parallel.For in KernelScatter.Estimate: WP-60 gives every simulation parallel loop one thread-count helper |
| A12-17 | CONSISTENCY | Noise.cs, NoiseVarianceMap.cs | sweep | WP-50-A12 | Noise preamble (validation + per-channel incident/air quanta) duplicated betwe...: consistency: close unless the copies already disagree |
| A12-18 | PERF | NoiseVarianceMap.cs | fold | WP-60 | NoiseMapPlan.Slice allocates a fresh Workspace (about 5 x 2 FFT-length arrays ...: Parallel.For with its own ParallelOptions in NoiseVarianceMap.cs is one of the 17 WP-60 thread-count sites |
| A12-19 | DEAD | NoiseVarianceMap.cs | sweep | WP-50-A12 | NoiseMapPlan.Slice doc says it "adds" the slice but it overwrites: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A12-20 | CONSISTENCY | OsSartProjector.cs | sweep | WP-50-A12 | ForwardView and BackView re-derive the line parameters that ViewLine returns...: consistency: close unless the copies already disagree |
| A12-21 | CONSISTENCY | KernelCalibrator.cs | sweep | WP-50-A12 | Scan-then-bisect search written three times in KernelCalibrator: consistency: close unless the copies already disagree |
| A12-22 | PERF | PixelLimitedKernel.cs | sweep | WP-50-A12 | PixelLimitedKernel.For repeats a 2000-sample search on every call: speed: close unless on a path WP-20 measured over threshold |
| A12-23 | PERF | OsSart.cs | sweep | WP-50-A12 | OS-SART recomputes c.Max() per subset, iteration and slice: speed: close unless on a path WP-20 measured over threshold |
| A12-24 | DEAD | IKernel.cs | needs owner | Q16 | IterativeKernel.FormulaWindowGain is used only by a test: public physics member used only by a test: physics, list for user |

#### A13

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A13-04 | BUG | SupportGrid.cs | sweep | WP-50-A13 | SliceNoiseVariance divides before validating its divisor: bug: fix only if a test reproduces it, else close as not reproduced |
| A13-05 | BUG | SiemensStyleIr.cs | sweep | WP-50-A13 | SiemensStyleIrSettings.KeyText always embeds the built-in strength table, but ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A13-06 | BUG | TungstenSpectra.cs | sweep | WP-50-A13 | TungstenSpectra.Parse documents InvalidDataException but non-numeric cells thr...: bug: fix only if a test reproduces it, else close as not reproduced |
| A13-07 | DEAD | SizeDose.cs | fold | WP-61 | SizeDose.cs (SSDE and water-equivalent diameter) has no production caller: SizeDose.cs is named in WP-61 (moved to the test support folder unchanged, not deleted) |
| A13-08 | DEAD | TransportMaterial.cs, DoseTally.cs, ScatterCorrection.cs (+7, grouped) | needs owner | Q16 | Members with no (or test-only) callers: physics members with no or test-only callers: list for user |
| A13-09 | CONSISTENCY | XraySpectrum.cs, SizeDose.cs, FbpKernel.cs (+14, grouped) | sweep | WP-50-A13 | Same MmPerCm = 10.0 constant defined in seventeen places: consistency: close unless the copies already disagree |
| A13-10 | CONSISTENCY | TransportMaterial.cs, DoseTally.cs (+1) | sweep | WP-50-A13 | Three copies of "linear lookup on the 0.25 keV transport grid" with different ...: consistency: close unless the copies already disagree |
| A13-11 | CONSISTENCY | CtScatterSimulation.Kernel.cs, CtScatterSimulation.cs | sweep | WP-50-A13 | CtScatterSimulation.Kernel repeats Run's per-view setup and the transmission f...: consistency: close unless the copies already disagree |
| A13-12 | CONSISTENCY | SupportGrid.cs, SiemensStyleIr.Admire.cs (+1) | sweep | WP-50-A13 | SupportGrid.ReconstructAdmireMu takes cancellationToken before progress, the n...: consistency: close unless the copies already disagree |
| A13-13 | PERF | SiemensStyleIr.Kernel.cs, SiemensStyleIr.cs (+3) | sweep | WP-50-A13 | The engine's pixel-limited kernel window is rebuilt several times per reconstr...: speed: close unless on a path WP-20 measured over threshold |
| A13-14 | PERF | ScatterCorrection.cs | sweep | WP-50-A13 | Scatter correction estimates coarse views one after another although paralleli...: speed: close unless on a path WP-20 measured over threshold |
| A13-15 | PERF | CtScatterSimulation.cs, ScatterSmoothing.cs | sweep | WP-50-A13 | Stopping-rule sigma ladder recomputes smoothing and the full noise proxy for e...: speed: close unless on a path WP-20 measured over threshold |
| A13-16 | PERF | SpectralQuadrature.cs | sweep | WP-50-A13 | Spectral quadrature node-count check recomputes the full-grid reference integr...: speed: close unless on a path WP-20 measured over threshold |
| A13-17 | PERF | TransportGrid.cs | sweep | WP-50-A13 | TransportGrid.FromPhantom makes one composition per mixed voxel (no dedupe) an...: speed: close unless on a path WP-20 measured over threshold |
| A13-18 | PERF | TransportGrid.cs, MonteCarloScatter.History.cs (+1) | sweep | WP-50-A13 | Hot-loop material lookup goes through IReadOnlyList<TransportMaterial>: speed: close unless on a path WP-20 measured over threshold |
| A13-19 | PERF | XraySpectrum.cs | fold | WP-61 | HVL helpers recompute kerma weights and attenuation tables per bisection call: XraySpectrum HVL helpers belong to the HVL group WP-61 moves to the tests; the speed point is moot after the move |
| A13-20 | CONSISTENCY | SubRayPattern.cs, AnalyticProjector.cs (+1) | sweep | WP-50-A13 | SubRayPattern ctor parameter is named for the channel pitch but callers pass t...: consistency: close unless the copies already disagree |
| A13-21 | DEAD | FilterMaterials.cs, XraySpectrum.cs | sweep | WP-50-A13 | Stale doc comments name only aluminium and copper: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A14

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A14-03 | CONSISTENCY | ChartStyle.cs, DashboardViewModel.cs | sweep | WP-50-A14 | ChartStyle: unused palette/colour members and a second, private copy of the se...: consistency: close unless the copies already disagree |
| A14-04 | CONSISTENCY | CtShieldingCalculator.cs | sweep | WP-50-A14 | CtShieldingCalculator repeats the weekly-kerma formula and hard-codes the cons...: consistency: close unless the copies already disagree |
| A14-05 | BUG | AssetBackupService.cs, ContentImageStore.cs | sweep | WP-50-A14 | Asset backup copies in-flight .tmp files of ContentImageStore and never remove...: bug: fix only if a test reproduces it, else close as not reproduced |
| A14-06 | DEAD | DemoDataService.cs | sweep | WP-50-A14 | Orphaned XML doc on MakeInputs (two stacked summaries; the first documents not...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A14-07 | CONSISTENCY | DemoDataService.cs, DemoDataService.Records.cs | sweep | WP-50-A14 | DemoDataService.Remove deletes in many separate autocommit statements; a failu...: consistency: close unless the copies already disagree |
| A14-08 | CONSISTENCY | DemoDataService.Shielding.cs, ShieldingReportService.cs (+2) | sweep | WP-50-A14 | Barrier-input construction for the three shielding calculators is copy-pasted ...: consistency: close unless the copies already disagree |
| A14-09 | BUG | DoseReportService.cs | needs owner | owner | Dose report PDF prints stored results beside steps recalculated from today's w...: product decision: dose report shows stored results beside recalculated steps; choose recalculated, stored or warn |
| A14-10 | CONSISTENCY | DoseReportService.cs, ShieldingReportService.cs (+2) | sweep | WP-50-A14 | Report colours and header constants are repeated in four report files, and Dos...: consistency: close unless the copies already disagree |
| A14-11 | PERF | DocumentReaders.cs, DrawingImportViewModel.cs | sweep | WP-50-A14 | Drawing import parses the same PDF three times (and twice per page render): speed: close unless on a path WP-20 measured over threshold |
| A14-13 | BUG | ContentImageStore.cs | sweep | WP-50-A14 | ContentImageStore ignores EXIF orientation, so phone photos are stored rotated...: bug: fix only if a test reproduces it, else close as not reproduced |
| A14-14 | CONSISTENCY | ExportService.cs, ImageService.cs (+1) | sweep | WP-50-A14 | Three different ways to find a window for pickers/launchers (one falls back to...: consistency: close unless the copies already disagree |
| A14-16 | DEAD | MeterImport.cs | sweep | WP-50-A14 | MeterImport.Apply(TestSession, ...) has only test callers and duplicates (wors...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A14-19 | SPAGHETTI | PageCsvRows.cs | sweep | WP-50-A14 | Services/PageCsvRows depends on view models, against the layering PhotoLoader ...: structure: cheap split or close |
| A14-20 | BUG | ReportLetterhead.cs | sweep | WP-50-A14 | ReportLetterhead caches a QuestPDF Image it never disposes, and the record's e...: bug: fix only if a test reproduces it, else close as not reproduced |
| A14-23 | CONSISTENCY | ShieldingConstants.cs, CtShieldingCalculator.cs (+2) | sweep | WP-50-A14 | The "failed barrier result" factory and the common input checks are copy-paste...: consistency: close unless the copies already disagree |
| A14-24 | PERF | ShieldingConstants.cs, RadionuclideData.cs | sweep | WP-50-A14 | Multi-source barrier calculation runs the whole calculation (fit, thickness, l...: speed: close unless on a path WP-20 measured over threshold |
| A14-25 | DEAD | RadionuclideData.cs | needs owner | Q16 | Unused members in the radionuclide and shielding-constants services: radionuclide / shielding-constants members; DoseRateConstantSource is a product choice (print it or delete it): list for user |
| A14-26 | SPAGHETTI | ShieldingReportService.cs | sweep | WP-50-A14 | ShieldingReportService switches on the design method (outside / NM / CT / radi...: structure: cheap split or close |
| A14-27 | BUG | ShieldingReportService.cs | sweep | WP-50-A14 | CreateData never disposes the bitmaps it loads (large imported drawings stay i...: bug: fix only if a test reproduces it, else close as not reproduced |
| A14-28 | CONSISTENCY | ShieldingReportService.cs, TestReportService.cs (+2) | sweep | WP-50-A14 | QuestPDF licence/glyph configuration is repeated in three report services, and...: consistency: close unless the copies already disagree |
| A14-29 | BUG | ShieldingReportService.cs | needs owner | owner | Reprinting an approved shielding design recalculates from today's constants, w...: product decision: print the stored values and flag a mismatch, or stamp the data version at approval |
| A14-30 | DEAD | BackupService.cs, AssetBackupService.cs | sweep | WP-50-A14 | Stale comments about what backups include: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A15

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A15-03 | CONSISTENCY | TestReportService.cs, ShieldingVerificationReportService.cs (+1) | sweep | WP-50-A15 | QuestPDF licence and glyph settings configured in three different ways: consistency: close unless the copies already disagree |
| A15-04 | CONSISTENCY | ShieldingVerificationCalculator.cs, SurveyPlanner.cs (+1) | sweep | WP-50-A15 | Decay-corrected activity computed twice, and three different number formatters...: consistency: close unless the copies already disagree |
| A15-05 | CONSISTENCY | ThicknessParser.cs, ShieldingVerificationCalculator.cs (+2) | sweep | WP-50-A15 | "Is this lead" tested three different ways: consistency: close unless the copies already disagree |
| A15-06 | BUG | ShieldingVerificationReportService.cs | sweep | WP-50-A15 | Verification report prints date-only fields with a time and omits the referenc...: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-07 | BUG | UiScaleService.cs | sweep | WP-50-A15 | UiScaleService.EnvironmentOverridesScale is true for an unusable OLYMPUS_UI_SC...: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-08 | BUG | StartupTasks.cs | sweep | WP-50-A15 | Start-up asset backup is fire-and-forget and only catches IO exceptions: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-09 | BUG | ThemeService.cs | sweep | WP-50-A15 | One unreadable user theme file stops all later user themes loading: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-10 | BUG | VerificationPhotoStore.cs, ShieldingVerificationManager.cs | sweep | WP-50-A15 | Staged verification photo is moved before its new path is persisted: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-11 | DEAD | DicomHeader.cs, DicomTagMap.cs | sweep | WP-50-A15 | DicomHeader.Dlp and DicomHeader.Kar are never set or read: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A15-12 | BUG | DicomAnonymiser.cs | sweep | WP-50-A15 | De-identification leftover check ignores name parts shorter than 3 characters: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-15 | PERF | DicomSeriesLoader.cs, SeriesPreloader.cs | sweep | WP-50-A15 | Preload hand-off calls FrameAt per frame, which walks the slice list each time...: speed: close unless on a path WP-20 measured over threshold |
| A15-16 | BUG | DicomSetup.cs | sweep | WP-50-A15 | DicomSetup double-checked lock reads a non-volatile flag: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-17 | PERF | DicomPixelLoader.cs | sweep | WP-50-A15 | fo-dicom fallback decodes greyscale pixel by pixel with division and modulo pe...: speed: close unless on a path WP-20 measured over threshold |
| A15-18 | CONSISTENCY | DicomFileReader.cs, TechniqueFormat.cs (+1) | sweep | WP-50-A15 | Technique names, tags, units and captions live in four parallel tables keyed b...: consistency: close unless the copies already disagree |
| A15-19 | BUG | FastHeaderReader.cs, SimulationMarkers.cs | sweep | WP-50-A15 | Fast reader's simulation check on a Contributing Equipment Sequence is case-se...: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-21 | PERF | ReportImages.cs | sweep | WP-50-A15 | Every report rescans the whole series folder to render a few key images: speed: close unless on a path WP-20 measured over threshold |
| A15-22 | BUG | SeriesSaver.cs | sweep | WP-50-A15 | Image-save staging folders left by a crash are never cleaned up: bug: fix only if a test reproduces it, else close as not reproduced |
| A15-23 | SPAGHETTI | SyntheticDicom.cs | fold | WP-61 | Test-only DICOM builders ship in the application assembly: SyntheticDicom test-only builders: WP-61 moves the synthetic DICOM builders out of the app (not CtSlice) |
| A15-24 | BUG | FastHeaderReader.cs, DicomFileReader.cs | sweep | WP-50-A15 | Fast header reader swallows a shorter list of exceptions than the fo-dicom pat...: bug: fix only if a test reproduces it, else close as not reproduced |

#### A16

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A16-01 | BUG | PageMap.cs, PageOverflow.cs | sweep | WP-50-A16 | PageMap.From drops the "page break before" mark when an unmarked block sits be...: bug: fix only if a test reproduces it, else close as not reproduced |
| A16-02 | CONSISTENCY | ReportStyle.cs, TableBlocks.cs (+1) | sweep | WP-50-A16 | Page geometry (paper size, orientation, margin clamp) is worked out three diff...: consistency: close unless the copies already disagree |
| A16-03 | CONSISTENCY | LayoutBlocks.cs, TableBlocks.cs | sweep | WP-50-A16 | Formula/work picture drawing is duplicated between the formula block and the r...: consistency: close unless the copies already disagree |
| A16-04 | DEAD | ReportContextBuilder.cs, ReportContext.cs (+1) | sweep | WP-50-A16 | ReportFollowUp.DueDate is always null, so the due-date branch of the follow-up...: re-filed as a P3 bug (WP-50 text): the due-date branch never runs; fill it from the issue or drop it |
| A16-05 | DEAD | ReportRenderer.cs, TableBlocks.cs | sweep | WP-50-A16 | No-op try/catch { throw; } and a pass-through StatusText: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A16-06 | PERF | ReportContextBuilder.cs, TestReportService.cs | sweep | WP-50-A16 | The suite assignment is resolved twice per report: speed: close unless on a path WP-20 measured over threshold |
| A16-07 | PERF | ReportContextBuilder.cs | sweep | WP-50-A16 | Formula and shown-work pictures are typeset for every suite test in range, whe...: speed: close unless on a path WP-20 measured over threshold |
| A16-08 | PERF | ReportRenderer.cs | sweep | WP-50-A16 | when conditions rebuild the formula scope and are evaluated again in the probi...: speed: close unless on a path WP-20 measured over threshold |
| A16-11 | BUG | SimulationJobs.Acquisition.cs, SimulationJobs.Reconstruction.cs | sweep | WP-50-A16 | A failure after the rows commit can leave a Complete study whose files were di...: bug: fix only if a test reproduces it, else close as not reproduced |
| A16-12 | BUG | SimulationJobs.Acquisition.cs, SimulationEstimates.cs | sweep | WP-50-A16 | The free-disk-space estimate ignores ADMIRE-style sub-slices that the raw data...: bug: fix only if a test reproduces it, else close as not reproduced |
| A16-13 | BUG | SimulationEstimates.cs | sweep | WP-50-A16 | A failed benchmark is saved as if it were a measurement and never repeated: bug: fix only if a test reproduces it, else close as not reproduced |
| A16-14 | PERF | SimulationDoseTables.cs, StudyScreenViewModel.Dose.cs | sweep | WP-50-A16 | The instant CTDIvol recomputes the same cache keys and re-reads the tables fro...: speed: close unless on a path WP-20 measured over threshold |
| A16-15 | PERF | SimulationStore.cs | sweep | WP-50-A16 | QuotaWarning walks the whole simulation cache three times: speed: close unless on a path WP-20 measured over threshold |
| A16-16 | BUG | ComputeSetup.cs, DiskStageCache.cs | sweep | WP-50-A16 | The compute probe and the stage cache writer catch too narrow a set of excepti...: bug: fix only if a test reproduces it, else close as not reproduced |
| A16-17 | BUG | PhantomMaterialOverrides.cs | sweep | WP-50-A16 | A hand-edited phantom-materials.json with JSON nulls crashes instead of being ...: file belongs to WP-08b (not built by default), so never folded; the sweep fixes the null crash on its own if a test reproduces it |
| A16-18 | CONSISTENCY | SimulationThumbnails.cs, SimulationThumbnails.Slices.cs | sweep | WP-50-A16 | The phantom slice sampler is copied for the axial and the coronal/sagittal pla...: consistency: close unless the copies already disagree |
| A16-19 | PERF | SimulationDoseTables.cs | sweep | WP-50-A16 | GridKvs rebuilds the kV grid and copies it to a list on every call: speed: close unless on a path WP-20 measured over threshold |

#### A17

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A17-02 | PERF | AdminViewModel.cs, AdminViewModel.Backups.cs (+1) | sweep | WP-50-A17 | Admin Refresh() re-walks the asset folders and reloads backup settings after e...: speed: close unless on a path WP-20 measured over threshold |
| A17-03 | PERF | AdminViewModel.cs, AdminViewModel.Backups.cs | sweep | WP-50-A17 | Database backup and restore run synchronously on the UI thread: speed: close unless on a path WP-20 measured over threshold |
| A17-04 | CONSISTENCY | AdminViewModel.DemoData.cs, AdminViewModel.cs | sweep | WP-50-A17 | Backup helpers live in the demo-data partial; BackupTo is a pass-through used ...: consistency: close unless the copies already disagree |
| A17-05 | DEAD | AdminRows.cs, AdminViewModel.Backups.cs (+2) | sweep | WP-50-A17 | Copy-pasted using blocks in the Admin partials and AdminRows.cs reference name...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A17-06 | BUG | BlackoutEditorViewModel.cs | sweep | WP-50-A17 | Black-out editor reports an unreadable file as "no ultrasound regions": may already be settled by WP-08 (merged): failures that vanish |
| A17-08 | DEAD | BarrierRowViewModel.cs | sweep | WP-50-A17 | BarrierRowViewModel.IsReadOnly raises change notifications for properties that...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A17-09 | CONSISTENCY | DashboardViewModel.cs, DashboardViewModel.Boards.cs | sweep | WP-50-A17 | The "month + week + day" reload triple is repeated four times instead of calli...: consistency: close unless the copies already disagree |
| A17-10 | PERF | DashboardViewModel.cs, DashboardViewModel.Worklist.cs | sweep | WP-50-A17 | Dashboard Refresh reads units four times and sites three times, and rebuilds t...: speed: close unless on a path WP-20 measured over threshold |
| A17-11 | BUG | DashboardViewModel.cs | sweep | WP-50-A17 | Selected-task attachments are read from the database inside a property-changed...: bug: fix only if a test reproduces it, else close as not reproduced |
| A17-12 | DEAD | DashboardViewModel.cs, DashboardWorklist.cs (+1) | sweep | WP-50-A17 | Dashboard members used only by tests: ChartDots/ChartDot, AttentionTile.StateW...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A17-13 | BUG | DicomViewerViewModel.cs | sweep | WP-50-A17 | Cancelling a DICOM import leaves the status line on "Reading files…": bug: fix only if a test reproduces it, else close as not reproduced |
| A17-14 | PERF | DicomViewerViewModel.cs, DicomViewerViewModel.Header.cs | sweep | WP-50-A17 | Viewer lists are ObservableCollections refilled item by item instead of BulkOb...: speed: close unless on a path WP-20 measured over threshold |
| A17-15 | DEAD | DicomViewerViewModel.Header.cs, DicomViewerViewModel.cs | sweep | WP-50-A17 | HeaderRows is a second full copy of the filtered tag list that only feeds a co...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A17-16 | PERF | DicomViewerViewModel.Saved.cs | sweep | WP-50-A17 | OpenSavedAsync loads every unit to title the window and checks every file with...: speed: close unless on a path WP-20 measured over threshold |
| A17-17 | BUG | DicomViewerViewModel.cs | sweep | WP-50-A17 | Series thumbnails are replaced without disposing the previous bitmap: bug: fix only if a test reproduces it, else close as not reproduced |
| A17-18 | CONSISTENCY | DicomViewerViewModel.cs, DicomViewerViewModel.Saved.cs (+1) | sweep | WP-50-A17 | The viewer view model hand-rolls try/catch and shows raw exception messages in...: consistency: close unless the copies already disagree |
| A17-22 | PERF | EquipmentManagerViewModel.SiteCards.cs, EquipmentManagerViewModel.cs | sweep | WP-50 | Site picker cards recompute per-site unit lists and overdue chips on every fil...: site-card recomputation in EquipmentManagerViewModel.SiteCards.cs, the code WP-31 moves into SitePickerCards |
| A17-24 | CONSISTENCY | DosimetryViewModels.cs, ClientReportViewerViewModel.cs | sweep | WP-50-A17 | Dose report export decides success vs failure by sniffing the message text, an...: consistency: close unless the copies already disagree |
| A17-25 | CONSISTENCY | EquipmentManagerViewModel.cs | sweep | WP-50 | Fourteen per-modality count properties are kept in parallel with Modalities: fourteen per-modality count properties are the unit-count block WP-31 turns into SiteUnitCounts |
| A17-26 | CONSISTENCY | DocumentViewerViewModel.cs, DosimetryViewModels.cs | sweep | WP-50-A17 | Document viewer and dose report export show raw exception messages instead of ...: consistency: close unless the copies already disagree |
| A17-27 | CONSISTENCY | DosimetryViewModels.cs, DoseReports.cs | sweep | WP-50-A17 | Dose report editor repeats DoseReports.Problem's rules to find which field to ...: consistency: close unless the copies already disagree |

#### A18

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A18-03 | BUG | FollowUpViewModels.cs | sweep | WP-50-A18 | Typing in the Follow-ups filter discards unsaved edits of the selected follow-...: bug: fix only if a test reproduces it, else close as not reproduced |
| A18-04 | PERF | FollowUpViewModels.Images.cs, FollowUpViewModels.cs | sweep | WP-50-A18 | Follow-ups load runs one ImageSeriesManager.ForUnit query per distinct unit: may already be settled by WP-23 (merged): fewer queries |
| A18-05 | CONSISTENCY | FollowUpViewModels.cs | sweep | WP-50-A18 | AuditLogViewModel reads the audit trail synchronously in its constructor: consistency: close unless the copies already disagree |
| A18-06 | BUG | InputPageViewModel.cs | close | - | InputPageViewModel.Edit can throw for a page-level text cell: refuted by the audit (plan.md section 1: page cells cannot be text) |
| A18-07 | PERF | InputPageViewModel.cs | sweep | WP-50-A18 | ApplyPaste stores row defaults for every known key; Mark builds a Regex each c...: speed: close unless on a path WP-20 measured over threshold |
| A18-09 | CONSISTENCY | PageTableViewModel.cs, MeterImportPreviewViewModel.cs (+1) | sweep | WP-50-A18 | Lists in this slice use plain ObservableCollection with item-by-item Add/Remov...: consistency: close unless the copies already disagree |
| A18-10 | BUG | MainViewModel.cs | sweep | WP-50-A18 | A busy/locked database at sign-in is reported as "Incorrect username or passwo...: bug: fix only if a test reproduces it, else close as not reproduced |
| A18-11 | BUG | MainViewModel.cs | sweep | WP-50-A18 | The "stop simulation then sign out / exit" task is fire-and-forget, so a failu...: bug: fix only if a test reproduces it, else close as not reproduced |
| A18-12 | CONSISTENCY | MainViewModel.cs, LoginViewModel.cs | sweep | WP-50-A18 | Two Exit dialogs and a synchronous password change on the UI thread: consistency: close unless the copies already disagree |
| A18-13 | DEAD | MeterImportPreviewViewModel.cs | sweep | WP-50-A18 | MeterImportPreviewViewModel.Replan passes a delimiter that is ignored: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A18-15 | BUG | QualityControlViewModels.cs | sweep | WP-50-A18 | The QC check editor mutates the live QcCheck before validating and saving: may already be settled by WP-06 (merged): editors work on a copy |
| A18-16 | BUG | QualityControlViewModels.cs | sweep | WP-50-A18 | "Add standard checks" is not atomic and does not reload after a partial failur...: may already be settled by WP-05 (merged): one transaction per action |
| A18-17 | CONSISTENCY | QualityControlViewModels.cs, QcGridRows.cs (+1) | sweep | WP-50-A18 | The same check state is modelled twice (QcCheckRow and QcGridRow): consistency: close unless the copies already disagree |
| A18-20 | BUG | ReferenceDataEditorViewModels.cs | fold | WP-32 | ResourceEditorViewModel.Save copies the file into the library before the datab...: same file as WP-32 (ReferenceDataEditorViewModels.cs, ResourceEditorViewModel part, not the model-editor part); fix after its refactor |
| A18-23 | DEAD | ImageSeriesDetailsViewModel.cs, SetPasswordViewModel.cs | sweep | WP-50-A18 | Saved flags that production code never reads: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A18-24 | PERF | SaveSeriesViewModel.cs | sweep | WP-50-A18 | The save dialog reads the DICOM file and the database synchronously on the UI ...: speed: close unless on a path WP-20 measured over threshold |
| A18-25 | BUG | SaveSeriesViewModel.cs | sweep | WP-50-A18 | A locked context whose unit no longer exists leaves the dialog with nothing se...: bug: fix only if a test reproduces it, else close as not reproduced |
| A18-26 | CONSISTENCY | LoginViewModel.cs, SetPasswordViewModel.cs (+1) | sweep | WP-50-A18 | "Valid new password + matching confirmation" is written three times with diffe...: consistency: close unless the copies already disagree |
| A18-27 | DEAD | SettingsViewModel.cs | sweep | WP-50-A18 | SettingsViewModel.ModeOptions and ColourOptions are not bound anywhere: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A18-30 | SPAGHETTI | ShieldingDesignEditorViewModel.Page.cs, Exports.cs | fold | WP-34c | The "has unsaved changes" getter recalculates and rewrites the barrier rows: snapshot path (Exports.cs:89-92) is the half of the form mapping WP-34c rewrites into ApplyTo |
| A18-32 | BUG | ShieldingDesignEditorViewModel.CalculationMethod.cs | sweep | WP-50-A18 | An invalid source body transmission is silently replaced by the nuclide defaul...: bug: fix only if a test reproduces it, else close as not reproduced |

#### A19

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A19-06 | PERF | ShieldingViewModel.cs | sweep | WP-50-A19 | Shielding page decodes full-size photos synchronously on the UI thread; the Eq...: may already be settled by WP-24 (merged): photos off the UI thread |
| A19-07 | PERF | ShieldingViewModel.cs | sweep | WP-50-A19 | Shielding page runs its load chains twice per selection change: speed: close unless on a path WP-20 measured over threshold |
| A19-08 | PERF | ShieldingViewModel.SitePicker.cs | sweep | WP-50 | Site filter typing rebuilds twice and rescans the site and unit lists per card: Shielding site-filter typing (ShieldingViewModel.SitePicker.cs): second user of the SitePickerCards helper |
| A19-10 | BUG | ShieldingVerificationEditorViewModel.Setup.cs, ShieldingVerificationEditorViewModel.Calculation.cs (+1) | sweep | WP-50-A19 | Planner distance edits do not recalculate the void test, and the distances are...: bug: fix only if a test reproduces it, else close as not reproduced |
| A19-11 | PERF | ShieldingVerificationEditorViewModel.Calculation.cs, ShieldingVerificationEditorViewModel.Setup.cs (+1) | sweep | WP-50-A19 | One edit triggers several full recalculations in the verification editor: speed: close unless on a path WP-20 measured over threshold |
| A19-12 | CONSISTENCY | ShieldingDesignEditorViewModel.cs, ShieldingVerificationRows.cs (+1) | sweep | WP-50-A19 | "Current culture, then invariant" number parsing is re-implemented many times: may already be settled by WP-07 (merged): typed numbers and culture |
| A19-13 | CONSISTENCY | ShieldingVerificationEditorViewModel.Setup.cs, Calculation.cs (+4) | sweep | WP-50-A19 | Several lists are rebuilt with Clear + Add loops instead of BulkObservableColl...: consistency: close unless the copies already disagree |
| A19-14 | CONSISTENCY | TestSessionEditorViewModel.Images.cs | sweep | WP-50-A19 | Testing dialog's Images tab repeats one try/catch four times with raw exceptio...: consistency: close unless the copies already disagree |
| A19-15 | PERF | TestSessionEditorViewModel.Images.cs | sweep | WP-50-A19 | RefreshImages issues two queries per linked series: speed: close unless on a path WP-20 measured over threshold |
| A19-16 | PERF | ShieldingDesignEditorViewModel.State.cs, ShieldingDesignEditorViewModel.Tools.cs (+1) | sweep | WP-50-A19 | Design editor runs Recalculate for every property assignment and every added r...: speed: close unless on a path WP-20 measured over threshold |
| A19-17 | SPAGHETTI | ShieldingDesignEditorViewModel.Tools.cs | sweep | WP-50-A19 | Recalculate mixes four calculators through one nested ternary: structure: cheap split or close |
| A19-18 | CONSISTENCY | SiteViewModels.cs | sweep | WP-50-A19 | Contact dialog: field error found by replaying Problem on partial contacts; co...: consistency: close unless the copies already disagree |
| A19-19 | DEAD | SiteViewModels.cs | sweep | WP-50-A19 | Site visit text hard-codes "30 days" while the plan window is TestSchedule.Due...: re-filed as a P3 bug (WP-50 text): hard-coded "30 days" vs TestSchedule.DueSoonDays; trivial |
| A19-20 | BUG | TestEquipmentViewModels.cs | sweep | WP-50-A19 | Test equipment page may lose the selection when the filter changes (selection ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A19-21 | CONSISTENCY | TestSessionEditorViewModel.ForEach.cs | sweep | WP-50-A19 | For-each header singularises the plural by trimming "s": consistency: close unless the copies already disagree |

#### A20

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A20-07 | CONSISTENCY | TestSessionEditorViewModel.cs, TestSessionEditorViewModel.Pages.cs | sweep | WP-50-A20 | Child view models hold their parent (deviation from the house convention): consistency: close unless the copies already disagree |
| A20-09 | CONSISTENCY | UnitComponentsViewModel.cs, UnitDesignsViewModel.cs (+3) | fold | WP-65 | Five unit-tab view models repeat the same load/unit-switch block with small dr...: five unit-tab view models with one load/unit-switch block: the unit-tab base (S06-1) of WP-65 |
| A20-10 | CONSISTENCY | UnitTestingViewModel.cs, UnitTestingViewModel.Reports.cs | sweep | WP-50-A20 | UnitTestingViewModel bypasses Try/TryAsync and the bulk collection: consistency: close unless the copies already disagree |
| A20-11 | BUG | UnitTestingViewModel.Reports.cs | sweep | WP-50-A20 | ExportReport reads the session outside the error guard: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-12 | BUG | UnitTestingViewModel.cs, UnitTestingViewModel.Reports.cs | sweep | WP-50-A20 | After any refresh the selected test and the Internal Copy tick are lost: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-13 | BUG | UnitTestingViewModel.cs | sweep | WP-50-A20 | Theme change does not redraw the Reference Comparisons deviation chart: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-14 | PERF | UnitTestingViewModel.Suites.cs, TestManager.cs | sweep | WP-50-A20 | "Is there a completed test?" loads a whole session on the UI thread each time ...: speed: close unless on a path WP-20 measured over threshold |
| A20-15 | BUG | TestSessionEditorViewModel.Pages.cs | sweep | WP-50-A20 | Resolving a page conflict unlocks the page without the other locks: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-16 | BUG | TestSessionEditorViewModel.cs | sweep | WP-50-A20 | Retest link is written after the session save in a separate transaction: may already be settled by WP-05 (merged): one transaction per action |
| A20-17 | PERF | UnitImagesViewModel.cs | sweep | WP-50-A20 | Baseline history is loaded twice after every reload of the Images tab: speed: close unless on a path WP-20 measured over threshold |
| A20-18 | PERF | ViewerPaneViewModel.cs | sweep | WP-50-A20 | Pane image text is rebuilt on each of ~6 property changes per slice step and ~...: speed: close unless on a path WP-20 measured over threshold |
| A20-19 | BUG | ViewerPaneViewModel.cs, FrameCache.cs | sweep | WP-50-A20 | ShowAsync lets cancellation of a superseded request escape into LoadTask: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-20 | BUG | UserMessages.cs | sweep | WP-50-A20 | User-facing messages can show framework exception text: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-21 | BUG | UserEditorViewModel.cs | sweep | WP-50-A20 | User editor reads the release pin synchronously in its constructor, outside th...: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-22 | CONSISTENCY | UnitTestingViewModel.Reports.cs, UnitDesignsViewModel.cs (+1) | sweep | WP-50-A20 | "Write a PDF to temp and show it" is written three ways, with fixed file names...: consistency: close unless the copies already disagree |
| A20-23 | CONSISTENCY | TrimmedGridColumns.cs, GridColumns.cs (+1) | sweep | WP-50-A20 | The template-column-with-comparer block exists in four places: consistency: close unless the copies already disagree |
| A20-24 | BUG | UnitEditorViewModel.cs | sweep | WP-50-A20 | Replaced unit photo bitmaps are never disposed: bug: fix only if a test reproduces it, else close as not reproduced |
| A20-25 | DEAD | TestSessionEditorViewModel.cs, UnitImagesViewModel.cs, ViewerPaneViewModel.cs (grouped) | sweep | WP-50-A20 | Members used only by tests or by nothing: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A20-26 | SPAGHETTI | TestSessionEditorViewModel.cs | sweep | WP-50-A20 | Misleading names hide side effects (InitWalkthroughImages, ReleaseWalkthroughI...: structure: cheap split or close |

#### A21

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A21-04 | BUG | BoardsViewModel.cs | sweep | WP-50-A21 | "Approved" toast is shown even when nothing was approved: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-05 | BUG | ReportDesignerViewModel.cs, ReportTemplatesViewModel.cs (+2) | sweep | WP-50-A21 | The designer's refusal message is never cleared: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-06 | CONSISTENCY | PublishTemplateViewModel.cs, ReportTemplatesViewModel.cs | sweep | WP-50-A21 | Publish paths catch a fixed list of exception types instead of Attempt/Try: consistency: close unless the copies already disagree |
| A21-07 | BUG | BoardsViewModel.cs | sweep | WP-50-A21 | Re-opening an archived task reopens its closed board first and does not undo t...: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-08 | CONSISTENCY | UnitTasksViewModel.cs, BoardsViewModel.cs (+1) | sweep | WP-50-A21 | Card move and task-editor logic duplicated between the Boards page and the uni...: consistency: close unless the copies already disagree |
| A21-09 | CONSISTENCY | TemplateDraftViewModel.cs, ReportPreviewViewModel.cs (+1) | sweep | WP-50-A21 | Plain ObservableCollection cleared and refilled item by item where BulkObserva...: consistency: close unless the copies already disagree |
| A21-10 | PERF | TemplateListViewModel.cs | sweep | WP-50-A21 | Release-usage count queries once per release on every version-list load: speed: close unless on a path WP-20 measured over threshold |
| A21-11 | CONSISTENCY | TemplateDraftViewModel.cs, BlockPropertiesViewModel.cs (+3) | sweep | WP-50 | The template image folder literal is repeated and a new image store is built p...: BlockPropertiesViewModel is the Report Templates properties pane WP-22c rewrites |
| A21-12 | DEAD | TemplateDraftViewModel.cs | sweep | WP-50-A21 | TemplateDraftViewModel.EditProblem is written but never shown: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A21-13 | DEAD | ReportDesignerViewModel.cs | sweep | WP-50-A21 | ReportDesignerViewModel.PageCount has no consumer: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A21-14 | DEAD | TemplateDraftViewModel.cs | sweep | WP-50 | TemplateDraftViewModel.Apply(edit, field) never receives a field, so Undo coal...: undo coalescing key passed from BlockPropertiesViewModel.CommitField: the edit-notification path WP-22c coalesces |
| A21-15 | CONSISTENCY | TemplateDraftViewModel.cs | sweep | WP-50-A21 | ResolveSuite repeats the same catch block four times: consistency: close unless the copies already disagree |
| A21-16 | CONSISTENCY | PublishTemplateViewModel.cs, ReportDesignerViewModel.cs | sweep | WP-50-A21 | The same template problem is formatted four different ways: consistency: close unless the copies already disagree |
| A21-17 | PERF | TemplateDraftViewModel.cs, PublishTemplateViewModel.cs (+3) | sweep | WP-50-A21 | Synchronous database reads on the UI thread when opening the designer, the pub...: speed: close unless on a path WP-20 measured over threshold |
| A21-18 | BUG | ReportTemplatesViewModel.cs | sweep | WP-50-A21 | After a refused save the designer and the version list can disagree: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-19 | BUG | TemplateListViewModel.cs | sweep | WP-50-A21 | Template import reads the database and parses the file outside Try: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-20 | BUG | PipelineWorkspaceViewModel.cs | sweep | WP-50-A21 | A failed stage-preview draw is never retried for the same study: bug: fix only if a test reproduces it, else close as not reproduced |
| A21-21 | DEAD | UnitTasksViewModel.cs | sweep | WP-50-A21 | UnitTasksViewModel.SetUnit forgets the load state twice: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A22

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A22-02 | BUG | LibraryViewModel.cs | sweep | WP-50-A22 | LibraryViewModel.Dispose leaves the current Editor (timers) alive: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-03 | PERF | InputPagesCardViewModel.cs | sweep | WP-50-A22 | InputPagesCard validates the whole suite twice per Refresh and re-runs read an...: speed: close unless on a path WP-20 measured over threshold |
| A22-04 | DEAD | ManufacturerNoteRowViewModel.cs, MakeModelChoices.cs | sweep | WP-50-A22 | ManufacturerNoteRow suggestion API is unused in production; "All models" is de...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A22-05 | BUG | NewTestPatternViewModel.cs | sweep | WP-50-A22 | Suggest From Pattern accepts a hand-typed test id that the validator will reje...: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-06 | PERF | OutlineViewModel.cs | sweep | WP-50-A22 | Outline regroups the whole suite several times per edit and rebuilds Find rows...: speed: close unless on a path WP-20 measured over threshold |
| A22-07 | CONSISTENCY | OutlineViewModel.cs, LibraryViewModel.cs | sweep | WP-50-A22 | Two different "shared page" sets are passed to TestPageCopier.Copy: consistency: close unless the copies already disagree |
| A22-09 | DEAD | PageEditorViewModel.cs | sweep | WP-50-A22 | The id-rename path of PageEditorViewModel.Rename is unreachable from the UI: may already be settled by WP-37 (merged): page-id rename deleted (decision N4) |
| A22-12 | BUG | PageTableEditorViewModel.cs, PageColumnEditorViewModel.cs | sweep | WP-50-A22 | W512 lines of the column editor can never appear: the "published column" passe...: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-13 | BUG | PageTableEditorViewModel.cs, PageColumnEditorViewModel.cs (+1) | sweep | WP-50-A22 | PageTableEditorViewModel.Refresh writes the display fallback (the id) back int...: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-16 | PERF | PublishSuiteViewModel.cs | sweep | WP-50-A22 | Publish dialog constructor reads the suite's versions twice and loads every su...: speed: close unless on a path WP-20 measured over threshold |
| A22-19 | SPAGHETTI | ReleasesViewModel.cs | sweep | WP-50-A22 | Release Publish decides success by comparing the status message text: structure: cheap split or close |
| A22-21 | BUG | ScopeViewModel.cs, TestSuitesViewModel.cs | sweep | WP-50-A22 | The layer editor is not disposed when the scope or draft is closed: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-22 | BUG | ScopeViewModel.cs | sweep | WP-50-A22 | Add layer with "Applies to: Model" and no model silently creates a make layer: bug: fix only if a test reproduces it, else close as not reproduced |
| A22-23 | DEAD | SuiteHomeViewModel.cs, SuiteHomeCardViewModel.cs (+1) | sweep | WP-50-A22 | Suite home "Input Pages unavailable" plumbing is a flag that is never turned o...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A22-27 | CONSISTENCY | InputPagesCardViewModel.cs, LibraryViewModel.cs (+5) | sweep | WP-50-A22 | Collections are rebuilt item by item and JSON options are re-declared instead ...: consistency: close unless the copies already disagree |
| A22-28 | PERF | LivePreviewViewModel.cs | sweep | WP-50-A22 | LivePreview reads the unit list and reference models synchronously from a prop...: speed: close unless on a path WP-20 measured over threshold |

#### A23

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A23-05 | BUG | TestEditorViewModel.cs | sweep | WP-50-A23 | Remove Input only checks the result formula, not the limits, Condition or Appl...: bug: fix only if a test reproduces it, else close as not reproduced |
| A23-07 | PERF | TestEditorViewModel.cs, TestSuitesViewModel.Problems.cs | sweep | WP-50-A23 | Each test form validates the whole suite to keep only its own problems: speed: close unless on a path WP-20 measured over threshold |
| A23-10 | PERF | TestSuitesViewModel.cs, TestSuitesViewModel.Navigation.cs (+1) | sweep | WP-50-A23 | Draft open and refresh re-query data the list already holds: speed: close unless on a path WP-20 measured over threshold |
| A23-11 | CONSISTENCY | SuiteListViewModel.cs, TestSuitesViewModel.Preview.cs (+2) | sweep | WP-50-A23 | Lists are refilled with Clear + Add loops instead of BulkObservableCollection....: consistency: close unless the copies already disagree |
| A23-12 | CONSISTENCY | SuiteListViewModel.cs | sweep | WP-50-A23 | SuiteListViewModel repeats the "Test Suites" toast title instead of using Acti...: consistency: close unless the copies already disagree |
| A23-13 | DEAD | WalkthroughStepViewModel.cs | sweep | WP-50-A23 | WalkthroughStepViewModel.ReadImageBytes is used only by tests and the class co...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A23-14 | DEAD | TestEditorViewModel.cs | sweep | WP-50-A23 | TestEditorViewModel.IsChecklist (get/set) is unused: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A23-15 | CONSISTENCY | SuiteListViewModel.cs | sweep | WP-50-A23 | SuiteListViewModel keeps two parallel copies of the version rows: consistency: close unless the copies already disagree |
| A23-16 | BUG | TestSuitesViewModel.cs | sweep | WP-50-A23 | async void event handlers on the page can throw into the UI thread: may already be settled by WP-09f (merged): Test Suites commands report failures |
| A23-17 | CONSISTENCY | TestSuitesViewModel.Navigation.cs | sweep | WP-50-A23 | The Test Library page tab index is a magic 2 and breadcrumbs ignore their Page...: consistency: close unless the copies already disagree |
| A23-18 | BUG | SuiteSeedBannerViewModel.cs | sweep | WP-50-A23 | Seed banner: Try Again can show with no matching message, and each Refresh ope...: bug: fix only if a test reproduces it, else close as not reproduced |
| A23-19 | PERF | TryDraftViewModel.cs | sweep | WP-50-A23 | Try-draft dialog loads every unit and site on the UI thread and filters by mod...: speed: close unless on a path WP-20 measured over threshold |
| A23-20 | SPAGHETTI | TestEditorViewModel.cs | sweep | WP-50-A23 | TestEditorViewModel is one class for six unrelated jobs: structure: cheap split or close |

#### A24

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A24-01 | DEAD | EditSimulatedUnitViewModel.cs | sweep | WP-50-A24 | EditSimulatedUnitViewModel.IsCopy is unused: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A24-02 | PERF | GroundTruthLines.cs | sweep | WP-50-A24 | Merged-ROI set rebuilt inside the per-test loop: speed: close unless on a path WP-20 measured over threshold |
| A24-03 | BUG | GeneratorParametersViewModel.cs | sweep | WP-50-A24 | GeneratorParametersViewModel.Save has no empty-name check: bug: fix only if a test reproduces it, else close as not reproduced |
| A24-05 | CONSISTENCY | GroundTruthTabViewModel.cs, GroundTruthLines.cs | sweep | WP-50-A24 | Ground truth CSV result section is not machine-readable and contradicts its do...: consistency: close unless the copies already disagree |
| A24-06 | CONSISTENCY | GroundTruthTabViewModel.cs | sweep | WP-50-A24 | Ground truth lists are ObservableCollection with Clear plus per-item Add: consistency: close unless the copies already disagree |
| A24-07 | PERF | JobsIndicatorViewModel.cs | sweep | WP-50-A24 | Jobs flyout rows are rebuilt on every progress tick: speed: close unless on a path WP-20 measured over threshold |
| A24-08 | CONSISTENCY | KernelPickerViewModel.Readouts.cs, KernelDetails.cs | sweep | WP-50-A24 | Limited-kernel sentence and the analytic calibration cache are duplicated: consistency: close unless the copies already disagree |
| A24-09 | BUG | KernelPickerViewModel.cs | sweep | WP-50-A24 | Picker can throw NullReferenceException for a unit that does not offer Br40f: bug: fix only if a test reproduces it, else close as not reproduced |
| A24-11 | PERF | NewStudyViewModel.cs | sweep | WP-50-A24 | Saved unit JSON is parsed twice per unit when New Study opens: speed: close unless on a path WP-20 measured over threshold |
| A24-12 | BUG | NewStudyViewModel.cs | sweep | WP-50-A24 | New Study phantom thumbnails are never disposed: bug: fix only if a test reproduces it, else close as not reproduced |
| A24-13 | CONSISTENCY | NewStudyViewModel.cs, PhantomRow.cs (+3) | sweep | WP-50-A24 | "Built-in"/"Mine" labels, modality names and the 2D-preview label are defined ...: consistency: close unless the copies already disagree |
| A24-14 | CONSISTENCY | PhantomsTabViewModel.cs, SimulatedUnitsTabViewModel.cs (+3) | sweep | WP-50-A24 | Phantoms tab and Simulated Units tab are copy-pasted, and already differ (stal...: consistency: close unless the copies already disagree |
| A24-18 | CONSISTENCY | StudyRow.cs, SimulationEstimates.cs (+1) | sweep | WP-50-A24 | Two duration formatters and two byte-size formatters for the same study data: consistency: close unless the copies already disagree |
| A24-21 | PERF | StudyScreenViewModel.Recon.cs, StudyScreenViewModel.Kernel.cs (+3) | sweep | WP-50-A24 | The fingerprint JSON of each reconstruction is parsed 6+ times per study read: speed: close unless on a path WP-20 measured over threshold |
| A24-22 | BUG | StudyScreenViewModel.Preview.cs | sweep | WP-50-A24 | Preview re-render is fire-and-forget and can show the wrong window: bug: fix only if a test reproduces it, else close as not reproduced |
| A24-23 | CONSISTENCY | SimulationViewModel.cs, StudyScreenViewModel.Recon.cs | sweep | WP-50-A24 | Reconstruct dialog is the only dialog of the page not registered with Dialog.R...: consistency: close unless the copies already disagree |
| A24-26 | DEAD | StudyScreenViewModel.cs, StudyScreenViewModel.Setup.cs | sweep | WP-50-A24 | Test-only members on the study screen: PrimaryRequested and CurrentSettings...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A24-27 | CONSISTENCY | StudyScreenViewModel.Job.cs, StudyScreenViewModel.ReconFailure.cs (+1) | sweep | WP-50-A24 | "Copy to clipboard and toast" is written three times: consistency: close unless the copies already disagree |
| A24-29 | PERF | EditSimulatedUnitViewModel.cs, StudySetupViewModel.cs | sweep | WP-50-A24 | UnitNumberField.Error builds the range string on every read, even when the val...: speed: close unless on a path WP-20 measured over threshold |
| A24-30 | CONSISTENCY | EditSimulatedUnitViewModel.cs, ReconstructViewModel.cs | sweep | WP-50-A24 | Number fields parse with the invariant culture in Set-up and Edit Simulated Un...: may already be settled by WP-07 (merged): typed numbers and culture |
| A24-31 | DEAD | StudyStates.cs, StudyRow.cs | sweep | WP-50-A24 | StudyStates.RawDataChip is never used; StudyRow.RecipeText is test-only: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |

#### A25

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A25-06 | CONSISTENCY | EquipmentManagerView.axaml, ClientReportViewerView.axaml | fold | WP-65 | The XAML unit-workspace tab order is a hidden contract with ...TabIndex consta...: EquipmentManagerView and ClientReportViewerView are the two views whose open-site block WP-65 shares |
| A25-07 | CONSISTENCY | DosimetryView.axaml, DoseReportPanel.axaml | sweep | WP-50-A25 | DosimetryView re-implements DoseReportPanel's read-only report layout: consistency: close unless the copies already disagree |
| A25-08 | BUG | QualityControlView.axaml.cs, TestSuitesView.axaml.cs (+1) | sweep | WP-50 | QualityControlView's Escape handler omits the dialog and Handled checks that i...: QualityControlView Escape / IsDialogOpen handler is the "is a dialog open" helper WP-33b adds |
| A25-09 | SPAGHETTI | DashboardView.axaml.cs, HomeViewModel.cs | sweep | WP-50-A25 | DashboardView code-behind performs shell navigation with its own page switch, ...: structure: cheap split or close |
| A25-10 | PERF | HomeView.axaml.cs, GlobalSearch.cs | sweep | WP-50-A25 | HomeView rebuilds the global search index on every focus of the search box: speed: close unless on a path WP-20 measured over threshold |
| A25-11 | PERF | DicomViewerView.axaml.cs | sweep | WP-50-A25 | DicomViewerView walks the ribbon's visual tree on every layout pass: speed: close unless on a path WP-20 measured over threshold |
| A25-12 | CONSISTENCY | DicomViewerWindow.axaml.cs | sweep | WP-50-A25 | DicomViewerWindow duplicates its size-cap maths and its "open in new window" p...: consistency: close unless the copies already disagree |
| A25-13 | CONSISTENCY | InputPageEntryView.axaml.cs | sweep | WP-50-A25 | InputPageEntryView shows the import preview through the ancestor TestSessionEd...: consistency: close unless the copies already disagree |
| A25-14 | PERF | InputPageEntryView.axaml.cs | sweep | WP-50-A25 | InputPageEntryView recomputes navigation inputs and scans the visual tree per ...: speed: close unless on a path WP-20 measured over threshold |
| A25-15 | DEAD | DashboardView.axaml, MeterImportPreviewView.axaml (+3) | sweep | WP-50-A25 | Unused names, and view-local helper types and constants: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A25-16 | CONSISTENCY | HomeView.axaml | sweep | WP-50-A25 | HomeView lists 14 sidebar items by hand with a repeated tooltip and visibility...: consistency: close unless the copies already disagree |
| A25-17 | PERF | MainWindow.axaml.cs | sweep | WP-50-A25 | MainWindow re-detects and logs the UI scale on every client-size change: speed: close unless on a path WP-20 measured over threshold |

#### A26

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A26-01 | CONSISTENCY | ShieldingDesignEditorView.axaml | sweep | WP-50-A26 | Barrier table column layout is copy-pasted between header grid and row templat...: consistency: close unless the copies already disagree |
| A26-02 | CONSISTENCY | ShieldingDesignEditorView.axaml | sweep | WP-50-A26 | Grid-size flyout repeats six near-identical buttons and a long #FloorplanEdito...: consistency: close unless the copies already disagree |
| A26-03 | CONSISTENCY | ShieldingDesignEditorView.axaml | sweep | WP-50-A26 | Floorplan property panel binds double model properties straight to TextBox.Tex...: consistency: close unless the copies already disagree |
| A26-04 | CONSISTENCY | ShieldingVerificationEditorView.axaml | sweep | WP-50-A26 | Verification editor tables hard-code pixel column lists twice (header and row)...: consistency: close unless the copies already disagree |
| A26-05 | CONSISTENCY | ShieldingView.axaml | sweep | WP-50 | Shielding page builds its site band inline although the shared SiteBand contro...: ShieldingView builds its site band inline: WP-31 edits that view for the shared picker |
| A26-06 | CONSISTENCY | SiteVisitView.axaml, SiteViewModels.cs | sweep | WP-50-A26 | Site Visit dialog shows the "nothing due" sentence twice, with the 30-day hori...: consistency: close unless the copies already disagree |
| A26-07 | CONSISTENCY | SiteEditorView.axaml, SiteEditorViewModel.cs | fold | WP-65 | isPhoto (lower-case) binding while every sibling view model uses HasPhoto: SiteEditorViewModel is one of the unit and site editors WP-65 gives the RequiredFields helper |
| A26-08 | DEAD | SiteSummaryView.axaml | sweep | WP-50-A26 | Empty UserControl.Styles block and hard-coded pixel values in the Site Summary...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A26-09 | CONSISTENCY | TestEntryCard.axaml, TestSessionEditorView.axaml (+2) | sweep | WP-50-A26 | The Pass/Fail/Recorded/Pending status chip is hand-copied in several views whi...: may already be settled by WP-33a (merged): status badge control |
| A26-10 | BUG | TestSessionEditorView.axaml.cs | sweep | WP-50-A26 | Testing dialog attaches view-model callbacks in OnDataContextChanged but never...: bug: fix only if a test reproduces it, else close as not reproduced |
| A26-12 | BUG | UnitImagesPanel.axaml, UnitComparisonPanel.axaml | sweep | WP-50-A26 | Unit image list aligns columns with Auto widths in separate per-row grids (no ...: bug: fix only if a test reproduces it, else close as not reproduced |
| A26-13 | CONSISTENCY | SiteEditorView.axaml, UnitEditorView.axaml (+2) | sweep | WP-50-A26 | Photo picker block and the "Add image series" menu are defined separately in s...: consistency: close unless the copies already disagree |
| A26-14 | CONSISTENCY | UnitImagesPanel.axaml | sweep | WP-50-A26 | One MenuFlyout resource instance is attached to two buttons: consistency: close unless the copies already disagree |
| A26-15 | CONSISTENCY | ResourceView.axaml | sweep | WP-50-A26 | Resource page repeats the detail-section template and nests a redundant visibi...: consistency: close unless the copies already disagree |

#### A27

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A27-02 | PERF | InputPagesScreen.axaml.cs, InputPagesCardViewModel.cs | sweep | WP-50-A27 | InputPagesScreen turns every list reset into SelectedPage=null, so a refresh r...: speed: close unless on a path WP-20 measured over threshold |
| A27-03 | BUG | InputPagesScreen.axaml.cs, InputPagesCardViewModel.cs | sweep | WP-50-A27 | InputPagesScreen leaves a stale highlighted row when the view model clears the...: bug: fix only if a test reproduces it, else close as not reproduced |
| A27-04 | BUG | PageEditorView.axaml.cs, PageEditorView.axaml | sweep | WP-50-A27 | Emptying the page name leaves an empty box that disagrees with the stored name: bug: fix only if a test reproduces it, else close as not reproduced |
| A27-05 | CONSISTENCY | PageEditorView.axaml, PageEditorView.axaml.cs | sweep | WP-50-A27 | Page name and cell label commit on lost focus through Rename, table and column...: consistency: close unless the copies already disagree |
| A27-06 | CONSISTENCY | OutlinePane.axaml.cs, WalkthroughStepsPanel.axaml.cs (+3) | sweep | WP-50-A27 | The press / threshold / DoDragDropAsync / drop-line / "index counts the dragge...: may already be settled by WP-30 (merged): guarded drag start |
| A27-07 | BUG | OutlinePane.axaml.cs, WalkthroughStepsPanel.axaml.cs | sweep | WP-50-A27 | async void handlers and a fire-and-forget task with incomplete exception handl...: bug: fix only if a test reproduces it, else close as not reproduced |
| A27-08 | DEAD | WalkthroughEditorPane.axaml.cs, WalkthroughStepsPanel.axaml.cs | sweep | WP-50-A27 | Test-only wrappers on WalkthroughEditorPane duplicate WalkthroughStepsPanel...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A27-09 | DEAD | OutlinePane.axaml.cs, OutlineViewModel.cs | sweep | WP-50-A27 | The outline's text filter is unreachable in production but still guards draggi...: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A27-10 | DEAD | EditTestScreen.axaml.cs, EditTestScreen.axaml (+3) | sweep | WP-50-A27 | Stale doc comments in code-behind: dead code or stale comment: delete after a search covering XAML, commands, nameof and x:Static (stale comment needs no test) |
| A27-11 | CONSISTENCY | OutlinePane.axaml, OutlinePane.axaml.cs (+3) | sweep | WP-50-A27 | Origin tint is implemented three ways, with two class names for one style: consistency: close unless the copies already disagree |
| A27-12 | CONSISTENCY | EditTestScreen.axaml, ProblemsScreen.axaml (+10) | sweep | WP-50-A27 | "Back To Suite Home" and parent-command lookups are wired in several ways (and...: consistency: close unless the copies already disagree |
| A27-13 | CONSISTENCY | ProblemsScreen.axaml, PageEditorView.axaml (+8) | sweep | WP-50-A27 | Copy-pasted XAML blocks that differ by a name: consistency: close unless the copies already disagree |
| A27-14 | CONSISTENCY | TestCalculationPanel.axaml, FormulaDialogView.axaml | sweep | WP-50-A27 | The formula reference is rendered two different ways: consistency: close unless the copies already disagree |
| A27-15 | CONSISTENCY | LibraryPane.axaml, ReleasesPane.axaml (+2) | sweep | WP-50-A27 | Namespace split and mirrored negative properties: consistency: close unless the copies already disagree |
| A27-16 | BUG | ReleasesPane.axaml, ReleasesViewModel.cs | sweep | WP-50-A27 | Releases empty state and detail panel are keyed to "has a selection", not "has...: bug: fix only if a test reproduces it, else close as not reproduced |
| A27-17 | BUG | OutlinePane.axaml.cs, WalkthroughStepsPanel.axaml.cs | sweep | WP-50-A27 | Outline buttons can start a drag, and the click is lost: bug: fix only if a test reproduces it, else close as not reproduced |
| A27-18 | BUG | InputPagesScreen.axaml.cs, OutlinePane.axaml.cs (+2) | sweep | WP-50-A27 | View code-behind subscribes to, or hands delegates to, longer-lived view model...: bug: fix only if a test reproduces it, else close as not reproduced |

#### A28

| id | kind | file | bucket | target | one-line reason |
|---|---|---|---|---|---|
| A28-02 | CONSISTENCY | InstrumentDrawer.axaml, InstrumentWorkspaceView.axaml (+5) | fold | WP-33c | Side-panel tab numbers and Set-up section names are literals scattered through...: side-panel tab numbers and Set-up section names sit in the views WP-33c rewrites (PipelineInspector, InstrumentWorkspace, RibbonWorkspace) |
| A28-03 | CONSISTENCY | GroundTruthPanel.axaml, InstrumentWorkspaceView.axaml (+16) | fold | WP-33c | Identical item templates are repeated per view instead of shared: identical item templates per Set-up view: WP-33c shared chrome is the place to share them |
| A28-04 | CONSISTENCY | PhysicsSection.axaml, PlacementSection.axaml (+4) | fold | WP-33c | Locked Set-up controls block the mouse only; the keyboard can still change the...: locked Set-up controls in InstrumentConsole.axaml and PipelineSetupParts.axaml, the lock-note chrome WP-33c unifies |
| A28-05 | BUG | SetupSectionScroller.cs, StudyScreenViewModel.cs | fold | WP-33c | SetupSectionScroller re-scrolls to the last requested section every time the p...: SetupSectionScroller is the recipe-part scroll whose lookups WP-33c must list and may change |
| A28-06 | CONSISTENCY | SetupSectionScroller.cs, NotebookWorkspaceView.axaml.cs (+2) | fold | WP-33c | Three hand-written "follow the study only while on screen" implementations, an...: SetupSectionScroller and PipelineWorkspaceView code-behind carry the name lookups WP-33c re-wires |
| A28-07 | DEAD | DetailsPanel.axaml, ReconstructionsPanel.axaml (+4) | fold | WP-33c | Unused namespace declarations, a redundant using and a stale comment: unused xmlns in PipelineInspector.axaml and sibling Set-up panels; WP-33c edits the names in those files |
| A28-08 | BUG | SimulationView.axaml.cs, SimulationView.axaml (+1) | sweep | WP-50-A28 | Page-level shortcuts (Ctrl+N, F5) also fire for keys pressed inside an open di...: bug: fix only if a test reproduces it, else close as not reproduced |
| A28-09 | BUG | StudyScreenView.axaml.cs | sweep | WP-50-A28 | StudyScreenView never unsubscribes from the study view model when it leaves th...: bug: fix only if a test reproduces it, else close as not reproduced |

### 3. Needs owner: dead code (Q16), for the user

Nothing here is deleted without your yes. Each line says what the member would have done.

- **A09-16** Sync service scaffolding (Stage 2b is planned). `AccessLevel.IsValid` would reject an invalid access level before it is stored (nothing does today); `AccountStore.Create` and `SetDisabled` would create and disable sync accounts; `AccessLogStore.Recent` would list the latest access-log rows; `IRowStore.AllocateSeq` would hand out the next change-sequence number; the `Blobs` table would index stored files (existence is checked with `File.Exists` instead); `StrengthTableGenerator.SafireTargets` (tools/IrStrengthCal) has no caller anywhere. Tests call Create, SetDisabled, Recent and AllocateSeq.
- **A10-21** Simulation GPU and raster members: `Tables.SubRays` is set but never read; `RayCastScene.SameAs` would compare two scenes (tests only); `ParallelJosephProjectorGpu.Forward/Back` would be the projector API for the iterative engine (step 8.10, tests only); `PhiloxStream.NextFloat` would draw a float from the random stream (no caller); `VoxelGrid.WriteTo/ToBytes` would dump a voxel grid (no reader exists); `HasDensityScale` and `LabelVolumeMm3` are tests-only accessors; `MaterialMixing.PartialVolumeSignal/MixtureRelaxationTimeMs/PathSpeedOfSound/RelativeElectronDensity` would be the MR and ultrasound mixing rules (WP-61 moves MaterialMixing to the tests, so these may leave this list); `PhantomMaterial.NeedsFit` is tests only.
- **A11-14** Reference data: `ScatteringFactorTables.MomentumTransfer` would compute x = sin(theta/2)/lambda for scattering-factor lookup (the Monte Carlo code computes it again elsewhere, so wiring it in would give one formula); `Sources.List` would list the reference-data sources; `ElementCrossSections.AtomicWeightSource` would name where an atomic weight came from.
- **A12-24** `IterativeKernel.FormulaWindowGain` would give the closed-form window gain of an iterative kernel; only one test compares it with `WindowGain` at low frequency.
- **A13-08** Zero references: `TransportMaterial.TotalAtGridPoint` (total cross-section at a grid point), `TransportMaterial.Photoelectric(double)` (photoelectric cross-section; the transport uses Total minus Coherent minus Incoherent instead), `TungstenSpectra.Source` (where a spectrum table came from), `DoseTally.MeanVoxelEnergy` (mean deposited energy per voxel). Test-only: `SiemensStyleKernels.OfferedFamilies`, `ScatterCorrection.AddScatter`, `CtScatterSimulation.MaxSigmaBins` and `ScatterToPrimary`, `TransportGrid.MaterialMassG`, `PlanarScatterDetector`, `SiemensStyleIrSettings.KeyText` (cache-key text with the built-in strength table), `XraySpectrum.Filter(int z, ...)`; the finding says each of these may be a deliberate test seam.
- **A14-25** Radionuclide and shielding constants: `DoseRateConstantSource` would disclose on the nuclear-medicine report where a dose-rate constant came from (a user-entered constant is not disclosed today: print it or delete it); `LeadEquivalent` is an unused lookup (only `LeadEquivalentOf` is called); `RadionuclideDataService.Reload` would pick up an edited overrides file without restarting the app (no Admin button calls it).
- **A06-12** `SimulationManager`: `InGroup`, `Acquire(int)`, `Complete`, `Fail(int,string)` and `AddReconstruction(rec)` are test-only overloads (the single-argument ones read the current user, which the job design avoids; the sweep can delete them with their tests once you agree), and `SharedRefusal` is a Phase-13 hook that would refuse sharing a study; it is never assigned.
- **A08-03** `ReleaseBundle.Export(out notices)` was meant to report pictures left out of an exported release (its doc says so); the list is never filled and a missing picture throws, so `ReleasesViewModel` shows empty notices. Product choice: implement the doc or remove the parameter.

Also noted, not on the delete list: **A13-07** `SizeDose.cs` (SSDE and water-equivalent diameter, no production caller; the finding says to confirm with you whether the "plan step 5.4b" consumer exists) is folded into WP-61, which moves it to the test support folder unchanged.

#### Needs owner: decisions (not dead code)

- **A04-22** Reference-reading conversion treats uSv as uGy: apply a nuclide-specific H*(10)/Ka factor for Sv, or state that Sv is compared uncorrected and widen the tolerance.
- **A04-06** SSDE conversion fit is applied outside the diameter range it was derived for: reject or flag.
- **A14-29** A reprinted approved shielding design recalculates from today's constants: flag a mismatch or stamp the data version at approval.
- **A14-09** Dose report PDF prints stored results beside steps recalculated from today's worksheet: choose which to print, or warn.
- **A04-16** QualityControl class comment vs rule for "missed": waits on Q18.

### 4. Left out: already named in a WP in plan.md

| id | named in |
|---|---|
| A03-01 | WP-31 |
| A04-13 | WP-03d |
| A05-04 | WP-07 |
| A14-02 | WP-02 |
| A17-07 | WP-17 |
| A17-20 | WP-17 |
| A17-21 | WP-17 |
| A17-28 | WP-04 |
| A18-02 | WP-17 |
| A19-09 | WP-17 |
| A20-08 | WP-64 |
| A22-14 | WP-17 |
| A24-04 | WP-17 |
| A24-17 | WP-17 |
| A24-28 | WP-17 |
| A12-25 | WP-27 |

### 5. Oddities

- Four findings have no "Where:" line and cover several files in the body: A10-21, A13-08, A13-09, A20-25 (A10-21 and A13-08 go to needs owner; A13-09 and A20-25 to the sweep).
- A16-04 and A19-19 are DEAD in the review but re-filed as bugs by WP-50 text; both are in the sweep.
- A02-09 and A18-06 are P3 bugs the audit refuted (plan.md section 1); they are the only closes.
- A22-09 (unreachable id rename) is described by WP-37 (merged) without being named by id; it is in the sweep as "not true any more".
- No audit (M..) P3 findings exist in files 01-06; the slices are A01 to A28 only.
- STATUS.md lists WP-22c, WP-27, WP-31, WP-33b and WP-34d as "not started" although the lead's list omits them; only WP-22c, WP-31, WP-33b received fold-ins (marked `*`). WP-27 and WP-34d received none.
