# Status: plan to address the code review of 20 November 2026

The running record for [plan.md](plan.md). Written **only by the lead, after a merge** (plan rule 7); branches never edit it, except the WP-00 branch that creates it.

- Go-ahead: 24 November 2026 (plan §3.1, N10): the core set, in plan order; the lead asks before Phase 2, 3, 3b and 5.
- States: not started / branch pushed `<branch>` / merged `<hash>` / closed: reason. A WP counts for another WP's "After" only when merged.

## Work packages

| WP | What | Core | State | P3 fold-ins |
|---|---|---|---|---|
| WP-00 | Clean gate, the plan and its status file in the repository | yes | merged `52cebe9` | - |
| WP-00t | Triage of the P3 findings | - | done: triage-p3.md (sweep 471, fold 23, needs owner 13, close 2) | - |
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
| WP-32 | Shared reference-field sections and templates | - | not started | - |
| WP-33a | A status badge control | - | merged `4923f71` (batch 5) | - |
| WP-33b | One helper for "is a dialog open", Run and the file pickers | - | merged `7a7c63b` (batch 6) | - |
| WP-33c | Shared Set-up chrome for the simulation arrangements | - | not started | - |
| WP-34a | One set of PropertyKind rules for the editor and the validator | - | merged `c47a8c8` (batch 5) | - |
| WP-34b | One QC status rule | - | not built: Q18 default (neither) | - |
| WP-34c | One mapping from the shielding design form to a design | - | not started | - |
| WP-34d | "Add test" in one place | - | merged `e37c853` (batch 6) | - |
| WP-35 | One photon-transport loop, same random-number stream (only if you choose it) | - | not built: Q15 default (a) | - |
| WP-60 | Helpers with no possible behaviour change | - | not started | - |
| WP-61 | Test-only code moves out of the app | - | not started | - |
| WP-62 | Finish the move to the `Db` helpers | - | not started | - |
| WP-63 | One set of small text helpers | - | not started | - |
| WP-64 | Suite model and designer: shared pieces | - | not started | - |
| WP-65 | View-model bases and shared view pieces | - | not started | - |
| WP-40 | Shared test support | yes | merged `e2ebe52` | - |
| WP-41 | Tests free of clock, platform and machine state | - | not started | - |
| WP-42 | Tests that cannot fail or assert the wrong thing | - | merged `9036a36` | - |
| WP-50 | P3 sweep, by review slice, from the WP-00t triage table | - | not started | - |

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
| A04-12 | P2 | WP-34b | open |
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
| A18-18 | P2 | WP-32 | open |
| A18-19 | P2 | WP-07 | fixed |
| A18-21 | P2 | WP-32 | open |
| A18-22 | P2 | WP-10b | closed: not reproduced (test pins it) |
| A18-28 | P2 | WP-08 | fixed in `5c22708` |
| A18-29 | P2 | WP-34c | open |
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
| A25-04 | P2 | WP-32 | open |
| A25-05 | P2 | WP-33a | fixed |
| A26-11 | P2 | WP-33b | fixed |
| A27-01 | P2 | WP-09g | fixed |
| A28-01 | P2 | WP-33c | open |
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
| T03-01 | P2 | WP-41 | open |
| T03-02 | P2 | WP-42 | fixed |
| T03-04 | P2 | WP-41 | open |
| T05-04 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T07-01 | P2 | WP-42 | fixed |
| T08-01 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T08-02 | P2 | WP-41 | open |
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
- Batch 6 (WP-33b, WP-34d, WP-22c, WP-31) merged 27 November 2026 at `560579a`, version 2.12.34. Full check: 0 warnings, 8,653 passed, 0 failed. WP-31: 20 before/after renders identical. WP-22c: one edit reloads the properties pane once (was about 6).
- WP-00t: the 525 P3 findings outside the test projects are triaged in [triage-p3.md](triage-p3.md): 16 already named in a WP, sweep 471, fold into WP-32/33c/34c/60-65 23, needs owner 13 (8 dead-code items listed there with what each would have done, for your decision; 5 product decisions), close 2 (A02-09, A18-06).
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
- ChoiceChip's selected state is faint in the reference-model and reference-component editors (WP-16 gave the working-day toggles their own DayChip style).
- WP-24: leaving the Equipment or Shielding page does not cancel its queued photo decodes (no page-leave hook on PageViewModel); they finish and are cached, at most about 130. Site-card photos decode at 640 px, slightly soft above 175 % display scaling. Two sites sharing one photo path: only the first card gets the bitmap until the next rebuild (pre-existing). For WP-31.
