# Olympus: plan to address the code review of 20 November 2026

Source: `docs/code-review-2026-11-20/` in the repository (commit `6fecf08`; code reviewed at `0d8c37f`, version 2.9.3). Finding ids (A14-21, T03-01 …) are the ids used there. Architecture decisions are cited as "architecture decision D59"; this plan's own open points are **Q1, Q2 …** so the two never mix.

Status: **draft for your approval. Nothing is built.** Committed to the repository on 20 November 2026 for review. How it was checked: [plan-iteration-log.md](plan-iteration-log.md). The same text is in the Claude project as `claude/code-review-fix-plan.md` (two parts).

## 1. Goal and scope

Fix every confirmed bug (three wait on an answer from you: Q1, Q8, Q18). For every bug the review could only call "plausible", first write a test that shows it; fix it if the test fails, close it if not. Remove the avoidable work in the paths where a measurement shows it matters. Merge duplicated code where the copies are really the same. Do it without changing behaviour users rely on, without rewriting a signed record, and without ever leaving the main branch in a state that does not build or pass its tests.

In scope: all P1 and P2 findings; the P3 findings by triage (WP-00t) and sweep (WP-50); dead code; the test projects.

Out of scope: new features; the sync client; the findings the verification refuted or found to be by design: A02-02, A04-24, A10-02, A11-03, A13-02, A21-03 (as an access bug; its hardening is in WP-04) and A15-01 (as a pass rule). The review's notes carry the reason for each.

**What changed between the review and this plan.** The plan was checked against the code by fresh reviewers, and several of the review's suggested fixes turned out wrong or incomplete. Where the plan differs from the fix a finding suggests, follow the plan; each work package says why.

## 2. Rules every work package follows

These restate AGENTS.md; AGENTS.md wins if they differ. **In this plan "you" is always the owner** (who approves the plan, answers the questions and merges branches); the agent doing the work is "the lead".

1. **One work package (WP) = one task = one branch** in a worktree under `.claude/worktrees/`; you merge. Claim the files in `.agent-claims.md` in the main checkout first, and remove the claim when you commit or stop. Commit when the final check is green (and at milestones where the build and the touched tests are green), push every commit, never commit a red build. The tier in the tables is the plan's estimate; the lead recounts when it re-finds the code (three files or fewer and no schema, access or page change is small) and runs the WP at the tier it really is, saying so in one line.
2. **Test first.** A bug fix starts with a failing regression test named for the behaviour. A refactor starts with characterisation tests of the code being moved, green before the move. A speed change starts from the WP-20 baseline and ends with the new number.
3. **Re-find before you fix.** Line numbers are from `0d8c37f`. Re-read the code and confirm the finding still holds. One that no longer reproduces is closed with a note, not "fixed". Findings marked *plausible* or *not verified* get a reproducing test first; no reproduction, no change.
4. **Existing tests are evidence.** A test that pins today's behaviour is changed only on purpose, and the report names it and says why. A test that goes red unexpectedly is a finding: stop and report it. "The WP report" is AGENTS.md's five-line report; when a list is needed (changed tests, affected records, baselines) the branch hands it over in the report and the lead copies it into `STATUS.md` after the merge.
5. **Final check per WP:** `dotnet build Olympus_2.sln -nologo -v q --no-incremental -warnaserror`, then the full `dotnet test`: 0 errors, 0 warnings, every test passing (WP-00 makes that true). Simulation WPs that say so also run the explicit tier in Release.
6. **Version:** each WP branch that changes the app raises the patch number once, in `Olympus_2.csproj` and both strings of `Packaging/macOS/Info.plist`, as its last commit; when `master` has moved, the lead redoes that commit with the next number on rebase. Docs-only and test-only WPs (WP-00, WP-00t, WP-40 to WP-42) do not bump; WP-12 bumps only if the desktop project changes. "Version" in rule 9 means the simulation's own version numbers, not this one. No minor bump is expected.
7. **Docs in the same change:** `glossary.md` for a new or renamed concept (check "Overloaded words" first); `architecture.md` (a §12 row removed when its debt is fixed; a decision-record row when a rule changes); the file's subsection in `docs/architecture/` when a file or public member is added, removed or renamed. A WP's "Docs" line is the minimum, never the whole list. `docs/code-review-2026-11-20/STATUS.md` is written **only by the lead, after the merge** (that is when the hash is known), so branches never conflict in it. Out-of-scope findings go in the report's `Later:` line; the lead copies them to `STATUS.md`, not to `docs/backlog.md`.
8. **Stop rule, and what approving this plan approves.** Your approval is the go-ahead AGENTS.md asks for, for exactly these: *access:* administrator-only restore and demonstration data in the services (WP-04); the Shielding review list and Recalculate for administrators and physicists (WP-01a); key-image writes moved to `SetKeyImage`, with the same refusal on signed tests (WP-03c); *audit:* the new rows (WP-03a, WP-03b, WP-03c, WP-01a, WP-07 if Q5b(a)); *architecture.md:* decision rows for the lead-equivalent rule (WP-01a), designer validation after a pause (WP-22a), the process-wide parse cache (WP-21a); edits to D24, D27, §1, §5, §6.1, §6.2, §6.7, §12, §13, and D19 (WP-08b or its note); *new documents:* `plan.md` and `STATUS.md` in the review folder; *visible changes:* those behind a question, new test ids from the library (WP-09b), unified Set-up wording (WP-33c). **No WP adds a table, a column or an index.** No WP moves database reads off the UI thread or turns off inline loading (architecture decision D48). Anything else of this kind stops and asks.
9. **Simulation versions:** a change that alters a stage's output for the same inputs bumps the narrowest version that covers it, and says so in `STATUS.md`; a change that does not must not bump anything, because every cache key contains the physics version and a bump re-runs minutes of Monte Carlo per study. WP-11a, WP-27 and WP-35 bump nothing.
10. **Signed and approved records are never rewritten by a fix.** They are listed and flagged; a person amends them through the normal path with a reason.
11. **Who does what:** the lead (the most capable model, as orchestrator) plans each WP, re-finds the code, reads every diff and runs the final check. Where the "Who" column says "lead" it does the work itself; where it names a model, that sub-agent implements (your approval of this plan allows that): "Sonnet" for mechanical or well-specified work, "Opus" where design judgment is needed. Any WP that touches regulated data, physics, SQL or access rules is also reviewed by a second model with fresh context before merge. A brief gives the WP text, the finding's notes and the glossary, architecture and code excerpts needed (sub-agents do not open the big docs); it says: build and run the filtered tests, do not commit or push, return at most 10 lines.
12. **Debt ratchet:** no WP raises `catch-count.txt` or adds a file over 800 lines (new code goes in a new file or partial). Commands use `Try` / `TryAsync` / `Attempt`, never a new `catch (Exception` in a view model. A WP that removes catches reports how many; the lead lowers the count once, in the merge.
13. **UI check:** a WP that changes a screen's layout or adds a dialog, banner or control does AGENTS.md §5 before its final check: screenshot each changed screen at the default window size, review it, fix the high-priority findings, the rest to `Later:`. No new colours, fonts or spacing; styles come from `Styles/Controls.axaml`. If the lead cannot take screenshots it reviews the XAML and asks you for one. Only one Olympus runs at a time, so UI checks are done one at a time. Each new load state also gets a load-failure test. WPs marked "UI check" need it; label-only changes do not.
14. **Scans of stored data** never touch the live database (AGENTS.md §6 forbids scripts on it, and even a read-only open of a live WAL file touches it). A scan runs on a copy of the newest file in the Backups folder, which you copy somewhere for the lead (or allow it to stage), opened read-only by an explicit test or small tool that takes the path as an argument, and reports counts and record ids only: no names, no patient data. A scan waiting for a copy blocks only the step that needs it.
15. **Writing tests:** read CODEBASE.md §13.4 and §14.3 first. The test database has no suites and no calendar tables unless asked for (`Create(includeSuites: true)`, `CalendarTaskRepository.EnsureTables()`). Restore every static a test changes (Backups folder, protocol folder, culture, signed-in user) in `finally`. New write methods join the client-refusal guard tests (the `ClientWriteRefusal*Tests` classes).

## 3. Questions for you

Work that does not depend on an answer starts without waiting. **Only Q1 holds back a fix (WP-01b), and only that one.** Every other question has a default that is used if you say nothing; you can change one at any time before the WP it names is merged. Four defaults mean "not built until you say": Q8 (WP-08b), Q15 (WP-35), Q18 (WP-34b) and the report half of Q11. Questions that the code or an existing rule already settles were removed after review (how deep the audit goes, the duplicate-serial rule, who may restore, the database file, where photos are decoded, sign-in back-off numbers); the choice made is written in the WP.

| # | Question | Options | Recommendation | Blocks |
|---|---|---|---|---|
| Q1 | A14-21, Custom preshielding only. A primary barrier of a non-lead material with "Custom" preshielding, that is material already in the beam path, typed by hand (say 30 mm on a concrete wall). Today the lead-equivalent line subtracts the 30 as **30 mm of lead**, so the lead equivalent collapses to 0. What should that line credit? | (a) The lead that attenuates the same as the custom thickness of the wall material, using the same attenuation curves the program already uses for this barrier: 30 mm concrete = 0.33 mm Pb at 80 kVp, 72 mm = 1.03 mm Pb at 100 kVp. NCRP 147 Table 4.6 gives 0.3 and 0.85 for its own cases, so fit-based values run up to about 20 % above the table. (b) No lead credit for Custom at all: the most conservative, giving a larger lead equivalent. Either way the typed number is read as mm of the wall material, as the barrier line already reads it; if someone meant mm of lead this gives less credit, never more. | (a). **No default: WP-01b waits for your answer.** The rest of A14-21 (WP-01a) does not. | WP-01b |
| Q2 | A14-21: designs saved before the fix. Design reports are recalculated when printed, so after the fix every printed report, including one a **client** prints from an Approved design, shows the corrected lead equivalent. | (a) Every copy, client copies included, prints the corrected value with "Lead equivalent recalculated <date> (software correction); value when approved: <old> mm Pb". The physicist's review list ranks possibly under-shielded barriers first. Draft designs can be recalculated from the list in one step (one audit row per changed value); other designs change only through the normal edit. A new verification takes the corrected value; existing verifications keep their snapshot and show "design value since corrected to <new>". (b) As (a), but client copies of an affected Approved design print "Under review by your physicist" in place of both numbers until the physicist marks the barrier reviewed. | (a): a number known to be understated is never printed, and the old value stays visible. Default (a). | WP-01a, WP-07b |
| Q5 | A18-19, A05-04: on a computer set to a language that writes 7,5 for seven and a half (German, French, Dutch …), reference-model numbers and lists typed with a comma are stored wrongly today ("7,5" can become two values, 7 and 5). Does any installation run in such a language? | (a) Accept "7,5" and "7.5" when typing, store one form, and show the number the way the computer's language writes it. A typed list on such a computer is separated by ";" or new lines, and printed lists there show "7,5; 8" in place of "7.5, 8". (b) Refuse a typed comma with a message ("use a point"). | (a). Default (a). If no installation uses such a language, nothing you see changes. | WP-07 |
| Q5b | Values already stored with a comma | (a) An administrator can correct the unambiguous ones from a list in the app (a Number field with exactly one "," and no "."): one audited change each, never at start-up, never in a signed session; lists are only flagged for a person to fix, because a list already split from "7,5" into "7; 5" cannot be recovered. (b) List everything and correct nothing. | (a). Default (b). You are asked again with the counts from WP-07's scan (how many values, in which models, any in signed sessions) before anything is corrected. Until then old values keep reading as they do today. | WP-07 |
| Q6 | A14-15: meter import when the file's unit differs from the field's unit | (a) Treat synonyms as equal (kV and kVp, mmAl and mm Al, µ/μ/u); fill as today when either side has no unit; convert only between sizes of the same unit (mGy and µGy, s and ms), exactly; refuse, with the reason listed, only when both units are known and the quantities differ. (b) Refuse on any difference. | (a). Default (a). (b) would refuse imports that work today. | WP-07m |
| Q8 | A16-09: the phantom material overrides file (architecture decision D19) is never read by the app | (a) Wire it in (WP-08b): the simulation uses the overridden materials everywhere, and a study made with them says so in its DICOM comment. (b) Remove the feature and retire D19. | (a). Default: neither. WP-08b is not built, and architecture.md gets one line saying the overrides are not applied yet. The app never writes this file, so (a) changes numbers only for someone who creates it by hand. | WP-08b |
| Q9 | A14-12: "Open" on an attached file hands any file type to the operating system | (a) Open only the types Olympus lets you attach: pdf, doc, docx, xls, xlsx, ppt, pptx, rtf, txt, md, csv, dcm and images (png, jpg, jpeg, gif, bmp, webp, tif, tiff, heic). Anything else (programs, scripts, shortcuts, html, svg, macro-enabled docm / xlsm / pptm) offers "Show in folder". Older .doc, .xls and .ppt files can hold macros too; Office asks before running them. (b) As (a) without doc, xls and ppt. (c) Leave as is. | (a). Default (a). | WP-08 |
| Q11 | A09-01 follow-on: what "Previous" means after a partial retest | (a) "Start from last", the editor's Previous values and the report's Previous and Change columns use the newest result stored for each test, looking back through earlier retests, for sessions not yet signed. A signed session's report keeps today's rule, so reprinting it gives the same page. (b) Fix only "Start from last"; leave Previous as it is and document it. | (a). Default (b) until you answer, because (a) changes report content. | WP-09a |
| Q13 | A14-22: the radionuclide overrides file cannot be read at all | (a) Block nuclear medicine shielding calculations and reports with a message until the file is fixed or removed (as shielding constants do). (b) Use the built-in values, with a banner on the screen and a note on the printed report. | (a): a deliberate correction must not be dropped without notice. Default (a). | WP-08 |
| Q15 | A13-03: the photon-transport loop exists twice (scatter and dose). Merge them? | (a) Leave two loops; note the duplication in `STATUS.md`. (b) Merge (WP-35), accepted only if scatter and dose come out bit-identical for fixed seeds against the old code; if that cannot be reached, stop and keep two loops. A merge that changes results would make an old study's next reconstruction differ from its stored series for the same seed. | (a) for now: high risk, no user-visible gain. Default (a): WP-35 is not built. | WP-35 |
| Q16 | Dead code (71 findings) | (a) A member used only by tests is deleted together with those tests, except physics, sync scaffolding and planned stages. Those come to you as a list in the WP-50 reports, each with one sentence on what it would have done; nothing on that list is deleted without your yes. (b) Delete nothing; list everything. | (a). Default (a). | WP-50 |
| Q17 | A11-01, A11-02: simulated studies already stored with an iterative-reconstruction image or a slice thickness that was saved wrongly | (a) List them and add a note on the study. (b) Accept it: they are simulated teaching data, not regulated records. | (b), with the list in the WP report. Default (b). | WP-11a |
| Q18 | A04-12: what "out of limit" means for a QC check. The QC grid, the Dashboard summary and the QC page's per-unit count compute it differently today. | (a) A check is out of limit only if its latest record in the current period failed, active checks only: the grid's rule, used everywhere. A fail re-checked and passed the same week no longer counts. (b) Any failing record this week counts, retired checks included (the Dashboard and per-unit count today); the grid changes to match. | (a). Default: neither. WP-34b is not built and the three places stay as they are until you answer. | WP-34b |
| Q19 | A22-25: "Add test" behaves three ways (ribbon button, Ctrl+N, Add To Suite) | (a) All three insert at the end of the selected test's section and clear a filter that would hide the new test; Remove selects the next visible test. (b) Keep the three behaviours and only share the code they have in common. | (a). Default (b) until you answer: (a) moves where the ribbon button inserts. | WP-34d |

## 4. Work packages

Tier is AGENTS.md's (S small, M medium, L large). "After" lists WPs that must be merged first, either because they depend on them or because they edit the same files. "Needs" lists the questions (§3) that must be answered, or defaulted, first. "Who" is the implementer; the lead reviews everything.

### 4.1 Phase 0: gate and safety

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-00 | Clean gate, the plan and its status file in the repository | - | S | lead | - | - |
| WP-00t | Triage of the P3 findings | - | L | Sonnet, lead reviews | WP-00 | - |
| WP-01a | Lead equivalent: no lead credit where the barrier got none; review list for saved designs | A14-21 | L | Opus implements, second Opus reviews the physics | WP-00, WP-03a, WP-03b | Q2 |
| WP-01b | Lead equivalent: Custom preshielding | - | M | Opus implements, second Opus reviews the physics | WP-01a | Q1 |
| WP-02 | A backup can never be written over the live database | A14-01, A14-02 | M | Sonnet implements, Opus reviews | WP-00 | - |
| WP-36 | TestSessionEditorViewModel.cs: one type per file | A20-06 | M | Sonnet | WP-00 | - |

#### WP-00: Clean gate, the plan and its status file in the repository

- Run the full `dotnet test` on `master` first and record every failing fact, with the machine's language setting. CONTEXT.md's note of 20 Nov says failures were seen in `ComputeSetupTests` and `ReferenceModelSeederTests`: check those first, but the list is whatever fails now. Fix each, or mark it `Skip` with the reason. From here on the gate is "every test passes".
- This plan is already in the repository as `docs/code-review-2026-11-20/plan.md`. Add `STATUS.md` beside it. This is the only branch that creates that file. It starts with a **Work packages** table: WP, state (not started / branch pushed `<branch>` / merged `<hash>` / closed: reason), and the P3 fold-ins for that WP; then one row per P1 and P2 finding (open / fixed in `<hash>` / closed with reason); later the WP-20 baselines and the lists WP reports hand over.
- Docs and tests only: no app version bump unless a test fix needs app code.

#### WP-00t: Triage of the P3 findings

Sort the 525 P3 findings outside the test projects (the 67 in `07-tests.md` belong to WP-40 to WP-42), except those already named in a WP. Nothing is fixed here. The decision uses the finding's text and file overlap only: *fold into WP-nn* when the finding's file is one that WP edits; *sweep* (cheap and safe, WP-50); *needs owner* (Q16); *close* only when the finding itself says it is by design or the review refuted it. "Not true any more" is settled in the sweep, not here. The result goes into `STATUS.md` (the sub-agent hands the table to the lead and returns a count per bucket). Before a WP starts, its fold-ins are in `STATUS.md`; a WP that started earlier gets none.

#### WP-01a: Lead equivalent: no lead credit where the barrier got none; review list for saved designs

**The fault, wider than the review said.** In `ShieldingConstants` the lead line subtracts a lead preshielding value the barrier line may not have had: (1) *Custom*: the typed mm of barrier material is subtracted as mm Pb (fixed in WP-01b, after Q1); (2) *table options on a material with no tabulated value* (steel, glass, gypsum, wood): the barrier gets no credit but the lead line takes 0.85 or 0.3 mm Pb. This WP fixes (2) and builds everything around saved records; it needs no answer to Q1.

**Rule.** The lead line credits exactly what the barrier line credited. `pre = 0` gives `prePb = 0`. A table option uses the tabulated lead value only when the material's own tabulated value was used. A missing lead fit still gives no lead equivalent (`null`), never a number.

**Tests first.** An affected barrier whose stored value said "existing is sufficient" shows the additional thickness and no Pass mark in the details pane. Steel + table option at 80 kVp: lead equivalent equals the no-preshielding lead equivalent. Lead barrier and the tabulated concrete cases unchanged. Missing lead fit gives `null`.

**Saved records (Q2).** What the stored value feeds: the design report (recalculated at print time, also when a client prints from the Client Report Viewer), the "additional shielding needed" line when existing shielding is typed in mm Pb, the specified thickness a physicist chose from it, and the "meets required" column of a verification (a verification's Pass/Fail is judged against the *specified* thickness, not this value).
- **"Affected"** = radiographic method; the old rule and the new rule differ for the barrier's current inputs by more than 0.005 mm Pb; and the stored value is within 0.005 of the old rule (so not yet corrected). The old rule is kept as a private `LegacyLeadEquivalent` used only for this, pinned by a test to today's output. A stored value that matches neither rule is shown as "stored value differs from the current calculation", with no version claim. Computed when the list or a design is opened: no schema change, the same after a restore.
- **Review list** on the Shielding page for administrators and physicists (clients cannot open that page): first the barriers whose specified or existing lead thickness is below the corrected lead equivalent ("possibly under-shielded: review"), then the rest, then verifications joined on design and barrier key showing the snapshot value beside the new one. Until WP-01b is merged it also lists every non-lead primary barrier with Custom preshielding above 0 as "lead equivalent understated; correction waiting for Q1".
- **Notes.** The editor, the Shielding page's details pane (its required text, additional-shielding text **and the Pass and Warning marks**, taken from a display row built from the recalculated value for affected barriers; the loaded barrier is never written to) and every printed design report show the Q2 sentence with old and new value.
- **Verifications.** A new one takes the value recalculated now: `BarriersFromDesign` builds the floorplan exactly as the design report does (from the design's stored floorplan, none when empty) and calls the report's own `CalculateBarrier` for each barrier, using the stored value only when the calculation fails. Tests: an Approved affected design seeds a verification with the new value; for a drawn radiographic design with two sources on the plan, the seeded value equals the value printed on the design report. Existing ones are never changed on open: they keep their snapshot and show "design value since corrected to <new>".
- **Recalculate**, started by a physicist from the list, Draft designs only: `EnsureCanEdit()` first; one transaction; one audit row per changed barrier under the design (action `Corrected`, field `Barrier <key> · RequiredLeadEquivalent`, old and new value) plus a reason row "A14-21 correction", through WP-03a's audit. Idempotent. Add it to the client-refusal guard test. Other designs change only through the normal edit.
- After WP-03b only because both edit the verification manager (`BarriersFromDesign`); after WP-03a because Recalculate writes its audit rows.
- Version 2.9.3 opening the same data writes the old value back on save; the list finds it again.
- Docs: glossary rows for the review list and "corrected"; an architecture decision row for the rule; §6.1 for the new write. UI check (rule 13).

#### WP-01b: Lead equivalent: Custom preshielding

The second half of A14-21, built once Q1 is answered.
- **Q1(a):** `prePb` is the lead thickness whose transmission (the lead fit of this call) equals the transmission of the custom thickness in the material (the material fit of this call). **Q1(b):** `prePb = 0` for Custom.
- **Tests first (for (a)):** a hand-computed pin: 80 kVp, concrete, Custom 30 mm gives `prePb = 0.330` and `leadEq = xl - 0.330` (to 1e-3); the identity `Transmission(prePb, lead fit) == Transmission(custom, material fit)` to 1e-9. Do **not** assert equality with the Table 4.6 lead value.
- **Make the unit visible.** The custom field is labelled "mm of <material>"; the step text and the report print `x_pre = 30 mm Concrete (custom) → 0.33 mm Pb (80 kVp fit)`.
- WP-01a's review list, notes and Recalculate now cover the Custom barriers with real numbers (the legacy rule already describes them); the "waiting for Q1" label goes.

#### WP-02: A backup can never be written over the live database

- One helper `BackupService.IsLiveDatabaseFile(path)`, used by `BackupTo` and by `Restore` (which has its own check today). True when the target, after resolving `..`, links (per path segment) and Unicode form, equals `P`, `P-wal`, `P-shm` or `P-journal` for `P` in the current database path and both configured database locations (`GlobalConfig.dbLocation_prod` and `dbLocation_test`), read at call time, compared ignoring case. **Nothing else in the data folder is refused**: the Backups folder must keep working, because scheduled and exit backups and Restore's own safety copy all go through `BackupTo`. (The live file is `Olympus2_Test.db`; see WP-13.)
- `BackupTo` throws `InvalidOperationException` with a sentence for the user when the helper is true; the Admin page shows it.
- Write to `<target>.<guid>.partial` in the target folder, then move over the target. In `finally` delete the partial file and its `-wal`/`-shm`. Delete a stale `<target>-wal`/`-shm` before the move. `Prune` removes `*.partial` files older than one hour. Assets ZIP: written to its own `.partial` file and moved over, like the database; when the asset step throws, delete the partial and the old ZIP so a new database is never paired with old assets (an empty asset set already removes the old ZIP). `Restore` keeps writing the live database in place; it is not converted.
- `BackupTo` takes the same gate as the other backup entry points (closes A14-02 from the P3 list).
- **Tests first** (in the existing backup tests, resetting the backup state before and after; an internal test hook, null in production, makes the copy fail after the partial file exists): picking the live file is refused and the file is byte-identical; `..` segments, different case, a symlinked folder (Unix only); a copy that fails after the partial file exists leaves the old target byte-identical; `CreateBackup` into Backups still works; the existing Admin backup test stays green.
- Does not wait for WP-40: its tests use only existing helpers.

#### WP-36: TestSessionEditorViewModel.cs: one type per file

A mechanical move of the eight non-editor types to their own files, no code change. The editor class alone stays about 1,060 lines, over the 800-line limit: leave its line in `long-files.txt` (do not run the ratchet update), change only the sentence about this file in architecture.md §12's Size row, and add the eight new files (each under 800 lines) to `docs/architecture/`. Run it **straight after WP-40, before WP-09a, WP-07, WP-07m, WP-21b and WP-21c**, so their diffs land in small files. Moving the pickers and image decoding out of the view models is **not** done: ten view models share that pattern; changing it app-wide is a separate decision for another day.
- Raises the patch number as usual (rule 6).

### 4.2 Phase 1: correctness

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-03a | Audit every shielding design input and barrier value | A05-02 | M | Opus | WP-00 | - |
| WP-03b | Audit amended shielding verifications | A04-17 | M | Opus | WP-03a | - |
| WP-03c | Key images of a signed test | A04-23 | M | Opus | WP-03b | - |
| WP-04 | Access and uniqueness rules checked in the managers | A05-01, A20-02, A17-28 | M | Sonnet implements, Opus reviews | WP-00, WP-02 | - |
| WP-05 | One transaction per user action | A20-03, A23-04, A19-01 | M | Opus | WP-04 | - |
| WP-06 | Editors work on a copy; site photos cannot overwrite each other | A19-03, A20-01, A19-02 | M | Sonnet implements, Opus reviews | WP-05, WP-08 | - |
| WP-07 | Typed numbers and stored numbers | A18-19, A05-04, T05-01 | L | Opus | WP-00, WP-36, WP-09a | Q5, Q5b |
| WP-07b | Thickness text: no silent reading of ambiguous entries | A15-02 | M | Opus, regulated review | WP-01a, WP-08 | Q2 |
| WP-07m | Meter import keeps units | A14-15 | M | Opus | WP-00, WP-36, WP-09a | Q6 |
| WP-08 | Failures that vanish: data files, key images, imports, underlay, Open | A14-22, A15-20, A15-13, A18-28, A14-12, A14-17 | M | Sonnet implements, Opus reviews | WP-00, WP-01a | Q9, Q13 |
| WP-08b | Phantom material overrides take effect (only if you choose it) | A16-09 | M | Opus | WP-08, WP-11a, WP-11b, WP-26 | Q8 |
| WP-09a | Start from last follows the retest chain | A09-01 | M | Opus, regulated review | WP-00, WP-36 | Q11 |
| WP-09b | One rule for a free test id | A08-01 | S | Sonnet | WP-00 | - |
| WP-09c | Open Suite and Edit Draft reach the draft; notes boxes keep what is typed | A23-01, A22-26 | S | Sonnet | WP-00 | - |
| WP-09d | Editing a test id keeps its own input page and nobody else's | A23-03 | S | Opus | WP-00 | - |
| WP-09e | Column formula editor validates with the real context | A22-10, A22-11 | M | Opus | WP-00, WP-09d | - |
| WP-09f | Test Suites commands report their failures | A22-01, A22-15, A22-18, A23-02 | M | Sonnet implements, Opus reviews | WP-05, WP-09b | - |
| WP-09g | One owner for the suite and template file pickers | A27-01 | S | Sonnet | WP-09f | - |
| WP-10a | Shell: deferred navigation keeps its wiring; pages are released | A18-01, A17-01 | S | Opus | WP-00 | - |
| WP-10b | DICOM viewer: events from hosted dialogs, capture loss, save errors | A25-01, A02-11, A18-22 | M | Opus | WP-00 | - |
| WP-10c | Simulation dialogs: newer-schema rows, delete order | A24-10, A24-16 | S | Sonnet | WP-00 | - |
| WP-10d | List shortcuts leave keys to focused buttons and combo boxes | A02-32 | S | Sonnet | WP-00 | - |
| WP-10e | Guarded paste in input page entry | A25-02 | S | Sonnet | WP-00 | - |
| WP-10f | Floorplan: capture loss mid-draw | A02-17 | S | Sonnet | WP-00 | - |
| WP-11a | Simulation pipeline: iterative cache key, slice thickness, ADMIRE-style on empty slices | A11-01, A13-01, A11-02 | M | Opus | WP-00 | Q17 |
| WP-11b | Simulated series tags, long names, GPU probe, noise-free CNR | A16-10, A15-14, A10-01, A11-04 | M | Sonnet implements, Opus reviews | WP-00 | - |
| WP-12 | Sync service: sign-in back-off; the backup job survives a file error | A09-02, A09-03 | S | Sonnet implements, Opus reviews | WP-00 | - |
| WP-13 | Database selector says what it does | A01-01 | S | Sonnet | WP-02 | - |

#### WP-03a: Audit every shielding design input and barrier value

Per architecture.md §6.2 (regulated data is audited, one row per changed value, in the caller's transaction):
- Extend `ShieldingManager.UpdateDesign`'s `RecordChanges` list with every scalar input (patients per week, workload per patient and distribution, beam kVp, tube output, CT head and body procedures and DLP, CT kVp, contrast repeat percent, the NM hourly check, the outside fields).
- One row per changed barrier value, **under the design** (entity `ShieldingDesign`, the design's id, so the entry carries the design's sync identity), field named `Barrier <WallId, else name#n> · <field>`: distance, occupancy, use factor, design goal, material, thickness, preshielding and its custom value, specified thickness, required-by-designer, required thickness, required lead equivalent; "added" and "removed" rows for barriers. The floorplan is one "changed" row, not the blob. Audit text names records by label, never by local row id.
- Storage stays delete-and-reinsert (architecture decision D24); only the audit grows. Barrier match key: `WallId`, else name plus its position among barriers of that name. Test with two barriers of the same name; extend the existing audit test (it checks only Status and Revision today).
- Docs: D24's row and §6.2; a glossary row for the field naming.

#### WP-03b: Audit amended shielding verifications

- **Stable keys for old points, without writing to them.** Old verification points have a NULL `PointKey` and the reader gives them a new random key on every read, so a per-point diff is impossible. Replace the random fallback with a deterministic one (`legacy-<row id>`): row ids do not change between the "before" read and the editor's read, so an amendment's diff matches its points, and the amendment's own save then stores the keys. No migration, no write to a signed row (rule 10), nothing to redo after a restore. Test (build an old-shape row by inserting a point with a NULL key): amend a signed verification, change one reading, exactly one point audit row.
- **Verification amendments.** In the same `RecordChanges` call, audit the header fields missing today (pass fraction, reference tolerance, detection mode, source activity unit and dates, meter calibration due, maximum reading and serial number, X-ray mAs and filtration, result reason) and one row per changed child value **under the verification** (entity `ShieldingVerification`), fields `Point <PointKey> · <field>`, `Void <VoidKey> · <field>`, `Item <barrier>/<code> · <field>`, and `Barrier <BarrierKey> · <field>` for every verification barrier value, with "added" and "removed" rows. No new table, no sync-catalogue entry. Put this code in a new partial file: the manager is close to the 800-line ratchet.
- Docs: architecture decision D27's row and §6.2.

#### WP-03c: Key images of a signed test

`SaveAnnotations` is the viewer's debounced measurement autosave and must keep working on signed series; today it also deletes and re-inserts the key-image rows, which is how a stale viewer copy can silently undo an amended "Show in report".
- `SaveAnnotations` refuses a row marked as a key image and deletes only non-key rows of the slice, leaving stored key rows in place.
- New `ImageSeriesManager.SetKeyImage(int seriesId, int sliceIndex, SavedAnnotation? key)`: on a series linked to a signed test it refuses any change with the existing signed-key-image message (**today's rule, not loosened**: key images of a signed test cannot be added or removed; the existing refusal test keeps its assertions and only its call moves). Otherwise it audits every key-image field that changes (presence, show in report, window, look-up table, geometry). "Show in report" on a signed test stays the one amendable key-image change, through `SetShowInReport`.
- The viewer's Mark as key image command calls `SetKeyImage`; saving a slice stops adding the pane's key row.
- **Named, intended test edits (rule 4):** the helpers and tests that create key images through `SaveAnnotations` move to `SetKeyImage` (`ReportImagesTests.MarkKey`, `SavedSliceMappingTests`, the key-row cases of `ImageSeriesManagerTests`, the refusal half of `PlanBReviewFixTests`).
- **Tests first:** an unsigned series flips Show in report, then autosaves a measurement, and the flag stays; a key row passed to `SaveAnnotations` is refused; `SetKeyImage` on a signed series is refused with the signed-key-image message and writes nothing; a key row's id no longer changes on autosave (set Show in report by an id read before an autosave, after it). `SetKeyImage` joins the client-refusal guard tests.
- Docs: architecture.md §6.2. No layout change, so no UI check.

#### WP-04: Access and uniqueness rules checked in the managers

- `CalendarTaskRepository.Approve(int taskId, User actor)`: refuses unless the actor can edit and is an administrator, stores `actor.UserId`; same shape as the board writes (actor last). Update both call sites; test that a physicist actor is refused. (Hardening for A05-01 and the refuted A21-03: both callers already check.)
- Serial numbers and site names are documented as unique. `EquipmentManager.EditUnit` returns `bool` like `AddUnit` and, in the same transaction, refuses only when the serial number **changes** to one another unit uses. Units that already share a serial stay editable; **the WP report lists them for you**. The unit editor shows Add's message on the edit path. Rewrite the existing test whose set-up edits into a shared serial; add a test that a unit already sharing a serial can still be edited. No index.
- Restore, `RestoreAssets` and demonstration data add and remove require an administrator in the service, matching the Admin page, which already opens only for administrators. One check at each public entry; the internal call from `Restore` to `RestoreAssets` skips it. Update architecture.md §6.1 and the guard tests.
- View-model checks stay, for the message. After WP-02 (both edit `BackupService`).

#### WP-05: One transaction per user action

House shape: managers are static, each public method opens its own connection and transaction; shared work goes through `internal` overloads that take a `SqliteTransaction`. There is no `Db.InTransaction`.
- **Account save.** `UserManager.SaveAccount(User user, string? newPassword, IReadOnlyCollection<int> clientSiteIds, int? pinReleaseId, bool pinChanged)`: administrator check first, username check inside the transaction, then user, sites and pin through new internal transaction overloads of `ClientAccess.SetSites` and `ReleaseManager.SetPin` / `ClearPin` (the public ones call them). Add it to the §6.1 guard tests. Regression test: a failure in the site write leaves no user row.
- **New Draft From.** Add `bool replaceExistingDraft = false` to `SuiteManager.CreateDraft` and `ReportTemplateManager.CreateDraft`; each deletes the old draft and inserts in one transaction. The shared list base class gets one `CreateDraftFrom(row, replaceExisting)`; `DeleteOwnerDraft` goes. One test per manager: a create that fails after the delete leaves the old draft in place.
- **Task save.** `SaveTask` writes each inserted attachment's id back after commit (and resets them on failure, as it does for the task id). Test: the card move fails, Save is pressed again: one attachment row, one audit row.

#### WP-06: Editors work on a copy; site photos cannot overwrite each other

- **Copy, then apply.** `Clone()` for `Sites`, `Units` and `TestInstrument`; for `CalendarTask` a copy constructor that copies data properties only (it is an observable object). A reflection test per model checks every public settable property is copied. The editor binds to the copy and copies back into the live object only after the manager returns success. The task editor applies the copy as soon as `SaveTask` succeeds; the card move is a separate step. (The shielding design editor has the same habit: WP-34c.)
- **Site photos.** Use the unit editor's existing pattern: `Sites/<SiteName>_<8-character id>.png`, written before the save, deleted if the save fails; the replaced file is deleted after success only when no site row uses it. Old files are not renamed. A restored older database may then show no photo for a site whose file was replaced; the asset backup still has the file. Do not change the sync catalogue's photo-path rules here: record in architecture.md §12 that they no longer describe the file names (the unit rule is already stale).
- `SiteEditorViewModel` shows `AddSite`'s refusal as a name error, not "Site added successfully". Renaming a site to an existing name follows WP-04's rule (refused only when the name changes to one in use).
- A17-19 (stale card photo) is fixed in WP-31. UI check (rule 13) for the editors touched.

#### WP-07: Typed numbers and stored numbers

**Principle.** Nothing that is stored and reads as a value today may read as a different value afterwards, on the machine that wrote it. This WP changes how *new* input is typed and stored, and stops ambiguous stored text being rewritten behind the user's back. Four review rounds each found a rule here that broke something readable, so the first step is tests, not rules.

**Not touched.** Test readings: `TestInputViewModel.NormalizeNumber` stores invariant text; `ReadingKeys.ParseNumber` and `UnitAttributeReader.ValueOf` read invariant by design; `TestFormat.TryParse` stays the typed-input reader (current culture, then invariant), so under en-US "1,5" is still not a number. The evaluators keep today's reader for stored readings. The tests that pin all this stay unchanged, by name: the schema-two contract tests, `In_en_US_a_comma_reading_is_not_a_number_and_never_becomes_15`, and the unit-attribute reader tests.

0. **Characterisation tests first.** One table-driven test per reader (reference Number field, reference number list, test reading, dose input), run under en-US and de-DE, pinning today's reading of: "7.5", "7,5", "-0,5", ",5", "7,", "1,5E-3", "0,125", "1,000", "12,500", "125,000", "1.000", "12.500", "70, 80, 100", "70,80,100", "0.6,1.2", "7; 5". Any later step that changes a row says so in the report, with the reason.
1. **Scan (rule 14), before steps 3 to 5:** reference-model and component Number values holding "," and no "."; number lists holding ","; numeric test inputs holding ",". Counts and ids go to the lead for `STATUS.md`; Q5b is asked again with them.
2. **One helper**, in `Models`: promote `PageClipboard.ParseNumber` to `ParseTyped(text, culture)` (value plus an "ambiguous" flag) and add `ParseStored(text)`. **`ParseStored` is today's reader exactly (current culture, then invariant); only when that gives no value does it try one more rule:** text matching `^[+-]?\d+,\d+$` (optional sign, digits, one ",", digits) is read as a decimal comma. So nothing that reads today can change or stop reading; the only new readings are texts that are no value today on an English machine ("7,5", "-0,5", "0,125" become 7.5, -0.5, 0.125). "1,000", "12,500" and the like keep today's reading, are listed by the scan and change only through Q5b. Reference fields and the five duplicate parse helpers (`TestEquipmentViewModels.TryParseNumber`, `DoseWorksheet.TryNumber`, `VerificationText.Parse`, `ShieldingDesignEditorViewModel.ParseNumber`, the number setter of `PropertyFieldViewModel`) call `ParseStored`, **not** `ParseTyped`: `DoseWorksheet` re-reads stored dose inputs every time a dose report is built, and must keep reading them as it does now. `ParseTyped` is used only where the reference-field editors normalise a value as it is typed. File formats stay invariant and use neither: DICOM decimal strings, JSON, the formula lexer, report layouts. The Simulation library keeps its own invariant-only copy. Typed-input sites not fixed here are listed for `STATUS.md`.
3. **Reference fields (Q5):** editors normalise Number fields and list items when typed. New lists are written "; "-joined invariant, so a "," never appears in a list the new code stores. The stored-list reader keeps today's split (";", new lines and ",") except for one form, exactly one "," with no ".", ";" or space ("7,5"), which is ambiguous: it keeps today's reading (two items) and is listed by the scan. **Ambiguous stored text is never rewritten by opening and saving:** `Upgrade` stops splitting it, and the list editor (and the component editor and CT protocols) shows it as one chip marked "check: 7,5 may be one number" and writes the stored text back unchanged unless the user edits that field. Test: a model whose list is "7,5"; open it, change another field, save; the stored text is still "7,5" and the scan still lists it. Display swaps the decimal mark in the stored text and never round-trips through a double.
4. **Correcting stored values (only if Q5b(a)):** an administrator's action from a list on the reference-model screen: one transaction, audited as `Corrected` with a reason row, idempotent, never at start-up, never from a script, never in a signed session. Version 2.9.3 reads a corrected "7.5" correctly in every culture. Numeric test inputs holding "," found by the scan go to Q5b with the rest; nothing about how readings are read changes here.
5. T05-01 (P3): re-find; close it (the test project pins en-US) or fix it in one line.
- Tests use the scoped `TestCulture.Use("de-DE")` helper from WP-40. UI check (rule 13) for the editors and the list screen.

#### WP-07b: Thickness text: no silent reading of ambiguous entries

- **Rule:** the unit must be followed by a non-letter or by "pb" / "lead"; lead equivalence comes only from that group directly after the unit; trailing text holding another number is rejected. Every existing parser test row stays (including "6 in concrete" = 152.4 mm); add "6 masonry" (must not read as 6000 mm) and "2 in gypsum, lead-lined door" (not lead).
- **Before merging (rule 14):** run the old and the new parser over every stored thickness and specified thickness in the scan copy and list the designs and verifications whose reading changes.
- The parser feeds verification Pass/Fail and the "additional shielding needed" line, so a changed reading changes a reprinted report. Changed designs get Q2's treatment (the same note, with the reason "thickness text re-read") and appear on WP-01a's review list under their own reason, separate from the A14-21 rows. A Complete or Signed verification's stored result is not re-evaluated; it is listed for the physicist.
- Keep the old parser as a private `LegacyThicknessParser`, pinned by a test to today's output; a barrier or verification is listed with the reason "thickness text re-read" when the old and the new reading of its current text differ. (The scan only gives the counts before merging.)
- After WP-08 as well: both add a reason to WP-01a's review list and a note to the design report.

#### WP-07m: Meter import keeps units

A mGy file fills a µGy field unchanged today: a factor of 1000 in a recorded value. This does not wait for WP-07's scan.
- Unit synonyms (kV and kVp, mmAl and mm Al, µ / μ / u). When either side has no unit, fill as today. Convert only within one quantity's prefix family (Gy, Sv, Gy/min, s and ms), with `decimal` or by moving the decimal point in the text, never a double multiply: 2.01 mGy into a µGy field gives exactly "2010". Refuse only when both units are known and the quantities differ; each refusal is listed with its reason ("Dose: file mGy/s, field mGy/min, not filled").
- The CSV path uses the delimiter detector.
- `MeterImport.Apply(TestSession, …)` has no production caller: delete it with its test.
- After WP-36 and WP-09a (same editor files). UI check (rule 13) for the refusal list.

#### WP-08: Failures that vanish: data files, key images, imports, underlay, Open

- **Radionuclide file (A14-22, Q13).** Read it the way `PhantomMaterialOverrides` reads its file: names ignore case, comments and trailing commas allowed, a per-entry problems list, a bad entry skipped and the rest kept, lead layers checked positive and increasing, unknown members reported (not rejected: working files carry extra keys). A file that cannot be parsed at all follows Q13. Problems show on the nuclear medicine screens and in Settings. A file the 2.9.3 reader silently ignored will now take effect and change NM numbers on reprint: say so once, naming the file and how many entries now apply, and keep the "user-entered values" mark on the screens and report. Test: a file with a comment and a trailing comma is ignored by the old reader (pinned) and applied by the new one. **Before merging,** read a copy of the installation's own `radionuclide-data.json` with the old and the new reader and report which nuclides and fields would start to apply. (This file sits in the data folder and is not inside a database backup, so you copy it for the lead separately; rule 14's "never the live file, counts and names of nuclides only" applies.) If any do: design reports whose sources use an affected nuclide carry "Radionuclide data file applied from <date>; values from it: <list>" when printed after the merge; Approved designs using an affected nuclide appear on WP-01a's review list with the reason "radionuclide data file now read"; Complete and Signed nuclear medicine verifications whose check source uses one are listed for the physicist and not re-evaluated.
- **Key images in reports (A15-20).** Isolate each series and each image: a failed scan marks that series' images missing; rendering catches everything except cancellation and returns the placeholder. Test: two series, one truncated, one good; the good images print.
- **Folder and DICOMDIR import (A15-13, plausible).** A manual recursive walk that records a skipped entry per unreadable folder, at both call sites. Reproduce with `chmod 000` in a test skipped on Windows.
- **Floorplan underlay (A18-28).** `SavePng` writes a temp file in the same folder and replaces the target (all five callers benefit). On failure keep the old path, keep the "underlay changed" flag set, and report through `Attempt`.
- **Open (A14-12, Q9).** `OpenFileAsync` returns a result (opened / not allowed / failed); the caller offers "Show in folder". The allowed types come from the same constant the attach pickers use, so the two cannot drift. No dialog inside the service.
- A14-17 (plausible, P3): `PdfText` takes the PDF gate. One line.
- UI check (rule 13) for the problem notices.
- After WP-01a only because both touch the shielding report service; the P1 fix goes first.

#### WP-08b: Phantom material overrides take effect (only if you choose it)

**Not built by default** (Q8): then architecture.md D19 and §12 get one line saying the overrides are not applied, and A16-09 is closed as "known, not applied". If Q8(a): set the recipe's materials from `PhantomMaterialOverrides.Current.Library` in the request mapper and use the same library in the thumbnails, the generator view model, the dose sites that read built-ins only (A16-09 and the two the verifier added) and anywhere else a search for the built-in library finds. Add a materials-hash key part **only when an override library is in effect**; with no file or an empty file every cache key is byte-identical to today's (a test pins an FBP key and a dose-table key with no file), so nobody's caches are invalidated and no simulation version is bumped (rule 9). State in the report whether the bone beam-hardening correction follows an override. Show the file's problems in the Settings section WP-08 adds. Write "user-entered materials" into the DICOM comment through WP-11b's shared `WriteSeries`. After WP-26 because both edit the request mapper. If Q8(b): delete the class, its tests and D19.

#### WP-09a: Start from last follows the retest chain

Skipping partial retests would be the wrong fix: it would take a re-measured test's readings from the older, failing run. Instead: take the newest completed session; if it is a retest, walk back along `RetestOfSessionId` (stop at a session seen twice) and, for each test of the resolved suite, take the first stored result found through the test's id history (`PreviousOf` / `IdsOf`, not the raw id, so a renamed test still matches), remembering the session it came from. Readings, previous values and the notice come from those results; the notice compares against the root (full) session's stamp. A page owned by a test is copied from that test's session; a shared page from the newest session in the walk that holds any of its readers. Unit status keeps counting retests.

- **"Copy previous readings"** (`FillFromPrevious`) has the same blank-copy fault. It uses the same walk for readings **and input pages** (Start from last's page rule), ticks the in-calibration instruments of every session a copied value came from, and its message names each date copied from. It is input copying, not Q11.
- Delete the legacy overload and move the two `RoadmapFeatureTests` cases that use it onto the suite overload (named in the report, rule 4).
- **Tests first:** full session then a retest of two tests pre-fills all tests, the two from the retest; a retest of a retest; a full session newer than a retest wins; a test renamed between the full session and the retest pre-fills from the retest; Copy previous readings after a partial retest fills all tests, including the input-page cells of the tests the retest did not hold.
- **"Previous" (Q11):** default (b) leaves the editor's Previous values and the report's Previous and Change columns as they are, recorded in `STATUS.md`. If (a): the same walk feeds them for sessions not yet signed; the report path keeps `GetPreviousCompleted` for signed sessions, with a test that signs a session after a partial retest, applies the change, reprints, and gets the same Previous column. Glossary row "Previous value" edited if (a).
- Docs: the stage A test-suite spec's section on starting from the last session and its edge-case table.

#### WP-09b: One rule for a free test id

One `SuiteIds.FreeTestId(baseId, definition)`: letters and digits only, starts with a lower-case letter, avoids current ids and every previous id (ignoring case), appends digits, cut to 40 characters. Used by the library copy (test id only; pages keep their own rule), the outline's copy and the new-test pattern. Update the three tests that expect `_2` and the doc comment. Test: the library id equals another test's previous id.

#### WP-09c: Open Suite and Edit Draft reach the draft; notes boxes keep what is typed

- A23-01: in `RequestScreenAsync` skip the early "no draft" refusal only when an `enter` step is given, re-check after it returns, and refuse with a message, never silently. Test: a suite with a draft and a published row selected; both commands land on the draft. (Nine other callers keep today's behaviour.)
- A22-26 (not verified in the review): reproduce in a headless test (type "Pump " and Enter in the equipment box). Fix by keeping the raw text in a backing string per box, normalising into the definition without writing back to the box, and resetting the backing string on undo, discard and reload. Not on lost focus (Ctrl+S would lose text).
- UI check (rule 13).

#### WP-09d: Editing a test id keeps its own input page and nobody else's

The id box updates on every keystroke, so re-pointing pages by matching the old id string can capture another test's page when a half-typed id equals that test's id. Track the owned pages by object reference: capture them (and the matching override pages) before the first change and set their test to the new id on each change. Refuse an id already used as an id or previous id. Test: tests `kvp` and `kvpTube` with owned pages; edit `kvpTube` to `kvp`x to `kv`; `kvp`'s page still belongs to `kvp`.

#### WP-09e: Column formula editor validates with the real context

Pass the suite's modality into the page editor context at both construction sites. Build column and cell contexts in one `FormulaContextFor(part)` from the same resolved scope (pages, constants, tests, unit attribute keys for the modality) that the suite validator uses, cached per editor. Refresh the error text from the formula setter and from `SetFormula`. Test: a column using a constant and a unit attribute shows no error and agrees with the validator.

#### WP-09f: Test Suites commands report their failures

Designer view models have no toast host, so `Try` there fails silently. Wrap Publish, Add To Release, Import, Export and the Releases tab's `Run` in `Attempt` / `AttemptAsync` and write the returned text to the screen's own message field. Fix the two existing silent calls (suite import, version export) the same way. `SaveToLibrary` stops, with the message, when its flush fails, and keeps the unsaved edit. Test per command: a manager that throws leaves the message field non-empty. After WP-05 because both edit the suite and version list view models.

UI check (rule 13).

#### WP-09g: One owner for the suite and template file pickers

Delete the pane-level pickers and their data-context assignments; the pages (Test Suites, Report Templates) are the only writers. Use or delete the unused export title member. Test: after load the list's open-path picker is the page's handler. No reproduction step needed.

#### WP-10a: Shell: deferred navigation keeps its wiring; pages are released

- A18-01: a page change deferred by the leave guard must run the same wiring as an immediate one (Dashboard and Boards hooks, opening a simulation study). One code path for both. Test: with unsaved work, choose a study from another page, confirm leave, and the study opens.
- A17-01 (P3): the six disposable page view models are disposed when the shell leaves them and are not held by the root provider (create them outside the container's tracking, or through a scope the shell disposes). Test: navigate away, the view model is disposed once.

#### WP-10b: DICOM viewer: events from hosted dialogs, capture loss, save errors

- A25-01: ignore sources inside a hosted dialog (one helper replaces the control-type list), set the active pane only to one of the viewer's own panes, and act on keys only without modifiers. Tests: a click on a canvas inside the hosted dialog leaves the active pane unchanged; Ctrl+Space does not toggle cine.
- A02-11 (plausible): handle pointer-capture-lost on the image canvas by cancelling the tool in progress. Headless test that raises capture lost mid-drag.
- A18-22 (plausible): saving a series goes through `TryAsync` (which logs and shows the message); no new `catch (Exception` (rule 12).

#### WP-10c: Simulation dialogs: newer-schema rows, delete order

- A24-10: the New Study dialog skips phantoms and units saved by a newer version, with a note, as the Phantoms tab already does. Test with a row of schema version + 1.
- A24-16 (P3): cancel the pending notes and set-up autosaves only after the delete succeeded.

#### WP-10d: List shortcuts leave keys to focused buttons and combo boxes

A02-32 (confirmed, P3): `ListShortcuts` ignores Enter, Delete and F2 when the focused element is a button, combo box, check box or text box inside the panel. Test cases for each.

#### WP-10e: Guarded paste in input page entry

A25-02 (plausible, P3): the paste branch of the cell key handler marks the event handled, then runs an awaited paste inside try/catch that logs and shows the page message. The drag-start `async void` handlers are left to WP-30.

#### WP-10f: Floorplan: capture loss mid-draw

A02-17 (plausible, P3): on pointer-capture-lost during a new wall or zone drag, discard the shape in progress so no zero-size barrier reaches the shielding model. Headless test. Must merge before WP-25 starts (same canvas).

#### WP-11a: Simulation pipeline: iterative cache key, slice thickness, ADMIRE-style on empty slices

- A11-01: only when the request is iterative **and** quantum noise is off, add one key part holding mAs, the sub-slice thickness and the electronic-noise sigma (the noise map uses these; it does not use the seed). Every other reconstruct key (FBP, OS-SART, any noise-on run) stays byte-identical: a new test pins the key text of an FBP request and a noise-on SAFIRE-style request before and after. The existing test that an mAs-only change with noise off reuses the (non-iterative) reconstruction stays green unchanged, as architecture decision D92 promises.
- A11-02 (P3): set the volume's slice thickness to the run's output thickness after the stage returns, hit or miss.
- A13-01: the ADMIRE-style method treats a slice with no object ray as a slice to pass through unchanged instead of throwing. Test with a phantom shorter than the scan range.
- **No simulation-version bump (rule 9; the app patch number still rises):** keys change only for the affected requests and A13-01 used to throw, so nothing cached is invalidated. Stored studies per Q17; the list comes from the scan copy (rule 14).

#### WP-11b: Simulated series tags, long names, GPU probe, noise-free CNR

- A16-10: one `WriteSeries(job, result, reconstruction, folder)` used by acquisition and Reconstruct…; the reconstruction takes its dose through the job runner so both series read the same CTDI entry; comments and the private block come from the fingerprint. Test: the tag listing of a Reconstruct… series equals the acquisition's, except series identity.
- A15-14 (P3): before any slice is written, study and series description and model name are made ASCII and cut to 64 characters. Test with a 120-character accented name; golden listings unchanged.
- A10-01 (plausible, P3): if the probe's sentinel cannot be deleted, keep the device, report Available, log a warning and record that the probe finished so the next start does not call it a crash; dispose the device on every exception path. Test through an injectable delete seam.
- A11-04 (plausible, P3): first a test that runs a small noise-free image through the ACR metrics and records the background SD. Only if it is above 1e-6 HU, move both call sites to one "noise is off" rule that uses the reference difference and the quantum-noise flag.

#### WP-12: Sync service: sign-in back-off; the backup job survives a file error

- A09-02: after 5 failed sign-ins for one account, or 20 from one address, within 15 minutes, each further attempt waits 2^n seconds (n = failures beyond the limit), up to 5 minutes. A correct password resets the account's counter; accounts are never locked permanently. State in memory only, no table. Tested through the endpoints. (A reverse proxy in front of the service is still good practice; the deployment note says so.)
- A09-03: `BackupJob` catches and logs file and permission errors and tries again at the next interval. Test with an unwritable folder.
- No desktop version bump unless `Olympus.Sync.Contracts` changes.

#### WP-13: Database selector says what it does

A01-01 (confirmed, P3). Remove the unreachable Prod branch, keep the one file and its name (a real production file and its migration belong with the sync client), stop the Admin page calling it a test database, update architecture.md §5 and §1, remove the §12 "Database choice" row, update the glossary. After WP-02, which reads both configured locations.

### 4.3 Phase 2: speed

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-20 | Baselines, test data that can show the cost, and the "not worth it" rule | - | M | Sonnet, lead reviews the numbers | WP-00 | - |
| WP-21a | Formulas parsed once | A07-01, A07-02 | M | Opus | WP-20 | - |
| WP-21b | Test entry reuses its graph and reads only what evaluation needs | A20-04 | M | Opus | WP-21a, WP-36 | - |
| WP-21c | Bulk fills evaluate once | A20-05 | M | Opus | WP-21b, WP-21d, WP-09a, WP-07m | - |
| WP-21d | View Suite builds its pages once; page-cell edits refresh one row | A19-05, A18-08 | S | Sonnet | WP-21a, WP-21b, WP-42 | - |
| WP-21e | Resolving a unit's suite: one connection, each read once | A08-10 | M | Opus | WP-21a | - |
| WP-22a | Test designer: one validation per edit, no repeated suite work | A22-08, A22-20, A22-24, A23-06 | L | Opus | WP-21a, WP-09c, WP-09d, WP-09e | - |
| WP-22b | Test Suites page: selection cascade fires once; loads report errors | A23-08, A23-09, A22-17 | M | Sonnet implements, Opus reviews | WP-20, WP-09f, WP-09g, WP-22a | - |
| WP-22c | Report Templates: properties pane reloads once per edit | A21-01 | S | Sonnet | WP-20, WP-34a | - |
| WP-23 | Fewer queries: QC, Follow-ups, Studies | A04-11, A18-14, A17-23, A24-15, A24-24 | M | Opus | WP-20, WP-03c | - |
| WP-24 | Photos decoded off the UI thread | A14-18 | S | Sonnet | WP-20, WP-31 | - |
| WP-25 | Floorplan: redraw and resync only when something changed | A02-26, A18-31 | M | Opus | WP-20, WP-10f, WP-08 | - |
| WP-26 | Simulation pages: parse snapshots once, quiet progress ticks | A06-01, A24-19, A24-20, A24-25, A21-02 | M | Opus | WP-20, WP-11a, WP-11b, WP-23 | - |
| WP-27 | Simulation numerics without changing a single bit | A10-08, A10-09, A12-25 | M | Opus | WP-20, WP-11a | - |

#### WP-20: Baselines, test data that can show the cost, and the "not worth it" rule

- The existing large-database perf tests are Explicit (plain `dotnet test` skips them) and their only assertion is a 5-second budget; the stress data has no suites with input pages, QC records, image series, studies, photos or floorplans. So most of Phase 2 cannot be measured today.
- Extend `StressData`: the X-ray room example suite (it has input pages; the seeded suites do not) with 2 layers and 20 pages; 5 QC checks per unit with 8 weeks of records; image series with follow-up links; 50 studies on the ACR phantom; 30 site photos at 12 MP; a floorplan with 100 barriers.
- Add Explicit facts that print the median of 5 runs after 1 warm-up: test entry (single edit, page-cell edit, bulk fill by Copy Previous and by meter import, View Suite, live preview), designer edit (test form, page editor, scope), Test Suites page load and selection, QC page load and record, Follow-ups load, Studies list and study screen load, a Set-up edit, a job progress tick, site-card photos, floorplan drag and property edit. Record command, machine and numbers in `STATUS.md`. Each Phase 2 WP re-runs the same facts.
- **Closing rule:** a speed finding whose baseline is under 50 ms per page load, or under 16 ms per keystroke or pointer move, is closed in `STATUS.md` as "measured, not worth it" and not built. The critics expect this to close several (Test Suites loads, Releases tab, Studies list queries, pipeline canvas, the floorplan outline cache, page-cell notifications).
- Each fact names the WP whose finding it measures.

#### WP-21a: Formulas parsed once

- A bounded parse cache inside `FormulaParser.Parse`, keyed by **(text, sessionVariables, rowVariables)**: the two flags change the tree, and the same text is parsed in both contexts. It caches the whole result, failed parses included. Parsing reads neither culture nor constants, and trees are immutable, so nothing else belongs in the key.
- Safe for concurrent use (evaluation already runs on pool threads). At most 4,096 entries; texts over 2,000 characters are not cached; when full, drop the older half; a static clear for tests.
- Structural wins, which matter more than the cache: `Numeric` parses each limit once and evaluates the expression; `SuiteDependencyGraph.BuildPages(pages)` (page nodes only) used by `PageEvaluator`; overloads of `PageEvaluator.Evaluate` and `SuiteTestEvaluator.EvaluateSuite` that take a prebuilt graph.
- **No cache keyed by a suite version id.** The resolved test list differs per unit for one version (overrides, `when`, for-each instances), drafts change in place with no revision, and ids restart at 1 in every test database.
- Tests: `{row.x}*2` parsed with and without row variables, in both orders; the same for a session variable; 8 threads parsing a mixed set, each tree equal to an uncached parse; 10,000 distinct texts leave the size at or under the cap; the full suite run twice, once clearing the cache before each test and once warm.
- Cold run: the full `dotnet test` once more with an environment switch that an assembly-level before-each-test attribute (as `SignedOutAfterEachTest` does) reads to clear the cache. The structural wins are built whatever WP-20 shows; the cache itself only if "test entry: single edit" or "page-cell edit" is over 16 ms.
- Docs: a decision row and one line in architecture.md §6.7 (process-wide state); a glossary row "formula parse cache" (not the simulation stage cache or the frame cache).

#### WP-21b: Test entry reuses its graph and reads only what evaluation needs

`TestSessionEditorViewModel` already holds the test graph for the dialog's lifetime; hold the page graph too and pass both to the evaluators. Add `InputValues()`: exactly what evaluation reads today (stored page keys and the not-performed marker included), without recomputing the page keys that the page slots already give the evaluator; the full `Values()` stays for saving and the unsaved-changes check. Oracle test: on a suite with a shared page, a page in conflict and a page test marked not performed, every entry's evaluation is identical through `InputValues()` and through `Values()`. Memoise each page's keys and clear them when the page changes. Compute the recorded page data once per visibility refresh. Tests: edit a page cell and close without saving, the editor still reports unsaved changes; two units on one suite version with different overrides and for-each counts evaluate independently.

#### WP-21c: Bulk fills evaluate once

`BeginBulk` / `EndBulk` in try/finally. While a bulk is open, an entry's evaluation only marks it dirty; keeping one empty reading and the property notifications still run per reading. `EndBulk` stops the page timer, rebuilds page slots if a page is pending, evaluates in the graph's order followed by its unordered entries (as the constructor does), then updates the page display and the summary once. Covers suite and legacy protocol entries. **Oracle tests:** for Copy Previous Readings and for meter import, every entry's evaluation, suite result and the saved-state string are identical bulk versus one at a time, on a suite with a dependency chain, a suite with input pages and a shared page, and a legacy protocol.

#### WP-21d: View Suite builds its pages once; page-cell edits refresh one row

- A19-05: analysis, page construction and page evaluation run once per dialog; each test is given only its pages. A shared page is one read-only view model shown under each test that reads it.
- A18-08: an edit keeps the table's row-count refresh (so a value in the last row still adds a row) and refreshes only the edited row's cells; whole-page refresh stays for set-content, replace, undo and paste. Tests for both cases. Built only if WP-20 shows it over the closing threshold.
- Extra test for A18-08: edit one cell of a page another test reads; that test's next evaluation sees the new value (the page-key memo from WP-21b is cleared on the row refresh). After WP-42, so the View Suite test can fail before this WP changes that dialog.
- UI check (rule 13).

#### WP-21e: Resolving a unit's suite: one connection, each read once

Inside one `ReleaseManager.ResolveFor`, open one connection and read pin, release, items, version and suite once each (two of them run twice today, each read on its own connection). Run the unit-testing tab's assignment load through `Loading.Run` for error handling. **Keep the re-resolve on click**: it exists so a changed pin or default release applies. Optional: memoise the parsed definition and its used keys for Published versions only, keyed by the content hash set at publish, never by id; when a cached definition is used the resolver always clones it. Test: resolve one version for two units with different make overrides and for-each components; the second result is unaffected by the first.

#### WP-22a: Test designer: one validation per edit, no repeated suite work

Re-measure first: the parse cache alone makes the suite validator much cheaper.
- **Debounce only validation and the card refresh.** Writing the edit, the undo snapshot and autosave stay on every edit (architecture decision D59; `DraftEditorViewModel` is not changed here). Add `EnsureValidated()` on the draft, called on screen change, before Publish, in the leave check and by anything that reads Problems right after an edit. With no timer injected, validate at once (today's tests keep passing). Stop the timer on stop, dispose and when the definition is replaced. Fake-timer tests: edit, Problems stale; tick, fresh; edit then open Problems, fresh.
- **Unsaved-changes flag** from a cheap "edits since baseline" flag, with the JSON comparison only in the leave check (today every keystroke serialises the whole suite a second time through `CanUndo`). Do not suppress the per-edit `CanUndo` notification: pending-edit tracking depends on it.
- **Scope view model (A22-20):** add `SuiteDraftViewModel.EditCount` (incremented on every edit and on restore); cache the resolved layers and pages on it. Test: edit a base page through the base scope, the layer's pages show it.
- **Test form (A23-06):** keep the all-properties notification, but cache the validation contexts, formula symbols and for-each options behind a structural key so the formula editors are handed the same instance and do not re-validate.
- If, after this, serialising the snapshot is still a large share of an edit, that is a separate WP with its own review of D59.
- This changes the architecture.md §13 rule "validate synchronously on the UI thread" for the designer: validation still runs on the UI thread, but after a short pause. A decision-record row is added (rule 8). UI check (rule 13).

#### WP-22b: Test Suites page: selection cascade fires once; loads report errors

- A23-09: a list reload restores the selection once at the end, so the draft editor is not opened and closed.
- A23-08: reads stay on the UI thread (architecture decision D48: reads measured 13 to 55 ms; view-model tests rely on a load being finished when `Run` returns). Put them through `Loading.Run` for error handling only, **and bind a load-error banner for every load state that gains a load** (page, list, Releases); otherwise a failed load becomes a silent empty list. In `LoadDraft`, flush and roll back first, outside `Run`; only the reads go in the read step; build the view model in the apply step.
- A22-17: the Releases tab reads its items once per refresh. Built only if over the WP-20 threshold.
- UI check (rule 13).

#### WP-22c: Report Templates: properties pane reloads once per edit

The pane reloads its form once per draft change (coalesce the several notifications of one edit; skip the reload when the selected block and its values are unchanged). Test: one edit, one reload; typing in a pane field does not lose the caret.

UI check (rule 13).

#### WP-23: Fewer queries: QC, Follow-ups, Studies

- **QC (A04-11, A18-14).** Add `QcStanding.Evaluate` with **exactly today's `DueFor` rules**, fed by three site-wide reads (checks, records in the widest window, latest performed date per check). Characterisation tests first: a check last done over four weeks ago, a check created today, a weekly check at the Monday boundary. Recording a value still reloads the site, now in three queries. The rule itself is not changed here (WP-34b).
- **Follow-ups (A17-23).** One read for all units **through the existing filtered path** (`ImageSeriesManager.Read` with `UnitID IN (…)`), grouped in memory, so the client-visibility filter and the existing index still apply; counts skip the missing-files probe (a `Read` overload without it). No new index without asking. Test: a client account's count leaves out a series of a site it cannot see.
- **Studies (A24-15, A24-24).** One reconstructions read for the list; the study screen reads the list columns and loads snapshots only for the open study. Only if over the WP-20 threshold.

#### WP-24: Photos decoded off the UI thread

`PhotoLoader` (already keyed by path and last-write time, already size-capped) decodes to raw pixels on a background thread and creates the bitmap on the UI thread, at most two at once. Shielding's site and unit photos go through it too; the test that reads them synchronously is updated to await. After WP-31 so there is one site picker to change.

#### WP-25: Floorplan: redraw and resync only when something changed

- A02-26: invalidate on pointer move only while dragging, or when the snapped hover point changed and the tool draws a crosshair; hoist pens and dash styles out of the draw. Outlines are in screen space, so an outline cache keyed by (model change count, scale, offset) is built only if the 100-barrier drag still misses a frame after that.
- A18-31: an explicit batch on `FloorplanModel` (`using model.Batch()` around one pointer event, one `Changed` at the end), seen by both trackers. Outside a batch nothing changes (the tracker test stays). No dispatcher deferral. Skip only items with no linked source. Barrier rows are regulated numbers: a test drags a linked symbol and checks the barrier distance afterwards.
- UI check (rule 13).

#### WP-26: Simulation pages: parse snapshots once, quiet progress ticks

- A24-20: on a tick where only `Progress` changed (stage, queue position, loop, reconstruction name and id still count as changes), raise the chip, the percent, the stage steps and the time text, and skip the reconstruction-state refresh and the command re-evaluations. The chip text is built from progress, so it must keep updating. Test: a running job ticking 0.1 to 0.2 changes the chip text and raises no command change.
- A24-19, A24-25: cache the parsed phantom and unit beside the stored snapshot, keyed by the snapshot string; the row detail reads the two names only. The Acquire request still parses fresh, so a pool job never shares the UI's objects.
- A06-01: memoise module centres per (snapshot, placement) instead of restructuring `Defaults`.
- A21-02: compute the run values once per refresh. Only if over the WP-20 threshold.
- UI check (rule 13).

#### WP-27: Simulation numerics without changing a single bit

- **Step 1, before any change:** copy the current FFT, the rebinning tap builder and the CSG union / intersection / difference bodies into the test project as frozen references. Add non-explicit tests that compare new code with them by exact bit equality: FFT forward and inverse for n = 1 to 4096 on random input, the ramp filter, rebinning, the noise-variance map, the analytic projector on a phantom with nested CSG regions, and one tiny pipeline run each for FBP, SAFIRE-style and ADMIRE-style. Compare with frozen code, not stored hashes (sine and cosine come from the C runtime and differ between Windows and macOS).
- A10-08: forward and inverse twiddle tables cached separately per n, each built with exactly today's expression, read-only; a scratch overload for the inverse with the same arithmetic.
- A10-09: scratch interval lists indexed by depth per thread and cleared before each use; result order unchanged; no shader change (the GPU reads CSG another way).
- A12-25 (P3): cache rebinning taps by value (SID, SDD, channels, pitch, quarter offset, views), or close it as not worth it. No mutable cache on the geometry object.
- Also run the explicit tier of the simulation tests in Release on a machine with a WebGPU adapter and record the reference job timing before and after. The WP cannot be closed without that run; if this session has no GPU, that step is yours and the WP waits. No simulation-version bump (rule 9). **Built only if WP-20 shows the reconstruction stage over threshold**; otherwise closed as measured.

### 4.4 Phase 3: simplification

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-30 | One guarded drag start | A02-04 | M | Sonnet | WP-00 | - |
| WP-31 | One site-picker helper and one unit-count block | A19-04, A25-03, A17-19, A03-01 | M | Opus | WP-06, WP-33a | - |
| WP-32 | Shared reference-field sections and templates | A18-18, A25-04, A18-21 | M | Sonnet implements, Opus reviews | WP-07 | - |
| WP-33a | A status badge control | A25-05 | M | Sonnet | WP-00 | - |
| WP-33b | One helper for "is a dialog open", Run and the file pickers | A26-11 | S | Sonnet | WP-09g, WP-10b | - |
| WP-33c | Shared Set-up chrome for the simulation arrangements | A28-01 | M | Opus | WP-26 | - |
| WP-34a | One set of PropertyKind rules for the editor and the validator | A06-03 | M | Opus | WP-00 | - |
| WP-34b | One QC status rule | A04-12 | S | Opus | WP-23 | Q18 |
| WP-34c | One mapping from the shielding design form to a design | A18-29 | S | Sonnet implements, Opus reviews | WP-06, WP-08, WP-01a | - |
| WP-34d | "Add test" in one place | A22-25 | S | Sonnet | WP-22a, WP-09b, WP-09f | Q19 |
| WP-35 | One photon-transport loop, same random-number stream (only if you choose it) | A13-03 | L | Opus | WP-27 | Q15 |

#### WP-30: One guarded drag start

The six copies differ in their press tracking in ways that matter, and no test starts a drag, so do not merge the state machines. One `DragStart.RunAsync(press, data, effects, onEnded)` in `Controls` (try, catch that logs a warning, finally `onEnded`) called from the six views and from the viewer's file drop. Each view keeps its own press tracking. Fix the stale threshold comment. (The "unobserved exception" half of the finding was refuted: the crash handler catches it.)

#### WP-31: One site-picker helper and one unit-count block

Less is duplicated than it looks, and some differences are deliberate. Build a `SitePickerCards` helper (no reference to its owner: it takes a card-builder delegate and owns the states filter, the summary and the photos); the two pages keep their bound property names by forwarding, so the site-picker and layout tests need no edits. Add a `SiteUnitCounts` control for the count block only. The unit header and the open / switch logic stay per page. Fixes A17-19 here: the helper keeps no photo cache of its own and reads `PhotoLoader` (add a synchronous `TryGetCached(path, width)` for the card build); test: replace a site photo, the card shows the new one. Also fixes the stale selected state on the picker (A03-01, P3).
- UI check (rule 13). After WP-33a (both edit the Equipment Manager view).

#### WP-32: Shared reference-field sections and templates

- A18-18, A25-04: a static `ReferenceFieldSections.Build(fields, valueOf, linksFor)` and `ValidateFields()` used by the model editor and the component editor; change tracking and tab switching stay in the model editor. The field templates move to one shared resource dictionary. The CT protocols view is left alone.
- A18-21: **closed, not built.** The three-way switch only picks labels; revisit if a fourth list kind is added. Recorded in `STATUS.md`.
- UI check (rule 13).

#### WP-33a: A status badge control

Only the 14 four-border sites the finding lists. A `StatusBadge` control takes a style class and an icon; its template root stays `Border.StatusBadge` with styles in `Styles/Controls.axaml` (no per-view styling, no new colours). View-model booleans stay. The layout tests are the oracle.
- UI check (rule 13).

#### WP-33b: One helper for "is a dialog open", Run and the file pickers

One view helper used by the Report Templates, Test Suites and Quality Control views. After WP-09g, which settles who owns the suite and template pickers.
Extend the dialog helper WP-10b adds; do not start a second one.

UI check (rule 13).

#### WP-33c: Shared Set-up chrome for the simulation arrangements

First list every `x:Name` in the four copies and every lookup of one (tests, the recipe-part scroll). A user control has its own name scope, so either keep each named element in the host view (the shared control wraps an inner part only) or change every lookup to a visual-tree search and update the study set-up and instrument workspace tests in the same change. The layout parity and recipe-scroll tests are the oracle. Unify the wording that has already drifted.

UI check (rule 13).

#### WP-34a: One set of PropertyKind rules for the editor and the validator

The editor and the validator share one rule table. **The reader stays as tolerant as it is for stored versions**: a stricter rule there is a warning, never a read error (a read error would make a published template version unreadable, fail its release and null its bundle hash). Before the change, check every stored template version and draft in the scan copy (rule 14) against the new rule and list any that would fail in `STATUS.md`. Characterisation test: every template version in the seeded database still reads and its hash is unchanged. The five tests that pin today's messages are updated on purpose, with the chosen wording stated in the WP report.
- `BlockPropertiesViewModel`'s settings table is one of the copies the shared table replaces (which is why WP-22c comes after this).

#### WP-34b: One QC status rule

WP-23 leaves one `QcStanding.Evaluate` with today's due rules. This WP makes the grid, the Dashboard summary and the unit status all use it for "done / missed / out of limit", per Q18. Characterisation tests of all three before the change; the tests whose expected counts change are listed in the WP report.

UI check (rule 13).

#### WP-34c: One mapping from the shielding design form to a design

`Save` and the unsaved-changes snapshot differ on purpose (validated numbers versus lenient ones). One `ApplyTo(design, name, revision, patients, workload)`: Save passes validated values, the snapshot passes the lenient ones. Characterisation test first: for an invalid form the snapshot is field for field what it is today, and an unchanged design still reports no unsaved changes.
`ApplyTo` writes into a copy of the design; the copy replaces the live design only after the manager returns success (the editor has the same edit-the-live-object habit WP-06 fixes elsewhere).

#### WP-34d: "Add test" in one place

Per Q19. (a): ribbon, Ctrl+N and Add To Suite share the outline's insert and remove; the draft tests that pin the old insertion point are rewritten against it. (b): share only the id and construction code (`SuiteIds.FreeTestId` from WP-09b) and leave placement alone.

UI check (rule 13).

#### WP-35: One photon-transport loop, same random-number stream (only if you choose it)

**Not built by default (Q15).** This is the hottest loop in the simulator, the two copies work, and a merge that shifts the random-number stream changes old studies without any test failing. If you want it:

The scatter and dose loops draw random numbers in different orders from different streams, and the GPU shader copies the CPU order. A changed stream gives an old study's next reconstruction different scatter for the same seed, and statistical tests cannot see it. So:
- **Acceptance is bit-identical scatter and dose tallies for fixed seeds**, against frozen copies of both old loops, covering forced detection with k < N and k = N, uncollided tally, primary-only, partial rotation, and both scatter uses (acquisition and kernel generation). The shared walker calls the collision hook at the same point and lets it draw.
- The two options records stay two records (or share a base with no defaults): their batch sizes differ (2048 and 8192), and batch size sets the stream and is part of cache keys. A test pins the option text and both cache-key texts byte for byte.
- No shader change, no simulation-version bump (rule 9). Release timing of the scatter stage before and after (this is the hottest loop). Explicit GPU tier as in WP-27.
- If bit-identity cannot be reached: stop and keep two loops.
- After WP-27 only if WP-27 is built (same files); otherwise it can start once you choose it.

### 4.5 Phase 4: test projects

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-40 | Shared test support | T05-04, T08-01 | M | Sonnet | WP-00 | - |
| WP-41 | Tests free of clock, platform and machine state | T02-03, T08-02, T03-01, T03-04 | M | Sonnet | WP-40, WP-02 | - |
| WP-42 | Tests that cannot fail or assert the wrong thing | T03-02, T07-01 | S | Sonnet | WP-40 | - |

#### WP-40: Shared test support

One `TestSupport` folder per test project (no new shared assembly): one fake timer, one fake host, the shared user and sign-in wrappers, suite assignment and set-up helpers, one repository-root helper. The shared helper is a superset; a copy that behaves differently on purpose stays, with a name that says how. **Runs right after WP-00, before Phase 1, as a single branch**, so later WPs write tests against the shared helpers and do not collide with a mass edit of test files. No test may change what it asserts.
- Also provides `TestCulture.Use(name)` (current thread only, restored on dispose) for WP-07.

#### WP-41: Tests free of clock, platform and machine state

The Windows-only path theory runs per platform or is marked for Windows; wall-clock budgets become explicit perf facts (WP-20) or are removed; the exit-backup test uses a temp backup folder and restores the static settings; viewer tests use a temp folder. P3 neighbours (sleep polling, real-clock waits) ride along. **A test that can now fail and goes red is a bug finding: stop and report it; never weaken the test.**

#### WP-42: Tests that cannot fail or assert the wrong thing

Give each a real assertion: the abandoned-loads test asserts the expected count, not an upper bound; the View Suite test asserts what the command did; plus the P3 list (a test that passes on any exception, names that contradict bodies). Same stop rule as WP-41.

### 4.6 Phase 5: P3 sweep and dead code

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-50 | P3 sweep, by review slice, from the WP-00t triage table | - | S each | Sonnet, lead reviews | WP-00t | Q16 |

#### WP-50: P3 sweep, by review slice, from the WP-00t triage table

- Ride-alongs are already inside the WP that edits the same file. What is left is swept **per review slice** (A01 … A28, about 15 findings each), one small WP per slice, numbered WP-50-A01 and so on, each run when no open branch touches its files.
- Rules: a speed P3 is closed unless it sits on a path WP-20 measured over threshold. A consistency P3 is closed unless the copies already disagree. A bug P3 is fixed only if it is reproduced by a test inside the WP; otherwise closed as "not reproduced". A stale comment needs no test. A P3 that turns out worse than rated stops the sweep and is reported.
- Dead code (Q16): deleted only after a search that also covers XAML, `<Name>Command`, `nameof(`, `x:Static` and serialised property names. Two "dead" findings the critics judged to be bugs (A16-04, A19-19) are re-filed as P3 bugs.
- Each sweep WP stops at one working session and reports what is left. `07-tests.md` is owned by WP-40 to WP-42, not swept again.
- A slice's sweep starts only after every WP that owns one of that slice's findings is merged.

## 5. Order and parallel work

A wave is the earliest a WP can start: everything in its "After" column is merged. The table is computed from that column, so it cannot disagree with §4. Every WP except WP-00, WP-00t, WP-02 and WP-40 also waits for WP-40 (not repeated in the tables). **A wave is only the earliest start:** a WP also waits for any open WP that edits one of its files, whatever its wave; `.agent-claims.md` shows which files another branch is editing.

| Wave | Earliest start for | Needs your answer (no default) | Defaults in use (answer to change) |
|---|---|---|---|
| 1 | WP-00 | - | - |
| 2 | WP-00t, WP-02, WP-40 | - | - |
| 3 | WP-03a, WP-04, WP-09b, WP-09c, WP-09d, WP-10a, WP-10b, WP-10c, WP-10d, WP-10e, WP-10f, WP-11a, WP-11b, WP-12, WP-13, WP-20, WP-30, WP-33a, WP-34a, WP-36, WP-41, WP-42, WP-50 | - | Q16, Q17 |
| 4 | WP-03b, WP-05, WP-09a, WP-09e, WP-21a, WP-22c, WP-27 | - | Q11 |
| 5 | WP-01a, WP-03c, WP-07, WP-07m, WP-09f, WP-21b, WP-21e, WP-22a, WP-35 | - | Q2, Q5, Q5b, Q6, Q15 |
| 6 | WP-01b, WP-08, WP-09g, WP-21d, WP-23, WP-32, WP-34d | Q1 | Q9, Q13, Q19 |
| 7 | WP-06, WP-07b, WP-21c, WP-22b, WP-25, WP-26, WP-33b, WP-34b | - | Q2, Q18 |
| 8 | WP-08b, WP-31, WP-33c, WP-34c | - | Q8 |
| 9 | WP-24 | - | - |

**Core set.** These sixteen remove the confirmed risk to regulated records and to data: WP-00, WP-02, WP-40, WP-36, WP-03a, WP-03b, WP-01a, WP-01b, WP-07b, WP-03c, WP-04, WP-05, WP-06, WP-07m, WP-08, WP-09a. (WP-40 and WP-36 fix nothing themselves; the others build on them.) The plan has done its main job when they are merged. Everything else is worth doing but optional: any other WP can be stopped or dropped without leaving a half-done change, and **the lead asks you before starting Phase 2, Phase 3 or Phase 5.**

Priorities:

1. **WP-00**, then **WP-02** (the backup bug: it needs nothing from you and does not wait for anything else).
2. **WP-40** (shared test support) and **WP-36** (a mechanical file split), so later WPs write tests against shared helpers and land in small files; **WP-00t** (triage) alongside.
3. **WP-03a, WP-03b, then WP-01a, then WP-08.** The lead-equivalent fix writes audit rows the first two introduce. **WP-01b** as soon as Q1 is answered; **WP-07b** after WP-08 (it needs a backup copy for its before-and-after run, rule 14).
4. The rest of the core set (WP-03c, WP-04, WP-05, WP-06, WP-09a, WP-07m), then the rest of Phase 1 (WP-07 needs a backup copy for its scan, rule 14).
5. **WP-20**, then Phase 2: WP-21a, WP-21b, WP-21d, WP-21c in that order, with WP-23 alongside. WP-42, WP-34a, WP-33a and WP-31 are pulled forward because WP-21d, WP-22c and WP-24 wait for them. Re-measure before WP-22a.
6. The rest of Phase 3 and Phase 4, then the WP-50 sweeps slice by slice.

Run at most three branches at a time: each needs your merge, and every merge means the other open branches must be brought up to date. The table shows what is allowed, not what to start together.

## 6. Risks

| Risk | Guard |
|---|---|
| A fix changes a number in an existing report or record. | Rule 10. WP-01a, WP-07, WP-07b and WP-08 (the radionuclide file) list the affected records before changing code. The one number known to be wrong (the lead equivalent) is printed corrected, with the old value beside it (Q2). Changes to the Previous column and to QC counts (Q11, Q18) are not built until you answer. |
| A cache returns a stale or wrong result. | WP-21a's key is the full parse input; no cache is keyed by a database id; targeted tests (row and session context, two units on one version, concurrency, cap) plus the suite run cold and warm. |
| The plan is too big to finish. | The core set in §5 is sixteen WPs; everything after it is optional and stoppable, and the lead asks before each later phase. |
| "Faster" code that is not faster, or work on a cost nobody feels. | WP-20's closing rule: under threshold, closed and not built. |
| A merge of "duplicates" removes a difference that was deliberate. | Characterisation tests first; each merge WP names what stays separate; one duplicated piece per WP. |
| A simulation change breaks reproducibility from a seed. | Rule 9; WP-27 and WP-35 compare with frozen copies bit for bit; WP-35 is not built by default (Q15) and is dropped if that cannot be met. |
| A stricter rule makes stored data unreadable. | Readers of stored data stay tolerant (WP-07 lists, WP-34a templates, WP-08 data files); scans of stored data before each such change. |
| Parallel branches collide. | The "After" column includes same-file ordering; §5's waves and the rule that a wave is only the earliest start; the claims file. |
| You restore an older backup, or open new data with 2.9.3. | No WP adds a table or column; nothing is marked "done once" in settings; the review list and scans are recomputed, so they are the same after a restore. Each data WP report states what 2.9.3 would write back (WP-01a: the old lead equivalent, which the list finds again; WP-03a and WP-03b: no barrier or point audit rows; WP-06: the old photo name). |
| The plan is wrong about the code. | Rule 3 and rule 4; a WP whose premise fails stops and reports instead of forcing the change. |

## 7. Coverage

Every P1 and P2 finding of the review, and every bug the verification confirmed or left plausible, is owned by exactly one WP (its "Findings" cell) or listed in §1 as out of scope; a script checks this on every revision of the plan. P3 findings are owned by WP-00t's triage. `STATUS.md` is the running record once work starts.

## 8. Kick-off message for the lead agent

> Read AGENTS.md, CONTEXT.md, `docs/code-review-2026-11-20/plan.md` (the plan) and `STATUS.md` beside it. You are the lead agent; "you" in the plan means the owner. Pick the next WP: the first in §5's priority list whose state in `STATUS.md` is "not started", whose "After" WPs are all merged into `master`, whose questions are answered or defaulted (§3), and whose files no open branch or claim holds; at most three branches open; ask the owner before starting Phase 2, 3 or 5. For that WP: claim the files; re-find its findings and its P3 fold-ins; write the tests first; implement, or brief the sub-agent the WP names; read the whole diff; get the second-model review where rule 11 asks for it; run the final check; update the docs (rule 7, but never `STATUS.md` on a branch); bump the version (rule 6); commit and push the branch; report in five lines with the branch and hash. A WP is done when its final check is green and its branch is pushed; it counts for "After" only once the owner has merged it. After each merge, update `STATUS.md` on `master` and commit it. If a WP's premise does not hold in the code, stop and report.

