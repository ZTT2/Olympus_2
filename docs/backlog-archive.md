# Olympus Backlog Archive

Verified or won't-do entries moved from [backlog.md](backlog.md), newest first, in the
same entry format. Agents: do not read this file unless asked or checking whether a
problem was seen before (`grep -n` first).

### ADD-013 · Test Suites: build the base test suites (rad room, then CT, then the rest)
- Kind: ADD
- Status: verified (4065e164, report layouts on claude/report-gaps; verified by the user 2026-12-08)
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
- Notes: ASK: where do the tests, limits and formulas come from (the company's current procedures or spreadsheets)? No limits filled from memory. DONE 2026-12-08: all 19 unit modalities in `Data/Modalities.cs` have a practice suite and report template built from the practice's Excel templates (`PracticeSuites/`), shipped as the built-in "Practice defaults" release since 2.16.0. Limits came from the practice spreadsheets, not memory. Remaining small gaps per modality are listed in `PracticeSuites/README.md`.

### CHG-012 · Testing: data input on one sheet, each test on its own tab
- Kind: CHG
- Status: verified (a65afa5a; verified by the user 2026-12-08)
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
- Notes: Builds on input pages (ADD-006). ASK: which "few additions" to the test editor? Mockups before building. DONE: the testing dialog has a Data Entry tab with all inputs, one tab per test section and a Side by side layout (a65afa5a).

### BUG-001 · Tests: a demonstration image series is sometimes not saved
- Kind: BUG
- Status: verified (bb940add; verified by the user 2026-12-08)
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

