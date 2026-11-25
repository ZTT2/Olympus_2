# Status: plan to address the code review of 20 November 2026

The running record for [plan.md](plan.md). Written **only by the lead, after a merge** (plan rule 7); branches never edit it, except the WP-00 branch that creates it.

- Go-ahead: 24 November 2026 (plan §3.1, N10): the core set, in plan order; the lead asks before Phase 2, 3, 3b and 5.
- States: not started / branch pushed `<branch>` / merged `<hash>` / closed: reason. A WP counts for another WP's "After" only when merged.

## Work packages

| WP | What | Core | State | P3 fold-ins |
|---|---|---|---|---|
| WP-00 | Clean gate, the plan and its status file in the repository | yes | merged `52cebe9` | - |
| WP-00t | Triage of the P3 findings | - | not started | - |
| WP-01a | Lead equivalent: review list, notes and Recalculate for saved designs | yes | not started | - |
| WP-01b | Lead equivalent: Custom preshielding | yes | not started | - |
| WP-01c | Verification: a lead specification on a non-lead barrier is converted to the check energy | yes | not started | - |
| WP-02 | A backup can never be written over the live database | yes | merged `a160ce2` | - |
| WP-14 | Tube-output field: correct the example value | yes | merged `fb5d813` | - |
| WP-36 | TestSessionEditorViewModel.cs: one type per file | yes | merged `03ac52f` | - |
| WP-03a | Audit every shielding design input and barrier value | yes | merged `46a1c31` | - |
| WP-03b | Audit amended shielding verifications | yes | merged `3cc2ee9` | - |
| WP-03c | Key images of a signed test | yes | not started | - |
| WP-03d | Audit completeness: cascades, restore, missing fields, accounts, dose reports | yes | not started | - |
| WP-03e | Approved designs are locked; a signed verification keeps its plan | yes | not started | - |
| WP-04 | Access and uniqueness rules checked in the managers | yes | not started | - |
| WP-05 | One transaction per user action | yes | not started | - |
| WP-06 | Editors work on a copy; site photos cannot overwrite each other | yes | not started | - |
| WP-07 | Typed numbers and stored numbers | - | not started | - |
| WP-07b | Thickness text: no silent reading of ambiguous entries | yes | not started | - |
| WP-07m | Meter import keeps units | yes | not started | - |
| WP-08 | Failures that vanish: data files, key images, imports, underlay, Open | yes | not started | - |
| WP-08b | Phantom material overrides take effect (only if you choose it) | - | not started | - |
| WP-09a | Start from last follows the retest chain | yes | not started | - |
| WP-09b | One rule for a free test id | - | not started | - |
| WP-09c | Open Suite and Edit Draft reach the draft; notes boxes keep what is typed | - | not started | - |
| WP-09d | Editing a test id keeps its own input page and nobody else's | - | not started | - |
| WP-09e | Column formula editor validates with the real context | - | not started | - |
| WP-09f | Test Suites commands report their failures | - | not started | - |
| WP-09g | One owner for the suite and template file pickers | - | not started | - |
| WP-10a | Shell: deferred navigation keeps its wiring; pages are released | - | not started | - |
| WP-10b | DICOM viewer: events from hosted dialogs, capture loss, save errors | - | not started | - |
| WP-10c | Simulation dialogs: newer-schema rows, delete order | - | not started | - |
| WP-10d | List shortcuts leave keys to focused buttons and combo boxes | - | not started | - |
| WP-10e | Guarded paste in input page entry | - | not started | - |
| WP-10f | Floorplan: capture loss mid-draw | - | not started | - |
| WP-11a | Simulation pipeline: iterative cache key, slice thickness, ADMIRE-style on empty slices | - | not started | - |
| WP-11b | Simulated series tags, long names, GPU probe, noise-free CNR | - | not started | - |
| WP-11c | Simulation: cancel of Acquire Again, slice cap in Reconstruct, version check | - | not started | - |
| WP-12 | Sync service: sign-in back-off; the backup job survives a file error | - | not started | - |
| WP-13 | Database selector says what it does | - | not started | - |
| WP-15 | Client accounts see only Approved shielding designs | - | not started | - |
| WP-16 | QC checks have working days | - | not started | - |
| WP-17 | Nine user-visible bugs promoted from the P3 list | - | not started | - |
| WP-37 | Page ids are fixed: delete the unreachable rename | - | not started | - |
| WP-20 | Baselines, test data that can show the cost, and the "not worth it" rule | - | not started | - |
| WP-21a | Formulas parsed once | - | not started | - |
| WP-21b | Test entry reuses its graph and reads only what evaluation needs | - | not started | - |
| WP-21c | Bulk fills evaluate once | - | not started | - |
| WP-21d | View Suite builds its pages once; page-cell edits refresh one row | - | not started | - |
| WP-21e | Resolving a unit's suite: one connection, each read once | - | not started | - |
| WP-22a | Test designer: one validation per edit, no repeated suite work | - | not started | - |
| WP-22b | Test Suites page: selection cascade fires once; loads report errors | - | not started | - |
| WP-22c | Report Templates: properties pane reloads once per edit | - | not started | - |
| WP-23 | Fewer queries: QC, Follow-ups, Studies | - | not started | - |
| WP-24 | Photos decoded off the UI thread | - | not started | - |
| WP-25 | Floorplan: redraw and resync only when something changed | - | not started | - |
| WP-26 | Simulation pages: parse snapshots once, quiet progress ticks | - | not started | - |
| WP-27 | Simulation numerics without changing a single bit | - | not started | - |
| WP-30 | One guarded drag start | - | not started | - |
| WP-31 | One site-picker helper and one unit-count block | - | not started | - |
| WP-32 | Shared reference-field sections and templates | - | not started | - |
| WP-33a | A status badge control | - | not started | - |
| WP-33b | One helper for "is a dialog open", Run and the file pickers | - | not started | - |
| WP-33c | Shared Set-up chrome for the simulation arrangements | - | not started | - |
| WP-34a | One set of PropertyKind rules for the editor and the validator | - | not started | - |
| WP-34b | One QC status rule | - | not started | - |
| WP-34c | One mapping from the shielding design form to a design | - | not started | - |
| WP-34d | "Add test" in one place | - | not started | - |
| WP-35 | One photon-transport loop, same random-number stream (only if you choose it) | - | not started | - |
| WP-60 | Helpers with no possible behaviour change | - | not started | - |
| WP-61 | Test-only code moves out of the app | - | not started | - |
| WP-62 | Finish the move to the `Db` helpers | - | not started | - |
| WP-63 | One set of small text helpers | - | not started | - |
| WP-64 | Suite model and designer: shared pieces | - | not started | - |
| WP-65 | View-model bases and shared view pieces | - | not started | - |
| WP-40 | Shared test support | yes | merged `e2ebe52` | - |
| WP-41 | Tests free of clock, platform and machine state | - | not started | - |
| WP-42 | Tests that cannot fail or assert the wrong thing | - | not started | - |
| WP-50 | P3 sweep, by review slice, from the WP-00t triage table | - | not started | - |

## P1 and P2 findings

Review findings (A.., T..) and the audit's (M..). Line numbers in the notes are from `0d8c37f`.

| Finding | Severity | Owner | State |
|---|---|---|---|
| A01-01 | P2 | WP-13 | open |
| A02-02 | P2 | - | closed: refuted by the review's verification |
| A02-04 | P2 | WP-30 | open |
| A02-11 | P2 | WP-10b | open |
| A02-17 | P2 | WP-10f | open |
| A02-26 | P2 | WP-25 | open |
| A02-32 | P2 | WP-10d | open |
| A04-11 | P2 | WP-23 | open |
| A04-12 | P2 | WP-34b | open |
| A04-17 | P2 | WP-03b | fixed in `3cc2ee9` |
| A04-23 | P2 | WP-03c | open |
| A04-24 | P2 | - | closed: refuted by the review's verification |
| A05-01 | P2 | WP-04 | open |
| A05-02 | P2 | WP-03a | fixed in `46a1c31` |
| A06-01 | P2 | WP-26 | open |
| A06-03 | P2 | WP-34a | open |
| A07-01 | P2 | WP-21a | open |
| A07-02 | P2 | WP-21a | open |
| A08-01 | P2 | WP-09b | open |
| A08-10 | P2 | WP-21e | open |
| A09-01 | P2 | WP-09a | open |
| A09-02 | P2 | WP-12 | open |
| A09-03 | P2 | WP-12 | open |
| A14-01 | P2 | WP-02 | fixed in `a160ce2` |
| A14-12 | P2 | WP-08 | open |
| A14-15 | P2 | WP-07m | open |
| A14-17 | P2 | WP-08 | open |
| A14-18 | P2 | WP-24 | open |
| A14-21 | P2 | WP-01a | open |
| A14-22 | P2 | WP-08 | open |
| A15-01 | P2 | - | closed: by design as a pass rule |
| A15-02 | P2 | WP-07b | open |
| A15-13 | P2 | WP-08 | open |
| A15-14 | P2 | WP-11b | open |
| A15-20 | P2 | WP-08 | open |
| A16-09 | P2 | WP-08b | open |
| A16-10 | P2 | WP-11b | open |
| A17-01 | P2 | WP-10a | open |
| A17-19 | P2 | WP-31 | open |
| A17-23 | P2 | WP-23 | open |
| A18-01 | P2 | WP-10a | open |
| A18-08 | P2 | WP-21d | open |
| A18-14 | P2 | WP-23 | open |
| A18-18 | P2 | WP-32 | open |
| A18-19 | P2 | WP-07 | open |
| A18-21 | P2 | WP-32 | open |
| A18-22 | P2 | WP-10b | open |
| A18-28 | P2 | WP-08 | open |
| A18-29 | P2 | WP-34c | open |
| A18-31 | P2 | WP-25 | open |
| A19-01 | P2 | WP-05 | open |
| A19-02 | P2 | WP-06 | open |
| A19-03 | P2 | WP-06 | open |
| A19-04 | P2 | WP-31 | open |
| A19-05 | P2 | WP-21d | open |
| A20-01 | P2 | WP-06 | open |
| A20-02 | P2 | WP-04 | open |
| A20-03 | P2 | WP-05 | open |
| A20-04 | P2 | WP-21b | open |
| A20-05 | P2 | WP-21c | open |
| A20-06 | P2 | WP-36 | fixed in `03ac52f` |
| A21-01 | P2 | WP-22c | open |
| A21-02 | P2 | WP-26 | open |
| A21-03 | P2 | WP-04 | closed: refuted as an access bug; hardening in WP-04 |
| A22-01 | P2 | WP-09f | open |
| A22-08 | P2 | WP-22a | open |
| A22-10 | P2 | WP-09e | open |
| A22-11 | P2 | WP-09e | open |
| A22-15 | P2 | WP-09f | open |
| A22-17 | P2 | WP-22b | open |
| A22-18 | P2 | WP-09f | open |
| A22-20 | P2 | WP-22a | open |
| A22-24 | P2 | WP-22a | open |
| A22-25 | P2 | WP-34d | open |
| A22-26 | P2 | WP-09c | open |
| A23-01 | P2 | WP-09c | open |
| A23-02 | P2 | WP-09f | open |
| A23-03 | P2 | WP-09d | open |
| A23-04 | P2 | WP-05 | open |
| A23-06 | P2 | WP-22a | open |
| A23-08 | P2 | WP-22b | open |
| A23-09 | P2 | WP-22b | open |
| A24-10 | P2 | WP-10c | open |
| A24-15 | P2 | WP-23 | open |
| A24-16 | P2 | WP-10c | open |
| A24-19 | P2 | WP-26 | open |
| A24-20 | P2 | WP-26 | open |
| A24-24 | P2 | WP-23 | open |
| A24-25 | P2 | WP-26 | open |
| A25-01 | P2 | WP-10b | open |
| A25-02 | P2 | WP-10e | open |
| A25-03 | P2 | WP-31 | open |
| A25-04 | P2 | WP-32 | open |
| A25-05 | P2 | WP-33a | open |
| A26-11 | P2 | WP-33b | open |
| A27-01 | P2 | WP-09g | open |
| A28-01 | P2 | WP-33c | open |
| A10-01 | P2 | WP-11b | open |
| A10-02 | P2 | - | closed: refuted by the review's verification |
| A10-08 | P2 | WP-27 | open |
| A10-09 | P2 | WP-27 | open |
| A11-01 | P2 | WP-11a | open |
| A11-02 | P2 | WP-11a | open |
| A11-03 | P2 | - | closed: refuted by the review's verification |
| A11-04 | P2 | WP-11b | open |
| A13-01 | P2 | WP-11a | open |
| A13-02 | P2 | - | closed: refuted by the review's verification |
| A13-03 | P2 | WP-35 | open |
| T02-03 | P2 | - | closed: audit: a Windows-only guard exists |
| T03-01 | P2 | WP-41 | open |
| T03-02 | P2 | WP-42 | open |
| T03-04 | P2 | WP-41 | open |
| T05-04 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T07-01 | P2 | WP-42 | open |
| T08-01 | P2 | WP-40 | fixed in `e2ebe52` (partly: see the WP-40 note below) |
| T08-02 | P2 | WP-41 | open |
| M03-1 | audit | WP-03d | open |
| M03-2 | audit | WP-03e | open |
| M03-3 | audit | WP-03d | open |
| M03-4 | audit | WP-03d | open |
| M03-5 | audit | WP-03d | open |
| M03-6 | audit | WP-03d | open |
| M03-7 | audit | WP-03d | open |
| M03-8 | audit | WP-03d | open |
| M04-2 | audit | WP-15 | open |
| M04-3 | audit | WP-03d | open |
| M04-5 | audit | WP-03d | open |
| M05-2 | audit | WP-16 | open |
| M07-1 | P1 | WP-01c | open |
| M07-2 | audit | WP-01c | open |
| M07-3 | audit | WP-14 | fixed in `fb5d813` |
| M08-1 | audit | WP-11c | open |
| M08-2 | audit | WP-11c | open |
| M08-3 | audit | WP-11c | open |
| M09-2 | audit | WP-03d | open |

Severities the audit corrected: A14-02 and A20-06 are P3 (still owned by WP-02 and WP-36). The audit's findings are described in `Claude outputs/audit-2026-11-24/00-audit-report.md` (not tracked by git) and in the WP text.

## Test gate (WP-00)

Run on 24 November 2026 (Alaska time) on `claude/wp-00-gate` at `4fc4300` (code = `586673a`, version 2.10.0), Windows, machine language en-US: `dotnet build Olympus_2.sln` 0 warnings, 0 errors; full `dotnet test`: **7,433 passed, 0 failed, 4 skipped** (Olympus_2.Tests 6,824 passed and 4 skipped in 12 min 36 s; Olympus.Simulation.Tests 561; Olympus.SyncService.Tests 48). The failures CONTEXT.md noted on 20 November (`ComputeSetupTests`, `ReferenceModelSeederTests`) did not occur; nothing was fixed or skipped. From here on the gate is "every test passes". Not run under another machine language (WP-07 adds scoped culture tests).

## Baselines (WP-20)

None yet.

## Lists handed over by WP reports

- All seven work packages below were merged into `master` on 25 November 2026 as one fast-forward (tip `3cc2ee9`, version 2.10.5). Last full check, on WP-03b: 7,476 passed, 0 failed, 5 skipped, 0 warnings.
- WP-02: second-model review found nothing serious; three points applied (the `-journal` file of a partial backup is cleaned up, the move into place is tried three times, the partial name is 8 hex characters). Not covered: Windows short (8.3) names, `subst` drives and hard links to the live file are not recognised by the path check; the `-wal`/`-shm` check covers the database that is open.
- WP-36: the using lines were pruned in five of the eight new files; `TestEntryViewModel.cs`, `TestInputViewModel.cs` and `ReadingViewModel.cs` keep the full list.
- WP-40: `AdminDatabaseTests` covers 23 classes, not the 46 the plan expected (the others differ in their set-up). The Fact-to-Theory conversions and the simulation report writer are not done. Copies left in place on purpose: `IdleTimer`, the `FakeTimer` of `TestSessionEditorPagesTests`, the two `[CallerFilePath]` repository walks.
- WP-03a: audit key of a barrier is its WallId, else `<Name>#<n>`. Renaming a barrier with no WallId shows as "removed" plus "added".
- WP-03b: an old point with no stored key is read as `legacy-<row id>`; the next save stores that key. Dates are audited as dates only (a change of the time of day alone writes no row).

## Later (out-of-scope findings from WP reports)

- The shielding design editor shows numbers with three decimals and parses them back on save, and the verification editor does the same with four: an untouched record can be stored rounded, and the new audit rows of WP-03a and WP-03b now show that as a change. Fix planned in WP-17 (A17-07, A19-09).
- The older verification audit rows (`SourceActivity`, `Background`, …) use four decimals; the new rows use the full value. A change below 0.0001 in those older rows is not logged.
- The three merged worktrees and branches (`wp-00` … `wp-03b` under `.claude/worktrees/`) can be removed.
