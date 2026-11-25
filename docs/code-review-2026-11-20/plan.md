# Olympus: plan to address the code review of 20 November 2026

Source: `docs/code-review-2026-11-20/` in the repository (commit `6fecf08`; code reviewed at `0d8c37f`, version 2.9.3). Finding ids (A14-21, T03-01 …) are the ids used there. Architecture decisions are cited as "architecture decision D59"; this plan's own open points are **Q1, Q2 …** so the two never mix.

Status: **draft for your approval. Nothing is built.** Committed to the repository on 20 November 2026 for review. **Revised on 24 November 2026** after an audit of this plan and of the findings against the code at `586673a` (version 2.10.0): `claude/code-review-audit-2026-11-24.md` in the Claude project (working files in `Claude outputs/audit-2026-11-24/`). The revision fixes 15 points the audit confirmed, adds work packages for what the review missed, and records your answers of 24 November (§3.1). Line numbers in the findings are still from `0d8c37f`; "the previous version" in this plan means the version before a WP's own change, whatever its number. How it was checked: [plan-iteration-log.md](plan-iteration-log.md). The same text is in the Claude project as `claude/code-review-fix-plan.md` (three parts).

## 1. Goal and scope

Fix every confirmed bug (two wait on an answer from you: Q8, Q18), including the ones the audit of 24 November added (ids M07-1, M03-1 and so on are that audit's ids). For every bug the review could only call "plausible", first write a test that shows it; fix it if the test fails, close it if not. Remove the avoidable work in the paths where a measurement shows it matters. Merge duplicated code where the copies are really the same. Do it without changing behaviour users rely on, without rewriting a signed record, and without ever leaving the main branch in a state that does not build or pass its tests.

In scope: all P1 and P2 findings; the P3 findings by triage (WP-00t) and sweep (WP-50); dead code; the test projects.

Out of scope: new features; the sync client; the findings the verification refuted or found to be by design: A02-02, A04-24, A10-02, A11-03, A13-02, A21-03 (as an access bug; its hardening is in WP-04) and A15-01 (as a pass rule). The review's notes carry the reason for each. The audit added four: T05-01 (the test project pins en-US in a module initialiser), T02-03 (a Windows-only guard exists at HEAD), A02-09 (nested dialogs have their own host) and A18-06 (page cells cannot be text). Severities the audit corrected: A14-02 and A20-06 are P3.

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
8. **Stop rule, and what approving this plan approves.** Your approval is the go-ahead AGENTS.md asks for, for exactly these: *access:* administrator-only restore and demonstration data in the services (WP-04); the Shielding review list and Recalculate for administrators and physicists (WP-01a); key-image writes moved to `SetKeyImage`, with the same refusal on signed tests (WP-03c); *audit:* the new rows (WP-03a, WP-03b, WP-03c, WP-01a, WP-07 if Q5b(a)); *architecture.md:* decision rows for the lead-equivalent rule (WP-01b), designer validation after a pause (WP-22a), the process-wide parse cache (WP-21a); edits to D24, D27, §1, §5, §6.1, §6.2, §6.7, §12, §13, and D19 (WP-08b or its note); *new documents:* `plan.md` and `STATUS.md` in the review folder; *visible changes:* those behind a question, new test ids from the library (WP-09b), unified Set-up wording (WP-33c). **No WP adds a table or an index, and only WP-03e and WP-16 add a column (see the end of this rule).** No WP moves database reads off the UI thread or turns off inline loading (architecture decision D48). Anything else of this kind stops and asks. **Added by your answers of 24 November (§3.1):** *schema:* two columns, and only these two, are allowed: the plan snapshot on a shielding verification (WP-03e) and the working days of a QC check (WP-16), each added the usual way (CREATE and the upgrade path, both tested on an old database); *access:* Approved shielding designs become read-only (WP-03e) and client accounts see only Approved designs (WP-15); *audit:* the rows WP-03d and WP-01c add; *visible changes:* WP-01c, WP-14, WP-16, WP-37 and the nine bug fixes of WP-17.
9. **Simulation versions:** a change that alters a stage's output for the same inputs bumps the narrowest version that covers it, and says so in `STATUS.md`; a change that does not must not bump anything, because every cache key contains the physics version and a bump re-runs minutes of Monte Carlo per study. WP-11a, WP-27 and WP-35 bump nothing.
10. **Signed and approved records are never rewritten by a fix.** They are listed and flagged; a person amends them through the normal path with a reason.
11. **Who does what:** the lead (the most capable model, as orchestrator) plans each WP, re-finds the code, reads every diff and runs the final check. Where the "Who" column says "lead" it does the work itself; where it names a model, that sub-agent implements (your approval of this plan allows that): "Sonnet" for mechanical or well-specified work, "Opus" where design judgment is needed. Any WP that touches regulated data, physics, SQL or access rules is also reviewed by a second model with fresh context before merge. A brief gives the WP text, the finding's notes and the glossary, architecture and code excerpts needed (sub-agents do not open the big docs); it says: build and run the filtered tests, do not commit or push, return at most 10 lines. A WP the lead recounts as small is done by the lead itself, with no sub-agent (AGENTS.md §0b wins over the "Who" column); the regulated-data review by a second model still applies.
12. **Debt ratchet:** no WP raises `catch-count.txt` or adds a file over 800 lines (new code goes in a new file or partial). Commands use `Try` / `TryAsync` / `Attempt`, never a new `catch (Exception` in a view model. `Catch_count_only_falls` asserts that the count *equals* the number in `catch-count.txt`, so a branch that removes a catch lowers the number in the same commit (on a rebase the lead redoes that line, as it does the version). Rewriting catches as `catch (Exception e) when (…)` under `ViewModels/` raises the count: do not.
13. **UI check:** a WP that changes a screen's layout or adds a dialog, banner or control does AGENTS.md §5 before its final check: screenshot each changed screen at the default window size, review it, fix the high-priority findings, the rest to `Later:`. No new colours, fonts or spacing; views use the material and density tokens (architecture decision D121), classes come from `Styles/Controls.axaml`, and a per-style exception goes in `Styles/StyleSheets/`. Check each changed screen in the default Style and in one other Style, and once in Compact density (`RedesignScreenshotTests` takes these headless). If the lead cannot take screenshots it reviews the XAML and asks you for one. Only one Olympus runs at a time, so UI checks are done one at a time. Each new load state also gets a load-failure test. WPs marked "UI check" need it; label-only changes do not.
14. **Scans of stored data** never touch the live database (AGENTS.md §6 forbids scripts on it, and even a read-only open of a live WAL file touches it). A scan runs on a copy of the newest file in the Backups folder, which you copy somewhere for the lead (or allow it to stage), opened read-only by an explicit test or small tool that takes the path as an argument, and reports counts and record ids only: no names, no patient data. A scan waiting for a copy blocks only the step that needs it.
15. **Writing tests:** read CODEBASE.md §13.4 and §14.3 first. The test database has no suites and no calendar tables unless asked for (`Create(includeSuites: true)`, `CalendarTaskRepository.EnsureTables()`). Restore every static a test changes (Backups folder, protocol folder, culture, signed-in user) in `finally`. New write methods join the client-refusal guard tests (the `ClientWriteRefusal*Tests` classes). A test that changes the Style, the Density or the theme restores them too.
16. **Traps for any change that merges or moves code** (found by the audit; they apply to every WP, not only Phase 3b): suite definitions are saved by reflection-based JSON and their content hash is taken from that text, so a new public get-only property on a suite model type changes every new hash (use a method or `[JsonIgnore]`); `FormulaEvaluator.cs`, `SuiteJson.cs` and `FormulaValidator.cs` are within 21 lines of the 800-line limit, so new shared code goes in a new file; several tests read `.axaml` and `.cs` files as text (`DialogAnatomyTests`, `PageLayoutGuardTests`, `DesignerStyleTests`, `EditorRemoveQuestionTests`) and `AccessibleNameTests` walks the logical tree, so moving controls into a template needs those tests updated to an equal-strength check; the order of validation problems and the first message shown are pinned by tests; in physics and stored-number code the order of floating-point additions, `ShieldingManager.Db(object?)` and the ordinal `"Lead"` comparisons stay exactly as they are.

## 3. Questions for you

Work that does not depend on an answer starts without waiting. **No question holds back a fix any more: Q1 was answered on 24 November (§3.1, N8).** Every other question has a default that is used if you say nothing; you can change one at any time before the WP it names is merged. Four defaults mean "not built until you say": Q8 (WP-08b), Q15 (WP-35), Q18 (WP-34b) and the report half of Q11. Questions that the code or an existing rule already settles were removed after review (how deep the audit goes, the duplicate-serial rule, who may restore, the database file, where photos are decoded, sign-in back-off numbers); the choice made is written in the WP.

| # | Question | Options | Recommendation | Blocks |
|---|---|---|---|---|
| Q1 | A14-21, Custom preshielding only. A primary barrier of a non-lead material with "Custom" preshielding, that is material already in the beam path, typed by hand (say 30 mm on a concrete wall). Today the lead-equivalent line subtracts the 30 as **30 mm of lead**, so the lead equivalent collapses to 0. What should that line credit? | (a) The lead that attenuates the same as the custom thickness of the wall material, using the same attenuation curves the program already uses for this barrier: 30 mm concrete = 0.33 mm Pb at 80 kVp, 72 mm = 1.03 mm Pb at 100 kVp. NCRP 147 Table 4.6 gives 0.3 and 0.85 for its own cases, so fit-based values run up to about 20 % above the table. (b) No lead credit for Custom at all: the most conservative, giving a larger lead equivalent. Either way the typed number is read as mm of the wall material, as the barrier line already reads it; if someone meant mm of lead this gives less credit, never more. | **Answered 24 November: (a)**, equal transmission (§3.1, N8). | WP-01b |
| Q2 | A14-21: designs saved before the fix. Design reports are recalculated when printed, so after the fix every printed report, including one a **client** prints from an Approved design, shows the corrected lead equivalent. | (a) Every copy, client copies included, prints the corrected value with "Lead equivalent recalculated <date> (software correction); value when approved: <old> mm Pb". The physicist's review list ranks possibly under-shielded barriers first. Draft designs can be recalculated from the list in one step (one audit row per changed value); other designs change only through the normal edit. A new verification takes the corrected value; existing verifications keep their snapshot and show "design value since corrected to <new>". (b) As (a), but client copies of an affected Approved design print "Under review by your physicist" in place of both numbers until the physicist marks the barrier reviewed. | (a): a number known to be understated is never printed, and the old value stays visible. Default (a). | WP-01a, WP-07b |
| Q5 | A18-19, A05-04: on a computer set to a language that writes 7,5 for seven and a half (German, French, Dutch …), reference-model numbers and lists typed with a comma are stored wrongly today ("7,5" can become two values, 7 and 5). Does any installation run in such a language? | (a) Accept "7,5" and "7.5" when typing, store one form, and show the number the way the computer's language writes it. A typed list on such a computer is separated by ";" or new lines, and printed lists there show "7,5; 8" in place of "7.5, 8". (b) Refuse a typed comma with a message ("use a point"). | (a). Default (a). If no installation uses such a language, nothing you see changes. | WP-07 |
| Q5b | Values already stored with a comma | (a) An administrator can correct the unambiguous ones from a list in the app (a Number field with exactly one "," and no "."): one audited change each, never at start-up, never in a signed session; lists are only flagged for a person to fix, because a list already split from "7,5" into "7; 5" cannot be recovered. (b) List everything and correct nothing. | (a). Default (b). You are asked again with the counts from WP-07's scan (how many values, in which models, any in signed sessions) before anything is corrected. Until then old values keep reading as they do today. | WP-07 |
| Q6 | A14-15: meter import when the file's unit differs from the field's unit | (a) Treat synonyms as equal (kV and kVp, mmAl and mm Al, µ/μ/u); fill as today when either side has no unit; convert only between sizes of the same unit (mGy and µGy, s and ms), exactly; refuse, with the reason listed, only when both units are known and the quantities differ. (b) Refuse on any difference. | (a). Default (a). (b) would refuse imports that work today. | WP-07m |
| Q8 | A16-09: the phantom material overrides file (architecture decision D19) is never read by the app | (a) Wire it in (WP-08b): the simulation uses the overridden materials everywhere, and a study made with them says so in its DICOM comment. (b) Remove the feature and retire D19. | (a). Default: neither. WP-08b is not built, and architecture.md gets one line saying the overrides are not applied yet. The app never writes this file, so (a) changes numbers only for someone who creates it by hand. | WP-08b |
| Q9 | A14-12: "Open" on an attached file hands any file type to the operating system. (Audit: the two attach pickers have different type lists today and both also offer "All files", so any file can be attached. WP-08 makes one list; "All files" stays in the pickers.) | (a) Open only the types on that one list: pdf, doc, docx, xls, xlsx, ppt, pptx, rtf, txt, md, csv, dcm and images (png, jpg, jpeg, gif, bmp, webp, tif, tiff, heic). Anything else (programs, scripts, shortcuts, html, svg, macro-enabled docm / xlsm / pptm) offers "Show in folder". Older .doc, .xls and .ppt files can hold macros too; Office asks before running them. (b) As (a) without doc, xls and ppt. (c) Leave as is. | (a). Default (a). | WP-08 |
| Q11 | A09-01 follow-on: what "Previous" means after a partial retest | (a) "Start from last", the editor's Previous values and the report's Previous and Change columns use the newest result stored for each test, looking back through earlier retests, for sessions not yet signed. A signed session's report keeps today's rule, so reprinting it gives the same page. (b) Fix only "Start from last"; leave Previous as it is and document it. | (a). Default (b) until you answer, because (a) changes report content. | WP-09a |
| Q13 | A14-22: the radionuclide overrides file cannot be read at all | (a) Block nuclear medicine shielding calculations and reports with a message until the file is fixed or removed (as shielding constants do). (b) Use the built-in values, with a banner on the screen and a note on the printed report. | (a): a deliberate correction must not be dropped without notice. Default (a). | WP-08 |
| Q15 | A13-03: the photon-transport loop exists twice (scatter and dose). Merge them? | (a) Leave two loops; note the duplication in `STATUS.md`. (b) Merge (WP-35), accepted only if scatter and dose come out bit-identical for fixed seeds against the old code; if that cannot be reached, stop and keep two loops. A merge that changes results would make an old study's next reconstruction differ from its stored series for the same seed. | (a) for now: high risk, no user-visible gain. Default (a): WP-35 is not built. | WP-35 |
| Q16 | Dead code (71 findings) | (a) A member used only by tests is deleted together with those tests, except physics, sync scaffolding and planned stages. Those come to you as a list in the WP-50 reports, each with one sentence on what it would have done; nothing on that list is deleted without your yes. (b) Delete nothing; list everything. | (a). Default (a). | WP-50 |
| Q17 | A11-01, A11-02: simulated studies already stored with an iterative-reconstruction image or a slice thickness that was saved wrongly | (a) List them and add a note on the study. (b) Accept it: they are simulated teaching data, not regulated records. | (b), with the list in the WP report. Default (b). | WP-11a |
| Q18 | A04-12: what "out of limit" means for a QC check. The QC grid, the Dashboard summary and the QC page's per-unit count compute it differently today. | (a) A check is out of limit only if its latest record in the current period failed, active checks only: the grid's rule, used everywhere. A fail re-checked and passed the same week no longer counts. (b) Any failing record this week counts, retired checks included (the Dashboard and per-unit count today); the grid changes to match. | (a). Default: neither. WP-34b is not built and the three places stay as they are until you answer. | WP-34b |
| Q19 | A22-25: "Add test" behaves three ways (ribbon button, Ctrl+N, Add To Suite) | (a) All three insert at the end of the selected test's section and clear a filter that would hide the new test; Remove selects the next visible test. (b) Keep the three behaviours and only share the code they have in common. | (a). Default (b) until you answer: (a) moves where the ribbon button inserts. | WP-34d |
| Q20 | M09-3 (audit): the sync design sends every account's password hash to every staff installation, and the desktop allows 5-character passwords. A stolen laptop or backup allows offline guessing of every account. | (a) Keep the design; raise the minimum password length to 12 for accounts that sync, and sync only the hashes of the accounts that have signed in on that installation. (b) Keep the design as it is. (c) Do not sync hashes at all: signing in on a new laptop needs the server. | (a). Default: nothing changes now; this is decided before the sync client is built, not in this plan. | - |

### 3.1 Decided on 24 November 2026

Your answers to the audit's questions, and (N8 to N10) to the lead's questions before the build started. They are decisions, not defaults; the WP named builds each.

| # | Decision | Built by |
|---|---|---|
| N1 | On a non-lead barrier a specified thickness written in "mm Pb" is a **lead-equivalent requirement** for the wall material. Comparing it as-is with the lead equivalent inferred at the check-source energy is therefore a P1 fault (M07-1). | WP-01c |
| N2 | An **Approved** shielding design is locked; changing it makes a new revision. A signed verification keeps its own snapshot of the plan. | WP-03e |
| N3 | Client accounts see only Approved designs. Anonymous fleet comparisons across sites stay as they are. | WP-15 |
| N4 | Page ids are fixed once created: the unreachable id-rename code and its tests are deleted and the spec is updated. | WP-37 |
| N5 | A daily QC check has working days (default Monday to Friday); a day that is not a working day is never "missed". | WP-16 |
| N6 | Dose reports audit every changed field, inputs included. | WP-03d |
| N7 | WP-01a's "fault (2)" (table preshielding on steel, glass, gypsum, wood) is **dropped**: today's calculation is right. Only Custom preshielding is corrected. Open point for you: the built-in Table 4.6 has no steel column (7 and 2 mm from memory); check the printed NCRP 147 and say whether to add it. | WP-01a, WP-01b |
| N8 | Q1 is answered **(a)**: the lead line credits Custom preshielding by equal transmission (the lead that attenuates the same as the typed thickness of the wall material, by the app's own fits). | WP-01b |
| N9 | The tube-output example reads "e.g. 5" (mGy/mA·min at 1 m). | WP-14 |
| N10 | Go-ahead of 24 November: build the core set (§5) in plan order, one branch per WP; the lead stops and asks before Phase 2. | - |

## 4. Work packages

Tier is AGENTS.md's (S small, M medium, L large). "After" lists WPs that must be merged first, either because they depend on them or because they edit the same files. "Needs" lists the questions (§3) that must be answered, or defaulted, first. "Who" is the implementer; the lead reviews everything.

### 4.1 Phase 0: gate and safety

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-00 | Clean gate, the plan and its status file in the repository | - | S | lead | - | - |
| WP-00t | Triage of the P3 findings | - | L | Sonnet, lead reviews | WP-00 | - |
| WP-01a | Lead equivalent: review list, notes and Recalculate for saved designs | A14-21 | L | Opus implements, second Opus reviews the physics | WP-00, WP-03a, WP-03b | Q2 |
| WP-01b | Lead equivalent: Custom preshielding | - | M | Opus implements, second Opus reviews the physics | WP-01a | Q1 |
| WP-01c | Verification: a lead specification on a non-lead barrier is converted to the check energy | M07-1, M07-2 | L | Opus implements, second Opus reviews the physics | WP-01a, WP-03b | - |
| WP-02 | A backup can never be written over the live database | A14-01, A14-02 | M | Sonnet implements, Opus reviews | WP-00 | - |
| WP-14 | Tube-output field: correct the example value | M07-3 | S | lead | WP-00 | - |
| WP-36 | TestSessionEditorViewModel.cs: one type per file | A20-06 | M | Sonnet | WP-00 | - |

#### WP-00: Clean gate, the plan and its status file in the repository

- Run the full `dotnet test` on `master` first and record every failing fact, with the machine's language setting. CONTEXT.md's note of 20 Nov says failures were seen in `ComputeSetupTests` and `ReferenceModelSeederTests`: check those first, but the list is whatever fails now. Fix each, or mark it `Skip` with the reason. From here on the gate is "every test passes".
- This plan is already in the repository as `docs/code-review-2026-11-20/plan.md`. Add `STATUS.md` beside it. This is the only branch that creates that file. It starts with a **Work packages** table: WP, state (not started / branch pushed `<branch>` / merged `<hash>` / closed: reason), and the P3 fold-ins for that WP; then one row per P1 and P2 finding (open / fixed in `<hash>` / closed with reason); later the WP-20 baselines and the lists WP reports hand over.
- Docs and tests only: no app version bump unless a test fix needs app code.

#### WP-00t: Triage of the P3 findings

Sort the 525 P3 findings outside the test projects (the 67 in `07-tests.md` belong to WP-40 to WP-42), except those already named in a WP. Nothing is fixed here. The decision uses the finding's text and file overlap only: *fold into WP-nn* when the finding's file is one that WP edits; *sweep* (cheap and safe, WP-50); *needs owner* (Q16); *close* only when the finding itself says it is by design or the review refuted it. "Not true any more" is settled in the sweep, not here. The result goes into `STATUS.md` (the sub-agent hands the table to the lead and returns a count per bucket). Before a WP starts, its fold-ins are in `STATUS.md`; a WP that started earlier gets none.

#### WP-01a: Lead equivalent: review list, notes and Recalculate for saved designs

**Revised 24 November (decision N7).** The first draft said the lead line also over-credits *table* preshielding on materials with no tabulated value (steel, glass, gypsum, wood). That was wrong. NCRP 147 Table 4.6 preshielding is the image receptor's own attenuation, so the lead a wall must supply is x_Pb minus the receptor's lead value whatever the wall is made of; `ShieldingConstants.cs:524-530` does exactly that. Example at 80 kVp: a steel wall with a table option gives 0.744 mm Pb today, which is right; the dropped rule would have printed 1.594. **Nothing about table options changes.** The one real fault is Custom preshielding (the typed mm of barrier material subtracted as mm Pb), fixed in WP-01b after Q1. This WP builds everything around saved records so that WP-01b only has to switch the rule; it needs no answer to Q1.

**What the stored value feeds.** The design report (recalculated at print time, also when a client prints from the Client Report Viewer), the "additional shielding needed" line when existing shielding is typed in mm Pb, the specified thickness a physicist chose from it, and the **"Meets required" column** of a verification (`ShieldingVerificationCalculator.cs:270`). It does **not** feed a verification's Pass/Fail, which is judged against the specified thickness (the review said it did; the audit corrected that).

- **"Affected"** = radiographic method; non-lead primary barrier with Custom preshielding above 0; the old rule and the new rule differ for the barrier's current inputs by more than 0.005 mm Pb; and the stored value is within 0.005 of the old rule (so not yet corrected). The old rule is kept as an internal `LegacyLeadEquivalent` used only for this, pinned by a test to today's output. A stored value that matches neither rule is shown as "stored value differs from the current calculation", with no version claim. Computed when the list or a design is opened: no schema change, the same after a restore.
- **Review list** on the Shielding page for administrators and physicists (clients cannot open that page): first the barriers whose specified or existing lead thickness is below the corrected lead equivalent ("possibly under-shielded: review"), then the rest, then verifications joined on design and barrier key showing the snapshot value beside the new one. Until WP-01b is merged the list shows the affected barriers as "lead equivalent understated; correction waiting for Q1". Other WPs add rows under their own reason (WP-01c, WP-07b, WP-08).
- **Notes.** The editor, the Shielding page's details pane (its required text, additional-shielding text **and the Pass and Warning marks**, taken from a display row built from the recalculated value for affected barriers; the loaded barrier is never written to) and every printed design report show the Q2 sentence with old and new value.
- **Verifications.** A new verification of a design takes the value recalculated now **for affected radiographic barriers only**: for those, `BarriersFromDesign` builds the floorplan exactly as the design report does and calls the report's own `CalculateBarrier`; every other barrier (NM, CT, outside, unaffected radiographic) keeps the stored value, as today. Tests: an Approved affected design seeds a verification with the new value; an NM and a CT design seed exactly the stored values. Existing verifications are never changed on open: they keep their snapshot and show "design value since corrected to <new>".
- **Recalculate**, started by a physicist from the list, Draft designs only: `EnsureCanEdit()` first; one transaction; **one** audit row per changed barrier (action `Corrected`, field `Barrier <key> · RequiredLeadEquivalent`, old and new value, reason "A14-21 correction" in the same row's reason text). It writes through its own statement, not through `UpdateDesign`, so WP-03a's per-value audit does not write a second row for the same change; a test asserts exactly one row. Idempotent. Add it to the client-refusal guard test.
- After WP-03b only because both edit the verification manager (`BarriersFromDesign`); after WP-03a because Recalculate writes its audit rows.
- The previous version opening the same data writes the old value back on save; the list finds it again.
- **Tests first.** An affected barrier whose stored value said "existing is sufficient" shows the additional thickness and no Pass mark in the details pane (with the WP-01b rule stubbed in). Steel with a table option at 80 kVp: lead equivalent **unchanged** (pins decision N7). Lead barrier and the tabulated concrete cases unchanged. Missing lead fit gives `null`.
- Docs: glossary rows for the review list and "corrected"; §6.1 for the new write. UI check (rule 13).

#### WP-01b: Lead equivalent: Custom preshielding

The second half of A14-21, built once Q1 is answered.
- **Q1(a):** `prePb` is the lead thickness whose transmission (the lead fit of this call) equals the transmission of the custom thickness in the material (the material fit of this call). Use the existing `VerificationEnergy.LeadEquivalentOf` conversion (or one shared helper with it): do not write the inversion a second time. **Q1(b):** `prePb = 0` for Custom.
- **Tests first (for (a)):** a hand-computed pin: 80 kVp, concrete, Custom 30 mm gives `prePb = 0.330` and `leadEq = xl - 0.330` (to 1e-3); the identity `Transmission(prePb, lead fit) == Transmission(custom, material fit)` to 1e-9. Do **not** assert equality with the Table 4.6 lead value.
- **Make the unit visible.** The custom field is labelled "mm of <material>"; the step text and the report print `x_pre = 30 mm Concrete (custom) → 0.33 mm Pb (80 kVp fit)`.
- WP-01a's review list, notes and Recalculate now cover the Custom barriers with real numbers (the legacy rule already describes them); the "waiting for Q1" label goes.
- Checked by the audit with the fits in `NcrpTableA1.cs`: 30 mm concrete at 80 kVp = 0.3296 mm Pb, 72 mm at 100 kVp = 1.030 mm Pb. An architecture decision row records the rule ("the lead line credits Custom preshielding by equal transmission", or "no credit", per Q1).

#### WP-01c: Verification: a lead specification on a non-lead barrier is converted to the check energy

**The fault (M07-1, decision N1).** When the specified thickness of a non-lead barrier is written in mm Pb, the calculator takes it as a lead equivalent that holds at any energy: `isLead → specifiedPb = mm` (`ShieldingVerificationCalculator.cs:263-266`; the same in `SurveyPlanner.cs:212` and the void-test threshold in `ShieldingVerificationSections.cs:94-95`). A lead-equivalent requirement is only meaningful at the design energy. With the app's own fits, "2 mm Pb" at 100 kVp is 128.7 mm of concrete. A deficient 70 mm wall checked with I-131 **passes** (inferred 2.49 mm Pb against 1.8 needed); a correct 130 mm wall checked with Tc-99m **fails** (0.94).

**Rule.** For a barrier whose material is not lead and whose specification is in mm Pb: convert the specification to the wall material at the **design** energy (the design's kVp for radiographic and CT designs; the design radionuclide for NM), then to a lead equivalent at the **check** energy, using the transmission fits already in the app (`VerificationEnergy.LeadEquivalentOf` and its inverse). When either conversion has no fit, the point is Incomplete with a message that names the missing data; it never falls back to the raw number. A lead barrier, and a specification written in mm of the wall material, are unchanged.

- **"Meets required" (M07-2)** uses the same conversion: the design's required lead equivalent is taken to the check energy before it is compared with the inferred value, so the column can no longer contradict the Result column.
- **Real lead lining in a non-lead wall** (lead-lined gypsum) is entered as a Lead barrier, or as a layer; the editor says so beside the specified-thickness box when the material is not lead and the text is in mm Pb. No new field.
- **Saved records (rule 10).** Complete and Signed verifications are not re-evaluated. They are listed on WP-01a's review list under the reason "lead specification on a non-lead barrier", each with the result it has and the result the new rule gives, wrong passes first. A Draft verification recalculates the next time it is opened, with a notice.
- **Tests first:** the two worked cases above (70 mm with I-131 fails; 130 mm with Tc-99m passes); a lead barrier unchanged; a specification in mm concrete unchanged; no design energy gives Incomplete; the survey planner and the void threshold use the converted value; "Meets required" agrees with Result for the two worked cases.
- Second-model physics review before merge (rule 11). Docs: an architecture decision row for the rule; glossary row "lead specification (non-lead barrier)". UI check (rule 13).
- Also fixes M07-4 here (same file): a check at 38 to 47 kVp snaps to a table row with no lead fit; fall back to the 50 kVp row, never the 35 kVp molybdenum row.

#### WP-02: A backup can never be written over the live database

- One helper `BackupService.IsLiveDatabaseFile(path)`, used by `BackupTo` and by `Restore` (which has its own check today). True when the target, after resolving `..`, links (per path segment) and Unicode form, equals `P`, `P-wal`, `P-shm` or `P-journal` for `P` in the current database path and both configured database locations (`GlobalConfig.dbLocation_prod` and `dbLocation_test`), read at call time, compared ignoring case. **Nothing else in the data folder is refused**: the Backups folder must keep working, because scheduled and exit backups and Restore's own safety copy all go through `BackupTo`. (The live file is `Olympus2_Test.db`; see WP-13.)
- `BackupTo` throws `InvalidOperationException` with a sentence for the user when the helper is true; the Admin page shows it.
- Write to `<target>.<guid>.partial` in the target folder, then move over the target. In `finally` delete the partial file and its `-wal`/`-shm`. `Prune` removes `*.partial` files older than one hour. Assets ZIP: written to its own `.partial` file and moved over, like the database; when the asset step throws, delete the partial and the old ZIP so a new database is never paired with old assets (an empty asset set already removes the old ZIP). `Restore` keeps writing the live database in place; it is not converted.
- `BackupTo` takes the same gate as the other backup entry points (closes A14-02 from the P3 list).
- **Tests first** (in the existing backup tests, resetting the backup state before and after; an internal test hook, null in production, makes the copy fail after the partial file exists): picking the live file is refused and the file is byte-identical; `..` segments, different case, a symlinked folder (Unix only); a copy that fails after the partial file exists leaves the old target byte-identical; `CreateBackup` into Backups still works; the existing Admin backup test stays green.
- Does not wait for WP-40: its tests use only existing helpers.
- **Two guards that do not depend on the path (audit).** The path comparison misses hard links, 8.3 short names and `subst` drives. So also refuse, with the same sentence, when `<target>-wal` or `<target>-shm` exists (a database that is open under any name), **instead of** deleting those files; and refuse to overwrite an existing file that does not start with the SQLite header (today picking `shielding-constants.json` replaces it, and `Load` then silently swaps it for an empty template). Tests for both.
- `Restore` keeps its own source check exactly as it is; the shared helper is used for the *target* only, so restoring from the other configured database still works.
- For the record: on Windows deleting the live file most likely fails with "file in use" (not tested), so the data loss is a macOS and Linux risk. The fix is the same.

#### WP-14: Tube-output field: correct the example value

M07-3 (P2). The tube-output box in the shielding design editor shows "e.g. 0.05" beside the unit mGy/mA·min (`Views/ShieldingDesignEditorView.axaml:971-976`). 0.05 is a typical value in mGy/mAs, 55 to 120 times too small for the unit shown; following it under-designs a primary barrier (1.02 mm Pb where 2.59 is needed in a worked case). Change the example to a value that is typical for the unit shown ("e.g. 5"; typical values are about 3 to 6 mGy/mA·min at 1 m; decision N9), and add a soft warning under the box when a typed value is below 0.5. No stored value changes. Run it straight after WP-00. Label-only: no UI check.

#### WP-36: TestSessionEditorViewModel.cs: one type per file

A mechanical move of the eight non-editor types to their own files, no code change. The editor class alone stays about 1,060 lines, over the 800-line limit: leave its line in `long-files.txt` (do not run the ratchet update), change only the sentence about this file in architecture.md §12's Size row, and add the eight new files (each under 800 lines) to `docs/architecture/`. Run it **straight after WP-40, before WP-09a, WP-07, WP-07m, WP-21b and WP-21c**, so their diffs land in small files. Moving the pickers and image decoding out of the view models is **not** done: ten view models share that pattern; changing it app-wide is a separate decision for another day.
- Raises the patch number as usual (rule 6).
- Prune the `using` lines per new file: copying the block mechanically puts `Microsoft.Data.Sqlite` into view-model files and fails `No_sqlite_in_view_models`.

### 4.2 Phase 1: correctness

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-03a | Audit every shielding design input and barrier value | A05-02 | M | Opus | WP-00 | - |
| WP-03b | Audit amended shielding verifications | A04-17 | M | Opus | WP-03a | - |
| WP-03c | Key images of a signed test | A04-23 | M | Opus | WP-03b | - |
| WP-03d | Audit completeness: cascades, restore, missing fields, accounts, dose reports | M03-1, M03-3, M03-4, M03-5, M03-6, M03-7, M03-8, M04-3, M04-5, M09-2, A04-13 | L | Opus, regulated review | WP-03c, WP-04, WP-05 | - |
| WP-03e | Approved designs are locked; a signed verification keeps its plan | M03-2 | L | Opus, regulated review | WP-01a, WP-03d | - |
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
| WP-11c | Simulation: cancel of Acquire Again, slice cap in Reconstruct, version check | M08-1, M08-2, M08-3 | M | Opus | WP-11a, WP-11b | - |
| WP-12 | Sync service: sign-in back-off; the backup job survives a file error | A09-02, A09-03 | S | Sonnet implements, Opus reviews | WP-00 | - |
| WP-13 | Database selector says what it does | A01-01 | S | Sonnet | WP-02 | - |
| WP-15 | Client accounts see only Approved shielding designs | M04-2 | S | Sonnet implements, Opus reviews | WP-03e | - |
| WP-16 | QC checks have working days | M05-2 | M | Opus | WP-00 | - |
| WP-17 | Nine user-visible bugs promoted from the P3 list | A17-21, A17-20, A18-02, A24-04, A24-17, A24-28, A22-14, A17-07, A19-09 | M | Sonnet implements, Opus reviews the two shielding ones | WP-00, WP-36 | - |
| WP-37 | Page ids are fixed: delete the unreachable rename | - | S | Sonnet | WP-09d, WP-09e | - |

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

#### WP-03d: Audit completeness: cascades, restore, missing fields, accounts, dose reports

The audit swept every write method against architecture.md §6.2. These are the gaps the review did not have.

- **Cascades (M03-1).** `EquipmentManager.DeleteUnit` (`:233-284`) deletes unsigned completed sessions and their results, QC records and checks, service calls, follow-ups and unsigned verifications with no audit row for any of them; deleting the same records one at a time audits each. Write one `Deleted` row per record removed, in the same transaction, through the helpers the single deletes already use (`TestManager.DeleteSession`, `ShieldingVerificationManager.Delete`, `ServiceCalls.Delete`: give each an internal overload that takes the transaction). `ShieldingManager.DeleteDesign` gets the same for its verifications. Test: delete a unit with one of each; one row each.
- **Restore (M03-3).** After a successful `Restore`, write one row into the *restored* database: action `Restored`, the backup file name and its timestamp, the user. Test: the restored audit log ends with that row.
- **Fields updated but not audited** (same class as A05-02): `EditUnit` leaves out ModelNumber, LocalID, Department, Photopath and Notes (`EquipmentManager.cs:195-225`); `UpdateUser` leaves out Title and OfficeNumber (`UserManager.cs:164-199`); `EditSite` leaves out Photopath (`:73-102`); `QualityControl.UpdateCheck` leaves out Units (A04-13). Add them.
- **A guard test so this cannot come back:** for each audited entity, a test reads the UPDATE statement's column list and the `RecordChanges` field list and fails when a column is in neither the audit list nor an explicit "not audited, because …" list beside it.
- **Accounts (M09-2, M04-3, M03-7).** An administrator's password reset, a user's own password change and `ClientAccess.SetSites` each write one row (who, for whom; never the password or its hash).
- **Dose reports (M03-8, decision N6).** `DoseReports.Save` audits every changed field: site, physicist, method, notes, units and each input by name (old and new value), not only the exam facts. Patient names and MRNs stay out of the audit text, as today.
- **Smaller ones:** renaming the scan setting of a series linked to a signed test needs an amendment reason and is audited (M03-4); client-visible unit reports are added and deleted in one transaction with a row each (M03-5); a change of the standard test interval is audited like the per-unit override (M03-6); `TestIssues.LinkRetest` gets `EnsureCanEdit`, a same-unit check and a row (M04-5).
- After WP-04 and WP-05 (same methods in `EquipmentManager` and `UserManager`). New write paths join the client-refusal guard tests. Docs: architecture.md §6.2.

#### WP-03e: Approved designs are locked; a signed verification keeps its plan

M03-2 (P2) and decision N2. Today nothing locks an Approved design, and a signed verification's report draws the design's *live* floor plan (`ShieldingVerificationReportService.cs:30-44`), so editing the design changes a signed report. Against architecture decisions D24 and D7.

- **Lock.** `ShieldingManager.UpdateDesign` refuses a design whose status is Approved, with a message; the editor opens it read-only and offers **New revision**, which copies the design to a Draft with the next revision number (one transaction, one audit row naming the source revision). Taking a design back from Approved to Draft is an administrator action with a reason, audited. Existing Approved designs are simply locked from now on; nothing is rewritten.
- **Snapshot.** A verification stores the floor plan it was surveyed on: one new column `ShieldingVerifications.FloorplanSnapshot` (rule 8 allows this one), written when the verification is created and again on each save while it is unsigned; never after signing. The report draws from the snapshot. A verification with no snapshot (older rows) draws from the design as today and prints "plan as of today's design" under the drawing; signing one stores the snapshot first.
- Schema: CREATE and the upgrade path; a test opens a database without the column. The sync catalogue gets the column in the same change (architecture §5).
- **Tests first:** edit an Approved design is refused in the manager and for a client; New revision leaves the Approved one byte-identical; a signed verification's report is the same before and after its design's revision changes the plan (compare the drawn geometry, not pixels).
- Docs: glossary rows "Approved (design)" and "revision"; an architecture decision row; D24's row; §6.1. UI check (rule 13).

#### WP-04: Access and uniqueness rules checked in the managers

- `CalendarTaskRepository.Approve(int taskId, User actor)`: refuses unless the actor can edit and is an administrator, stores `actor.UserId`; same shape as the board writes (actor last). Update both call sites; test that a physicist actor is refused. (Hardening for A05-01 and the refuted A21-03: both callers already check.)
- Serial numbers and site names are documented as unique. `EquipmentManager.EditUnit` returns `bool` like `AddUnit` and, in the same transaction, refuses only when the serial number **changes** to one another unit uses. Units that already share a serial stay editable; **the WP report lists them for you**. The unit editor shows Add's message on the edit path. Rewrite the existing test whose set-up edits into a shared serial; add a test that a unit already sharing a serial can still be edited. No index.
- Restore, `RestoreAssets` and demonstration data add and remove require an administrator in the service, matching the Admin page, which already opens only for administrators. One check at each public entry; the internal call from `Restore` to `RestoreAssets` skips it. Update architecture.md §6.1 and the guard tests.
- View-model checks stay, for the message. After WP-02 (both edit `BackupService`).
- `EquipmentManager.EditSite` gets the same rule as `EditUnit` for the site name: returns `bool`, refuses only when the name **changes** to one another site uses (WP-06 relies on this). The eight test call sites of `Approve` take the new signature in the same change.

#### WP-05: One transaction per user action

House shape: managers are static, each public method opens its own connection and transaction; shared work goes through `internal` overloads that take a `SqliteTransaction`. There is no `Db.InTransaction`.
- **Account save.** `UserManager.SaveAccount(User user, string? newPassword, IReadOnlyCollection<int> clientSiteIds, int? pinReleaseId, bool pinChanged)`: administrator check first, username check inside the transaction, then user, sites and pin through new internal transaction overloads of `ClientAccess.SetSites` and `ReleaseManager.SetPin` / `ClearPin` (the public ones call them). Add it to the §6.1 guard tests. Regression test: a failure in the site write leaves no user row.
- **New Draft From.** Add `bool replaceExistingDraft = false` to `SuiteManager.CreateDraft` and `ReportTemplateManager.CreateDraft`; each deletes the old draft and inserts in one transaction. The shared list base class gets one `CreateDraftFrom(row, replaceExisting)`; `DeleteOwnerDraft` goes. One test per manager: a create that fails after the delete leaves the old draft in place.
- **Task save.** `SaveTask` writes each inserted attachment's id back after commit (and resets them on failure, as it does for the task id). Test: the card move fails, Save is pressed again: one attachment row, one audit row.
- `AddUser` sets `user.UserId` before its commit, so `SaveAccount` resets it on failure, as `SaveTask` does for the task id.

#### WP-06: Editors work on a copy; site photos cannot overwrite each other

- **Copy, then apply.** `Clone()` for `Sites`, `Units` and `TestInstrument`; for `CalendarTask` a copy constructor that copies data properties only (it is an observable object). A reflection test per model checks every public settable property is copied. The editor binds to the copy and copies back into the live object only after the manager returns success. The task editor applies the copy as soon as `SaveTask` succeeds; the card move is a separate step. (The shielding design editor has the same habit: WP-34c.)
- **Site photos.** Use the unit editor's existing pattern: `Sites/<SiteName>_<8-character id>.png`, written before the save, deleted if the save fails; the replaced file is deleted after success only when no site row uses it. Old files are not renamed. A restored older database may then show no photo for a site whose file was replaced; the asset backup still has the file. Do not change the sync catalogue's photo-path rules here: record in architecture.md §12 that they no longer describe the file names (the unit rule is already stale).
- `SiteEditorViewModel` shows `AddSite`'s refusal as a name error, not "Site added successfully". Renaming a site to an existing name follows WP-04's rule (refused only when the name changes to one in use).
- A17-19 (stale card photo) is fixed in WP-31. UI check (rule 13) for the editors touched.

#### WP-07: Typed numbers and stored numbers

**Principle.** Nothing that is stored and reads as a value today may read as a different value afterwards, on the machine that wrote it. This WP changes how *new* input is typed and stored, and stops ambiguous stored text being rewritten behind the user's back. Four review rounds each found a rule here that broke something readable, so the first step is tests, not rules.

**Not touched.** Test readings: `TestInputViewModel.NormalizeNumber` stores invariant text; `ReadingKeys.ParseNumber` and `UnitAttributeReader.ValueOf` read invariant by design; `TestFormat.TryParse` stays the typed-input reader (current culture, then invariant), so under en-US "1,5" is still not a number. The evaluators keep today's reader for stored readings. The tests that pin all this stay unchanged, by name: the schema-two contract tests, `In_en_US_a_comma_reading_is_not_a_number_and_never_becomes_15`, and the unit-attribute reader tests.

0. **Characterisation tests first.** One table-driven test per reader (reference Number field, reference number list, test reading, dose input), run under en-US and de-DE, pinning today's reading of: "7.5", "7,5", "-0,5", ",5", "7,", "1,5E-3", "0,125", "1,000", "12,500", "125,000", "1,0000", "0,12", "1.000", "12.500", "70, 80, 100", "70,80,100", "0.6,1.2", "7; 5". Any later step that changes a row says so in the report, with the reason.
1. **Scan (rule 14), before steps 3 to 5:** reference-model and component Number values holding "," and no "."; number lists holding ","; numeric test inputs holding ",". Counts and ids go to the lead for `STATUS.md`; Q5b is asked again with them.
2. **One helper**, in `Models`: promote `PageClipboard.ParseNumber` to `ParseTyped(text, culture)` (value plus an "ambiguous" flag) and add `ParseStored(text)`. **`ParseStored` is today's reader exactly (current culture, then invariant); only when that gives no value does it try one more rule:** text matching `^[+-]?\d+,\d+$` (optional sign, digits, one ",", digits) is read as a decimal comma, **unless the part after the comma is exactly three digits and the part before it is one to three digits** ("1,000", "12,500", "125,000"). Those are ambiguous between a thousands separator and a decimal comma, are **no value** today on an English machine (every reader uses `NumberStyles.Float`, which allows no thousands separator), and stay no value: they are listed by the scan and change only through Q5b. (The first draft said they "keep today's reading" and would in fact have read "1,000" as 1; the audit caught it.) So nothing that reads today can change or stop reading; the only new readings are texts that are no value today on an English machine and cannot be a thousands form ("7,5", "-0,5", "0,12", "0,1250" become 7.5, -0.5, 0.12, 0.125). Reference fields and the six duplicate parse helpers (`TestEquipmentViewModels.TryParseNumber`, `DoseWorksheet.TryNumber`, `VerificationText.Parse`, `ShieldingDesignEditorViewModel.ParseNumber`, the number setter of `PropertyFieldViewModel`, `ReferenceData.TryParseNumber`) call `ParseStored` **where they read stored text**, **not** `ParseTyped`: `DoseWorksheet` re-reads stored dose inputs every time a dose report is built, and must keep reading them as it does now. `ParseTyped` is used only where the reference-field editors normalise a value as it is typed. File formats stay invariant and use neither: DICOM decimal strings, JSON, the formula lexer, report layouts. The Simulation library keeps its own invariant-only copy. **Typed input never goes through the fallback.** Where one of these helpers reads what the user is typing (shielding workload and patients per week at `ShieldingDesignEditorViewModel.cs:258-284`, verification readings, QC values, instrument fields), it keeps today's reader and today's refusal: a typed "1,000" is still refused with a message, never read as 1 or as 1000. The lead lists every call site of the six helpers as *stored* or *typed* before changing one, in the WP report. Typed-input sites not fixed here (about 15, `PropertyFieldViewModel.CommitWidths` among them, which splits on ",") are listed for `STATUS.md`.
3. **Reference fields (Q5):** editors normalise Number fields and list items when typed. New lists are written "; "-joined invariant, so a "," never appears in a list the new code stores. The stored-list reader keeps today's split (";", new lines and ",") except for one form, exactly one "," with no ".", ";" or space ("7,5"), which is ambiguous: it keeps today's reading (two items) and is listed by the scan. **Ambiguous stored text is never rewritten by opening and saving:** `Upgrade` stops splitting it, and the list editor (and the component editor and CT protocols) shows it as one chip marked "check: 7,5 may be one number" and writes the stored text back unchanged unless the user edits that field. Test: a model whose list is "7,5"; open it, change another field, save; the stored text is still "7,5" and the scan still lists it. Display swaps the decimal mark in the stored text and never round-trips through a double.
4. **Correcting stored values (only if Q5b(a)):** an administrator's action from a list on the reference-model screen: one transaction, audited as `Corrected` with a reason row, idempotent, never at start-up, never from a script, never in a signed session. The previous version reads a corrected "7.5" correctly in every culture. Numeric test inputs holding "," found by the scan go to Q5b with the rest; nothing about how readings are read changes here.
5. T05-01 (P3): re-find; close it (the test project pins en-US) or fix it in one line.
- Tests use the scoped `TestCulture.Use("de-DE")` helper from WP-40. UI check (rule 13) for the editors and the list screen.
- **A rewriter the first draft missed:** the focal-spot upgrade at `Models/ReferenceModelRetiredKeys.cs:91` turns "0,6 / 1,2" into small 0 and large 6 when a model is opened and saved. It joins step 3's rule (ambiguous stored text is never rewritten by opening and saving), with its own test.

#### WP-07b: Thickness text: no silent reading of ambiguous entries

- **Rule:** the unit must be followed by a non-letter or by "pb" / "lead"; lead equivalence comes only from that group directly after the unit; trailing text holding another number is rejected. **A letter directly after the number (spaces allowed) that does not start a known unit or "pb" / "lead" makes the text unreadable, with the message "can't read the unit in '<text>'"; the parser never falls back to a bare number in mm.** (Without that sentence the obvious build reads "8 CMU", 80 mm today, as 8 mm, and "1.5 metres", 1500 mm today, as 1.5 mm, and the tests below would still pass.) Every existing parser test row stays (including "6 in concrete" = 152.4 mm); add "6 masonry", "8 CMU" and "1.5 metres" (each unreadable, none a number) and "2 in gypsum, lead-lined door" (not lead). A bare number with no unit stays mm, as today.
- **Before merging (rule 14):** run the old and the new parser over every stored thickness, specified thickness **and outside designer's required shielding (`RequiredByDesigner`, read by `OutsideDesign.cs:18`)** in the scan copy and list the designs and verifications whose reading changes.
- The parser feeds verification Pass/Fail and the "additional shielding needed" line, so a changed reading changes a reprinted report. Changed designs get Q2's treatment (the same note, with the reason "thickness text re-read") and appear on WP-01a's review list under their own reason, separate from the A14-21 rows. A Complete or Signed verification's stored result is not re-evaluated; it is listed for the physicist.
- Keep the old parser as an internal `LegacyThicknessParser` (internal, so the test project and WP-01a's list can call it), pinned by a test to today's output; a barrier or verification is listed with the reason "thickness text re-read" when the old and the new reading of its current text differ. (The scan only gives the counts before merging.)
- After WP-08 as well: both add a reason to WP-01a's review list and a note to the design report.

#### WP-07m: Meter import keeps units

A mGy file fills a µGy field unchanged today: a factor of 1000 in a recorded value. This does not wait for WP-07's scan.
- Unit synonyms (kV and kVp, mmAl and mm Al, µ / μ / u). When either side has no unit, fill as today. Convert only within one quantity's prefix family (Gy, Sv, Gy/min, s and ms), with `decimal` or by moving the decimal point in the text, never a double multiply: 2.01 mGy into a µGy field gives exactly "2010". Refuse only when both units are known and the quantities differ; each refusal is listed with its reason ("Dose: file mGy/s, field mGy/min, not filled").
- The CSV path uses the delimiter detector.
- `MeterImport.Apply(TestSession, …)` has no production caller: delete it with its test.
- After WP-36 and WP-09a (same editor files). UI check (rule 13) for the refusal list.
- **The table importer too (audit).** `CleanHeader` (`MeterImport.Table.cs:84`) strips "(µR)" from a file's column header and fills an mR column unconverted; a unit row is skipped only when it equals the column's unit, so a different unit row gives one "not a number" warning and the rows below import unconverted. The same rules apply there: keep the header's unit, convert within a prefix family, refuse a different quantity with the reason, per column.
- The overload to delete is `Apply(TestSession, …)`; `Apply(TableImportPlan, …)` is used in production and stays.

#### WP-08: Failures that vanish: data files, key images, imports, underlay, Open

- **Radionuclide file (A14-22, Q13).** Read it the way `PhantomMaterialOverrides` reads its file: names ignore case, comments and trailing commas allowed, a per-entry problems list, a bad entry skipped and the rest kept, lead layers checked positive and increasing, unknown members reported (not rejected: working files carry extra keys). A file that cannot be parsed at all follows Q13. Problems show on the nuclear medicine screens and in Settings. A file the old reader silently ignored will now take effect and change NM numbers on reprint: say so once, naming the file and how many entries now apply, and keep the "user-entered values" mark on the screens and report. Test: a file with a comment and a trailing comma is ignored by the old reader (pinned) and applied by the new one. **Before merging,** read a copy of the installation's own `radionuclide-data.json` with the old and the new reader and report which nuclides and fields would start to apply. (This file sits in the data folder and is not inside a database backup, so you copy it for the lead separately; rule 14's "never the live file, counts and names of nuclides only" applies.) If any do: design reports whose sources use an affected nuclide carry "Radionuclide data file applied from <date>; values from it: <list>" when printed after the merge; Approved designs using an affected nuclide appear on WP-01a's review list with the reason "radionuclide data file now read"; Complete and Signed nuclear medicine verifications whose check source uses one are listed for the physicist and not re-evaluated.
- **Key images in reports (A15-20).** Isolate each series and each image: a failed scan marks that series' images missing; rendering catches everything except cancellation and returns the placeholder. Test: two series, one truncated, one good; the good images print.
- **Folder and DICOMDIR import (A15-13, plausible).** A manual recursive walk that records a skipped entry per unreadable folder, at both call sites. Reproduce with `chmod 000` in a test skipped on Windows.
- **Floorplan underlay (A18-28).** `SavePng` writes a temp file in the same folder and replaces the target (all five callers benefit). `SavePng` swallows its errors today and returns null, so `Attempt` would see nothing: make it throw (or return the error) first. Then on failure keep the old path, keep the "underlay changed" flag set, and report through `Attempt`.
- **Open (A14-12, Q9).** `OpenFileAsync` returns a result (opened / not allowed / failed); the caller offers "Show in folder". There is no such constant today: the two attach pickers have different inline lists and both also offer "All files". This WP creates one `AttachableFileTypes` list, both pickers and `OpenFileAsync` use it, and a test pins that they do. "All files" stays in the pickers (see Q9), so a file of another type can still be attached; it then offers "Show in folder". No dialog inside the service.
- A14-17 (plausible, P3): `PdfText` takes the PDF gate. One line.
- UI check (rule 13) for the problem notices.
- After WP-01a only because both touch the shielding report service; the P1 fix goes first.

#### WP-08b: Phantom material overrides take effect (only if you choose it)

**Not built by default** (Q8): then architecture.md D19 and §12 get one line saying the overrides are not applied, and A16-09 is closed as "known, not applied". If Q8(a): set the recipe's materials from `PhantomMaterialOverrides.Current.Library` in the request mapper and use the same library in the thumbnails, the generator view model, the dose sites that read built-ins only (A16-09 and the two the verifier added) and anywhere else a search for the built-in library finds. Add a materials-hash key part **only when an override library is in effect**; with no file or an empty file every cache key is byte-identical to today's (a test pins an FBP key and a dose-table key with no file), so nobody's caches are invalidated and no simulation version is bumped (rule 9). State in the report whether the bone beam-hardening correction follows an override. Show the file's problems in the Settings section WP-08 adds. Write "user-entered materials" into the DICOM comment through WP-11b's shared `WriteSeries`. After WP-26 because both edit the request mapper. If Q8(b): delete the class and its tests, and remove only the phantom-materials part of D19. D19 is the general override rule that `radionuclide-data.json` relies on: it stays.

#### WP-09a: Start from last follows the retest chain

Skipping partial retests would be the wrong fix: it would take a re-measured test's readings from the older, failing run. Instead (rule simplified on 24 November; the first draft walked the `RetestOfSessionId` chain, which misses four real cases: a retest of an *older* session completed after a newer full session, two retests of one original, a retest whose parent was deleted so its link is NULL, and a completed session saved back to Draft): take the **newest completed full session** (one that is not a retest; an orphaned retest counts as a retest when it holds fewer tests than its suite) as the base; then, for each test of the resolved suite, take the newest stored result among the base and the **completed** sessions of the same unit dated after it, matching through the test's id history (`PreviousOf` / `IdsOf`, not the raw id, so a renamed test still matches), and remember the session it came from. Draft sessions are never a source. Readings, previous values and the notice come from those results; the notice compares against the root (full) session's stamp. A page owned by a test is copied from that test's session; a shared page from the newest session in the walk that holds any of its readers. Unit status keeps counting retests.

- **"Copy previous readings"** (`FillFromPrevious`) has the same blank-copy fault. It uses the same walk for readings **and input pages** (Start from last's page rule), ticks the in-calibration instruments of every session a copied value came from, and its message names each date copied from. It is input copying, not Q11.
- Delete the legacy overload and move the two `RoadmapFeatureTests` cases that use it onto the suite overload (named in the report, rule 4).
- **Tests first:** full session then a retest of two tests pre-fills all tests, the two from the retest; a retest of a retest; a full session newer than a retest wins; a retest of an older session completed after a newer full session contributes only its own tests; two retests of one original, the newer wins per test; a retest whose parent was deleted; a session saved back to Draft is ignored; a test renamed between the full session and the retest pre-fills from the retest; Copy previous readings after a partial retest fills all tests, including the input-page cells of the tests the retest did not hold.
- **"Previous" (Q11):** default (b) leaves the editor's Previous values and the report's Previous and Change columns as they are, recorded in `STATUS.md`. If (a): the same walk feeds them for sessions not yet signed; the report path keeps `GetPreviousCompleted` for signed sessions, with a test that signs a session after a partial retest, applies the change, reprints, and gets the same Previous column. Glossary row "Previous value" edited if (a).
- Docs: the stage A test-suite spec's section on starting from the last session and its edge-case table.

#### WP-09b: One rule for a free test id

One `SuiteIds.FreeTestId(baseId, definition)`: letters and digits only, starts with a lower-case letter, avoids current ids and every previous id (ignoring case), appends digits, cut to 40 characters. Used by the library copy (test id only; pages keep their own rule), the outline's copy and the new-test pattern. Update the three tests that expect `_2` and the doc comment. Test: the library id equals another test's previous id.
- The outline's "Copy" ids are pinned by four tests (`OutlineTests.cs:240/256/271`, `DuplicateTestPagesTests.cs:41`): rewrite them on purpose and name them in the report (rule 4).

#### WP-09c: Open Suite and Edit Draft reach the draft; notes boxes keep what is typed

- A23-01: in `RequestScreenAsync` skip the early "no draft" refusal only when an `enter` step is given, re-check after it returns, and refuse with a message, never silently. Test: a suite with a draft and a published row selected; both commands land on the draft. (Callers that pass no `enter` step keep today's behaviour.)
- A22-26 (not verified in the review): reproduce in a headless test (type "Pump " and Enter in the equipment box). Fix by keeping the raw text in a backing string per box, normalising into the definition without writing back to the box, and resetting the backing string on undo, discard and reload. Not on lost focus (Ctrl+S would lose text).
- UI check (rule 13).
- Nine callers pass an `enter` step, not two. The change reaches all nine: list them in the report and add a test for one of the other seven.

#### WP-09d: Editing a test id keeps its own input page and nobody else's

The id box updates on every keystroke, so re-pointing pages by matching the old id string can capture another test's page when a half-typed id equals that test's id. Track the owned pages by object reference: capture them (and the matching override pages) before the first change and set their test to the new id on each change. Refuse an id already used as an id or previous id. Test: tests `kvp` and `kvpTube` with owned pages; edit `kvpTube` to `kvp`x to `kv`; `kvp`'s page still belongs to `kvp`.

#### WP-09e: Column formula editor validates with the real context

Pass the suite's modality into the page editor context at both construction sites. Build column and cell contexts in one `FormulaContextFor(part)` from the same resolved scope (pages, constants, tests, unit attribute keys for the modality) that the suite validator uses, cached per editor. Refresh the error text from the formula setter and from `SetFormula`. Test: a column using a constant and a unit attribute shows no error and agrees with the validator.

#### WP-09f: Test Suites commands report their failures

Designer view models have no toast host, so `Try` there fails silently. Wrap Publish, Add To Release, Import, Export and the Releases tab's `Run` in `Attempt` / `AttemptAsync` and write the returned text to the screen's own message field. There are eight silent `Try` calls in the designer view models, not two (the audit lists them); one `NotifyUser` override in `VersionListViewModel` that writes to the screen's message field covers them all. Suite import also catches `UnauthorizedAccessException`, as template and release import already do. `SaveToLibrary` stops, with the message, when its flush fails, and keeps the unsaved edit. Test per command: a manager that throws leaves the message field non-empty. After WP-05 because both edit the suite and version list view models.

UI check (rule 13).

#### WP-09g: One owner for the suite and template file pickers

Delete the pane-level pickers and their data-context assignments; the pages (Test Suites, Report Templates) are the only writers. Use or delete the unused export title member. Test: after load the list's open-path picker is the page's handler. No reproduction step needed.

#### WP-10a: Shell: deferred navigation keeps its wiring; pages are released

- A18-01: a page change deferred by the leave guard must run the same wiring as an immediate one (Dashboard and Boards hooks, opening a simulation study). One code path for both. Test: with unsaved work, choose a study from another page, confirm leave, and the study opens.
- A17-01 (P3): the six disposable page view models are disposed when the shell leaves them and are not held by the root provider (create them outside the container's tracking, or through a scope the shell disposes). Test: navigate away, the view model is disposed once.

#### WP-10b: DICOM viewer: events from hosted dialogs, capture loss, save errors

- A25-01: ignore sources inside a hosted dialog (one helper replaces the control-type list), set the active pane only to one of the viewer's own panes, and act on keys only without modifiers. Tests: a click on a canvas inside the hosted dialog leaves the active pane unchanged; Ctrl+Space does not toggle cine.
- A02-11 (plausible): handle pointer-capture-lost on the image canvas by cancelling the tool in progress. Headless test that raises capture lost mid-drag.
- A18-22 (plausible): `SaveSeriesViewModel` has no toast host, so `TryAsync` would show nothing. Saving a series goes through `AttemptAsync` and writes the returned text to `ValidationMessage`; no new `catch (Exception` (rule 12).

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
- A11-02 (P3): after the stage returns, set the volume's slice thickness to the run's output thickness **only when it differs** (a `with` copy on every hit would break `Assert.Same` at `PipelineTests.cs:174` and `:260`).
- A13-01: the ADMIRE-style method treats a slice with no object ray as a slice to pass through unchanged instead of throwing. Test with a phantom shorter than the scan range.
- **No simulation-version bump (rule 9; the app patch number still rises):** keys change only for the affected requests and A13-01 used to throw, so nothing cached is invalidated. Stored studies per Q17; the list comes from the scan copy (rule 14).

#### WP-11b: Simulated series tags, long names, GPU probe, noise-free CNR

- A16-10: one `WriteSeries(job, result, reconstruction, folder)` used by acquisition and Reconstruct…; the reconstruction takes its dose through the job runner so both series read the same CTDI entry; comments and the private block come from the fingerprint. Test: the tag listing of a Reconstruct… series equals the acquisition's, except series identity.
- A15-14 (P3): before any slice is written, study and series description and model name are made ASCII and cut to 64 characters. Test with a 120-character accented name; golden listings unchanged.
- A10-01 (plausible, P3): if the probe's sentinel cannot be deleted, keep the device, report Available, log a warning and record that the probe finished so the next start does not call it a crash; dispose the device on every exception path. Test through an injectable delete seam.
- A11-04 (plausible, P3): first a test that runs a small noise-free image through the ACR metrics and records the background SD. Only if it is above 1e-6 HU, move both call sites to one "noise is off" rule that uses the reference difference and the quantum-noise flag.

#### WP-11c: Simulation: cancel of Acquire Again, slice cap in Reconstruct, version check

- **M08-2 (P2).** Cancelling **Acquire Again** runs `ReturnToDraft`, so a Complete study becomes Draft (or Failed) while it keeps its reconstructions, fingerprint and published DICOM (`SimulationJobs.cs:285-291`, `SimulationJobs.Acquisition.cs:112-117`). A cancelled or failed Acquire Again leaves the study exactly as it was. Test for cancel in the queue, cancel mid-stage and a failure.
- **M08-3 (P2).** The Reconstruct dialog has no slice cap: up to 5,041 slices where acquisition allows 64 (`SimulationRequestMapper.cs:116-118`, `ReconstructViewModel.cs:135`). Validate the slice count (and the estimated memory) in the dialog and again in the request mapper, with the same limit and message as acquisition.
- **M08-1 (P3).** Reconstruct re-runs the pipeline against the stage cache by design, but nothing compares the build's physics version with the study's fingerprint. When they differ, say so before starting ("this study was acquired with an earlier physics version; the new series will be computed from a new acquisition") and write it into the series comment. Correct the user guide's "from its raw data".
- No simulation-version bump (rule 9). UI check (rule 13) for the dialog message.

#### WP-12: Sync service: sign-in back-off; the backup job survives a file error

- A09-02: after 5 failed sign-ins for one account, or 20 from one address, within 15 minutes, each further attempt **is refused with HTTP 429 and a Retry-After of 2^n seconds** (n = failures beyond the limit, up to 5 minutes), **before the password is checked** (a server-side wait would not stop parallel guessing and would still run the password hash each time). The address is the client's, read from the forwarded header of the configured reverse proxy (add forwarded-header handling with the proxy's address as the only trusted source); without that the address limit would throttle every user at once. A correct password resets the account's counter; accounts are never locked permanently. State in memory only, no table. Tested through the endpoints. (A reverse proxy in front of the service is still good practice; the deployment note says so.)
- A09-03: `BackupJob` catches and logs file and permission errors and tries again at the next interval. Test with an unwritable folder.
- No desktop version bump unless `Olympus.Sync.Contracts` changes.
- **Bootstrap (M09-1, audit).** `/admin/bootstrap` has no authentication: whoever reaches an empty service first becomes its only administrator. Require a set-up secret from the service's configuration (refuse when it is unset), compare it in constant time, and refuse before hashing anything once an account exists. Tests for each.
- A reused refresh token revokes that device's tokens (M09-5). `BackupJob` goes on pruning after one failed delete.

#### WP-13: Database selector says what it does

A01-01 (confirmed, P3). Remove the unreachable Prod branch, keep the one file and its name (a real production file and its migration belong with the sync client), stop the Admin page calling it a test database, update architecture.md §5 and §1, remove the §12 "Database choice" row, update the glossary. After WP-02, which reads both configured locations.
- Name in the report the tests that set `appState` (`TestEnvironment.cs:119` and any other), and adjust WP-02's helper, which reads both configured locations, in the same change.

#### WP-15: Client accounts see only Approved shielding designs

M04-2 and decision N3. The client Shielding Designs tab lists Draft designs and prints their PDF (`UnitDesignsViewModel.cs:110-150`), while Draft test sessions are hidden from clients in three places. Filter in the manager, not the page: the design read used by client paths returns Approved designs only for a client account, and the report service refuses a non-Approved design for a client. Fleet comparisons stay as they are. Tests: a client lists and prints only Approved designs; a physicist still sees all. After WP-03e (same manager, and "Approved" gets its meaning there).

#### WP-16: QC checks have working days

M05-2 and decision N5. `DueFor`, `Summary` and the day grid have no weekday logic, so a daily check is "Missed yesterday" every Sunday and Monday while the grid shades weekends.

- One new column `QcChecks.WorkingDays` (rule 8 allows this one): a seven-day mask, default Monday to Friday for daily checks, all days for existing checks of other frequencies (so nothing else changes). CREATE, the upgrade path and the sync catalogue in the same change.
- A day that is not a working day is never due and never missed; "yesterday" in the missed rule means the previous working day. Weekly and monthly checks are unchanged.
- The check editor gets the seven day toggles for a daily check. The user guide page (`daily-qc.md`) and the glossary row are updated.
- **Characterisation tests first** for today's due and missed rules (a check created today, the Monday boundary, a check last done over four weeks ago), then the new cases: Friday done, Monday morning shows nothing missed; a check with Saturday ticked is missed on Sunday.
- WP-23 and WP-34b come after this one (same file, `QualityControl.cs`). UI check (rule 13).

#### WP-17: Nine user-visible bugs promoted from the P3 list

The audit re-checked the 584 unverified findings and confirmed these as bugs a user meets. One commit each, test first, each waiting for any open WP on its file:

- A17-21: saving a unit or site deselects the unit.
- A17-20: closing the visit plan leaves `_visitSiteId` set, so the plan can reopen after later tests.
- A18-02: search hits are listed twice when typing builds the index.
- A24-04: Retry after a failed re-measure does nothing.
- A24-17: a duration shows "1 min 60 s".
- A24-28: a preset pick is silently ignored while a field is invalid.
- A22-14: the stat-tick checkbox lacks the S415 guard (at least one column stays ticked). Route the setter through the guarded method; that also settles the dead `SetStatTick`.
- A17-07 and A19-09 (second-model review): both write *rounded* numbers back into stored shielding data (`ShieldingDesignEditorViewModel.cs:340` formats with `0.###`, `FloorplanSync.cs:82` re-rounds on every sync; the verification point hooks write rounded `Point.*` values while loading). Keep the stored value; round only for display. Test: open and save an unchanged design and an unchanged verification, every stored number is bit-identical.

#### WP-37: Page ids are fixed: delete the unreachable rename

Decision N4. `PageEditorViewModel.Rename`'s id branch, `RewriteDraft`, `RewriteColumnLocals` and `PageIdTaken` (complexity 57) have no caller a user can reach: the two production callers rename labels only and the XAML shows the id as read-only text. Delete the id branch and its tests; move the label-rename assertions (`PageEditorGapTests.cs:91`, `PageEditorViewModelTests.cs:72-107`) onto the label setters; remove the "cannot change" hints beside ids; update `docs/specs/test-suites-input-pages-entry.md` §4.3 (P-Q7) to say ids are fixed once created. After WP-09d and WP-09e (same files).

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
| WP-23 | Fewer queries: QC, Follow-ups, Studies | A04-11, A18-14, A17-23, A24-15, A24-24 | M | Opus | WP-20, WP-03c, WP-16 | - |
| WP-24 | Photos decoded off the UI thread | A14-18 | S | Sonnet | WP-20 | - |
| WP-25 | Floorplan: redraw and resync only when something changed | A02-26, A18-31 | M | Opus | WP-20, WP-10f, WP-08 | - |
| WP-26 | Simulation pages: parse snapshots once, quiet progress ticks | A06-01, A24-19, A24-20, A24-25, A21-02 | M | Opus | WP-20, WP-11a, WP-11b, WP-23 | - |
| WP-27 | Simulation numerics without changing a single bit | A10-08, A10-09, A12-25 | M | Opus | WP-20, WP-11a | - |

#### WP-20: Baselines, test data that can show the cost, and the "not worth it" rule

- The existing large-database perf tests are Explicit (plain `dotnet test` skips them) and their only assertion is a 5-second budget; the stress data has no suites with input pages, QC records, image series, studies, photos or floorplans. So most of Phase 2 cannot be measured today.
- Extend `StressData`: the X-ray room example suite (it has input pages; the seeded suites do not) with 2 layers and 20 pages; 5 QC checks per unit with 8 weeks of records; image series with follow-up links; 50 studies on the ACR phantom; 30 site photos at 12 MP; a floorplan with 100 barriers.
- Add Explicit facts that print the median of 5 runs after 1 warm-up: test entry (single edit, page-cell edit, bulk fill by Copy Previous and by meter import, View Suite, live preview), designer edit (test form, page editor, scope), Test Suites page load and selection, QC page load and record, Follow-ups load, Studies list and study screen load, a Set-up edit, a job progress tick, site-card photos, floorplan drag and property edit. Record command, machine and numbers in `STATUS.md`. Each Phase 2 WP re-runs the same facts.
- **Closing rule:** a speed finding whose baseline is under 50 ms per page load, under 16 ms per keystroke or pointer move, **or under 200 ms for a one-shot command the user starts (a bulk fill, recording a QC value, opening a dialog)**, is closed in `STATUS.md` as "measured, not worth it" and not built. The rule applies to every Phase 2 WP, whether or not its text repeats it; WP-21b, WP-21c, WP-21e, WP-22c and the N+1 half of A23-08 are the ones most likely to close. The critics expect this to close several (Test Suites loads, Releases tab, Studies list queries, pipeline canvas, the floorplan outline cache, page-cell notifications).
- Each fact names the WP whose finding it measures.

#### WP-21a: Formulas parsed once

- A bounded parse cache inside `FormulaParser.Parse`, keyed by **(text, sessionVariables, rowVariables)**: the two flags change the tree, and the same text is parsed in both contexts. It caches the whole result, failed parses included. Parsing reads neither culture nor constants, and trees are immutable, so nothing else belongs in the key.
- Safe for concurrent use (evaluation already runs on pool threads). At most 4,096 entries; texts over 2,000 characters are not cached; when full, drop the older half; a static clear for tests.
- Structural wins, which matter more than the cache: `Numeric` parses each limit once and evaluates the expression; `SuiteDependencyGraph.BuildPages(pages)` (page nodes only) used by `PageEvaluator`; overloads of `PageEvaluator.Evaluate` and `SuiteTestEvaluator.EvaluateSuite` that take a prebuilt graph.
- **No cache keyed by a suite version id.** The resolved test list differs per unit for one version (overrides, `when`, for-each instances), drafts change in place with no revision, and ids restart at 1 in every test database.
- Tests: `{row.x}*2` parsed with and without row variables, in both orders; the same for a session variable; 8 threads parsing a mixed set, each tree equal to an uncached parse; 10,000 distinct texts leave the size at or under the cap; the full suite run twice, once clearing the cache before each test and once warm.
- Cold run: the full `dotnet test` once more with an environment switch that an assembly-level before-each-test attribute (as `SignedOutAfterEachTest` does) reads to clear the cache. The structural wins are built whatever WP-20 shows; the cache itself only if "test entry: single edit" or "page-cell edit" is over 16 ms.
- Docs: a decision row and one line in architecture.md §6.7 (process-wide state); a glossary row "formula parse cache" (not the simulation stage cache or the frame cache).
- A null formula text is keyed as "". The audit counted about 5 to 20 parses per keystroke and about 1,000 per page edit, so expect the cache itself to close under the gate; the structural wins stay.

#### WP-21b: Test entry reuses its graph and reads only what evaluation needs

`TestSessionEditorViewModel` already holds the test graph for the dialog's lifetime; hold the page graph too and pass both to the evaluators. Add `InputValues()`: exactly what evaluation reads today, which is **readings and targets only** (`SuiteTestEvaluator.cs:197, 223, 226`; the first draft wrongly included stored page keys and the not-performed marker), without recomputing the page keys that the page slots already give the evaluator; the full `Values()` stays for saving and the unsaved-changes check. Oracle test: on a suite with a shared page, a page in conflict and a page test marked not performed, every entry's evaluation is identical through `InputValues()` and through `Values()`. Memoise each page's keys and clear them when the page changes. Compute the recorded page data once per visibility refresh. Tests: edit a page cell and close without saving, the editor still reports unsaved changes; two units on one suite version with different overrides and for-each counts evaluate independently.
- Build the dialog's page graph from all pages, not the conflict-filtered set. The page-key memo is cleared on every value write, not only on a row refresh.

#### WP-21c: Bulk fills evaluate once

`BeginBulk` / `EndBulk` in try/finally. While a bulk is open, an entry's evaluation only marks it dirty; keeping one empty reading and the property notifications still run per reading. `EndBulk` stops the page timer, rebuilds page slots if a page is pending, evaluates in the graph's order followed by its unordered entries (as the constructor does), then updates the page display and the summary once. Covers suite and legacy protocol entries. **Oracle tests:** for Copy Previous Readings and for meter import, every entry's evaluation, suite result and the saved-state string are identical bulk versus one at a time, on a suite with a dependency chain, a suite with input pages and a shared page, and a legacy protocol.
- With no timer, `FillPreviousPages` → `PageChanged` runs the page update at once: `PageChanged` checks the open bulk and only marks the page pending. Test for it. WP-21d is not needed first (the table keeps it only because both edit the same view model).

#### WP-21d: View Suite builds its pages once; page-cell edits refresh one row

- A19-05: analysis, page construction and page evaluation run once per dialog; each test is given only its pages. A shared page is one read-only view model shown under each test that reads it.
- A18-08: an edit keeps the table's row-count refresh (so a value in the last row still adds a row) and refreshes only the edited row's cells; whole-page refresh stays for set-content, replace, undo and paste. Tests for both cases. Built only if WP-20 shows it over the closing threshold.
- Extra test for A18-08: edit one cell of a page another test reads; that test's next evaluation sees the new value (the page-key memo from WP-21b is cleared on the value write). After WP-42, so the View Suite test can fail before this WP changes that dialog.
- UI check (rule 13).

#### WP-21e: Resolving a unit's suite: one connection, each read once

Inside one `ReleaseManager.ResolveFor`, open one connection and read pin, release, items, version and suite once each (two of them run twice today, each read on its own connection). Run the unit-testing tab's assignment load through `Loading.Run` for error handling. **Keep the re-resolve on click**: it exists so a changed pin or default release applies. Optional: memoise the parsed definition and its used keys for Published versions only, keyed by the content hash set at publish, never by id; when a cached definition is used the resolver always clones it. Test: resolve one version for two units with different make overrides and for-each components; the second result is unaffected by the first.

#### WP-22a: Test designer: one validation per edit, no repeated suite work

Re-measure first. Do not count on the parse cache (WP-21a's own gate will probably close it). **Three** full suite validations run per page-editor keystroke today: the draft's, `InputPagesCardViewModel.NotifyDetail` (line 120), and the page editor the card hosts, which is given no problems timer (line 258). All three go behind the one debounce below.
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

`PhotoLoader` (already keyed by path and last-write time, already size-capped at 32 entries) decodes to raw pixels on a background thread and creates the bitmap on the UI thread, at most two at once; raise the cap to cover a full site picker (at least 128). Shielding's site and unit photos already go through it; the one direct decode left is `ShieldingVerificationSections.cs:107`, which moves to it; the test that reads them synchronously is updated to await. WP-31 comes after this one (it makes `PhotoLoader` the only card cache, which is only fast once decoding is off the UI thread).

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
| WP-31 | One site-picker helper and one unit-count block | A19-04, A25-03, A17-19, A03-01 | M | Opus | WP-06, WP-33a, WP-24 | - |
| WP-32 | Shared reference-field sections and templates | A18-18, A25-04, A18-21 | M | Sonnet implements, Opus reviews | WP-07 | - |
| WP-33a | A status badge control | A25-05 | M | Sonnet | WP-00 | - |
| WP-33b | One helper for "is a dialog open", Run and the file pickers | A26-11 | S | Sonnet | WP-09g, WP-10b | - |
| WP-33c | Shared Set-up chrome for the simulation arrangements | A28-01 | M | Opus | WP-26 | - |
| WP-34a | One set of PropertyKind rules for the editor and the validator | A06-03 | M | Opus | WP-00 | - |
| WP-34b | One QC status rule | A04-12 | S | Opus | WP-23, WP-16 | Q18 |
| WP-34c | One mapping from the shielding design form to a design | A18-29 | S | Sonnet implements, Opus reviews | WP-06, WP-08, WP-01a | - |
| WP-34d | "Add test" in one place | A22-25 | S | Sonnet | WP-22a, WP-09b, WP-09f | Q19 |
| WP-35 | One photon-transport loop, same random-number stream (only if you choose it) | A13-03 | L | Opus | WP-27 | Q15 |

#### WP-30: One guarded drag start

The six copies differ in their press tracking in ways that matter, and no test starts a drag, so do not merge the state machines. One `DragStart.RunAsync(press, data, effects, onEnded)` in `Controls` (try, finally `onEnded`; no catch) called from the six views. (The viewer's `ViewerFileDrop` is a drop handler, not a drag start: it is not part of this.) The helper has no catch of its own: an exception in a drag start reaches the crash handler today and must still do so. Headless drag-start tests come first; none exists. Each view keeps its own press tracking. Fix the stale threshold comment. (The "unobserved exception" half of the finding was refuted: the crash handler catches it.)

#### WP-31: One site-picker helper and one unit-count block

Less is duplicated than it looks, and some differences are deliberate. Build a `SitePickerCards` helper (no reference to its owner: it takes a card-builder delegate and owns the states filter, the summary and the photos); the two pages keep their bound property names by forwarding, so the site-picker and layout tests need no edits. Add a `SiteUnitCounts` control for the count block only. The unit header and the open / switch logic stay per page. Fixes A17-19 here: the helper keeps no photo cache of its own and reads `PhotoLoader` (add a synchronous `TryGetCached(path, width)` for the card build); test: **overwrite** a site photo file in place (after WP-06 a replaced photo has a new file name, so a replace-through-the-editor test could not go red), the card shows the new one. Also fixes the stale selected state on the picker (A03-01, P3).
- UI check (rule 13). After WP-33a (both edit the Equipment Manager view).

#### WP-32: Shared reference-field sections and templates

- A18-18, A25-04: a static `ReferenceFieldSections.Build(fields, valueOf, linksFor)` and `ValidateFields()` used by the model editor and the component editor; change tracking and tab switching stay in the model editor. The field templates move to one shared resource dictionary. The CT protocols view is left alone.
- A18-21: **closed, not built.** The three-way switch only picks labels; revisit if a fourth list kind is added. Recorded in `STATUS.md`.
- UI check (rule 13).

#### WP-33a: A status badge control

Only the four-border sites the finding lists (nine groups at HEAD, not 14). Build on the existing `Controls/StatusBadgeCell.cs` class-to-icon map; do not add a second one. A `StatusBadge` control takes a style class and an icon; its template root stays `Border.StatusBadge` with styles in `Styles/Controls.axaml` (no per-view styling, no new colours). View-model booleans stay. The layout tests are the oracle.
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
- If WP-20's closing rule cancels WP-23, this WP builds `QcStanding.Evaluate` itself (with the characterisation tests WP-23 lists) before using it in the three places. After WP-16.

#### WP-34c: One mapping from the shielding design form to a design

`Save` and the unsaved-changes snapshot differ on purpose (validated numbers versus lenient ones). One `ApplyTo(design, name, revision, patients, workload)`: Save passes validated values, the snapshot passes the lenient ones. Characterisation test first: for an invalid form the snapshot is field for field what it is today, and an unchanged design still reports no unsaved changes.
`ApplyTo` writes into a copy of the design; the copy replaces the live design only after the manager returns success (the editor has the same edit-the-live-object habit WP-06 fixes elsewhere).
- `SaveFloorplanFiles` writes the floorplan files and their paths onto the live design before the save: it writes onto the copy too, and a failed save deletes the files it wrote.

#### WP-34d: "Add test" in one place

Per Q19. There are four add paths, not three: the ribbon button, Ctrl+N, Add To Suite and `ScopeViewModel.AddTestHere`. (a): all four share the outline's insert and remove; the draft tests that pin the old insertion point are rewritten against it. (b): share only the id and construction code (`SuiteIds.FreeTestId` from WP-09b) and leave placement alone.

UI check (rule 13).

#### WP-35: One photon-transport loop, same random-number stream (only if you choose it)

**Not built by default (Q15).** This is the hottest loop in the simulator, the two copies work, and a merge that shifts the random-number stream changes old studies without any test failing. If you want it:

The scatter and dose loops draw random numbers in different orders from different streams, and the GPU shader copies the CPU order. A changed stream gives an old study's next reconstruction different scatter for the same seed, and statistical tests cannot see it. So:
- **Acceptance is bit-identical scatter and dose tallies for fixed seeds**, against frozen copies of both old loops, covering forced detection with k < N and k = N, uncollided tally, primary-only, partial rotation, and both scatter uses (acquisition and kernel generation). The shared walker calls the collision hook at the same point and lets it draw.
- The two options records stay two records (or share a base with no defaults): their batch sizes differ (2048 and 8192), and batch size sets the stream and is part of cache keys. A test pins the option text and both cache-key texts byte for byte.
- No shader change, no simulation-version bump (rule 9). Release timing of the scatter stage before and after (this is the hottest loop). Explicit GPU tier as in WP-27.
- If bit-identity cannot be reached: stop and keep two loops.
- After WP-27 only if WP-27 is built (same files); otherwise it can start once you choose it.

### 4.4b Phase 3b: simplification found by the audit (30 passes)

The audit ran 30 passes looking for functions that can be combined or simplified so that total cyclomatic complexity falls, and checked every candidate adversarially. 194 survive; together about 1,150 to 1,250 points out of 29,836 (about 4 %). The register, candidate by candidate with sites and traps, is `Claude outputs/audit-2026-11-24/00-simplification-register.md`; candidate ids below (S17-2 …) are its ids. Rule 16 applies to all of these. **The lead asks you before starting this phase.** Every WP here: characterisation tests first where the register says risk B or C; no behaviour change; the complexity before and after (`lizard`, plus a hand count where the register gives one) goes in the WP report.

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-60 | Helpers with no possible behaviour change | - | M | Sonnet, lead reviews | WP-03d, WP-37 | - |
| WP-61 | Test-only code moves out of the app | - | M | Sonnet | WP-60 | - |
| WP-62 | Finish the move to the `Db` helpers | - | L | Opus, regulated review | WP-03e, WP-60 | - |
| WP-63 | One set of small text helpers | - | M | Sonnet implements, Opus reviews | WP-07, WP-62 | - |
| WP-64 | Suite model and designer: shared pieces | - | M | Opus | WP-22a, WP-34d, WP-60 | - |
| WP-65 | View-model bases and shared view pieces | - | M | Opus | WP-31, WP-32, WP-63 | - |

#### WP-60: Helpers with no possible behaviour change

Risk class A only. `Db.EnsureColumns` for the 21 inline "column missing, then ALTER" blocks and the private `ShieldingManager.EnsureColumn` (S17-2; also about 55 fewer `PRAGMA` queries at start-up; the column order stays today's call order). The lexer's one-character token table and the typesetter's operator and statistic tables (S02-1, S02-2; −16 and −17 measured). One thread-count and parallel-options helper for 17 sites in the simulation library (S12-6; the value is identical, so results cannot change). `RequireKnown` in `ShieldingVerificationManager.Validate` (S03-1; same messages, same order). The longest-run routine shared by `SuiteDiff` and `TemplateDiff` (S15-2). The 16 members with no caller at all (register, S11 table 1), except the ones marked as product decisions. About −120.

#### WP-61: Test-only code moves out of the app

About 30 functions that only tests call are test tools, not dead code: the HVL group, `SizeDose`, `MaterialMixing`, `CtNumberFit`, the synthetic DICOM builders (not `CtSlice`, which production uses), the reverse request mapper, `ViewerRibbonLayout`. Move them to the test projects' support folders (WP-40) unchanged; nothing is deleted, no test changes what it asserts. Test seams (`UseForTests`, `CalculateBarrier`, and the like) stay where they are. About −120 from production. After WP-27 if it is built (same physics files).

#### WP-62: Finish the move to the `Db` helpers

86 raw command sites in 12 files and 39 `last_insert_rowid` sites move to the existing `Db.Query` / `Db.Execute` plus three small additions (`Db.Insert` returning the new id, 0 when no row was inserted; `Db.Scalar<T>`; `Db.QueryFirst<T>`), one manager per commit (S17-1, S17-3). **Three private `Db()` helpers do not do what `Db.Value` does and must not be swapped for it:** `ReferenceDataManager.Db(string?)` and `UserManager.Db(string?)` trim and turn blank into NULL (keep them, or promote one `Db.Text`); `ShieldingManager.Db(object?)` stores dates and booleans as they are, where `Db.Value` would rewrite them in approved designs (leave it). A characterisation test per manager writes a row through the old code and the new code and compares the stored bytes column by column. The sync service is a separate project and is not part of this. About −55 and −400 lines.

#### WP-63: One set of small text helpers

`NullIfBlank` and `TextOr` for the 24 private helpers and 57 inline sites (S12-2, S13-2); the copies that do **not** trim, and the five `IsNullOrEmpty` sites, stay as they are because stored text would change. `Plural` for the 8 helper copies and the inline sites that fit it (S12-1; several have their own grammar and stay). The whitespace `Norm` (5 sites, S12-16) and the filter text match (S12-18, comparison kept per site). Best-effort folder and file delete (S12-3; lower `catch-count.txt` in the same commit). The culture-then-invariant number parsers are **not** here: they are WP-07's. About −150.

#### WP-64: Suite model and designer: shared pieces

One page-patch schema table for `MergePageObject`, `PageDiff` and the six key lists (S01-3; −19 measured; `PageDiff` keeps throwing where `MergePageObject` sets S420). `SuiteDiff.CompareSteps` reused by the scope comparison (S15-1; wording pinned by `SuiteViewerImagesTests`). The three identical `IFormulaSymbols` copies become one with today's output (S20-2 part a); showing page symbols in the viewer where the designer shows them is A20-08's fix and a visible change, done here only if you say so. The walkthrough image loader shared by the suite viewer and the test-session editor (S12-4). `Derive` calls `Diff` (S01-2; stored override JSON, so a test compares the output for every op kind). Rule 16's JSON trap applies to every helper here. About −90.

#### WP-65: View-model bases and shared view pieces

A unit-tab base for the Reports, Designs, Components and Service Log tabs (S06-1; `_unitSelected` stays per subclass). One file and folder picker helper for the 11 view pickers and one designer key handler (S08-1, S08-2). The open-site block shared by `EquipmentManagerView` and `ClientReportViewerView` (S18-2 stage 1, about −110 XAML lines; `PageLayoutGuardTests`' page list gains the shared file). The `RequiredFields` helper for the unit and site editors (S06-3; message text pinned). The site-picker base itself is WP-31. About −80. UI check (rule 13).

### 4.5 Phase 4: test projects

| WP | What | Findings | Tier | Who | After | Needs |
|---|---|---|---|---|---|---|
| WP-40 | Shared test support | T05-04, T08-01 | M | Sonnet | WP-00 | - |
| WP-41 | Tests free of clock, platform and machine state | T02-03, T08-02, T03-01, T03-04 | M | Sonnet | WP-40, WP-02 | - |
| WP-42 | Tests that cannot fail or assert the wrong thing | T03-02, T07-01 | S | Sonnet | WP-40 | - |

#### WP-40: Shared test support

One `TestSupport` folder per test project (no new shared assembly): one fake timer, one fake host, the shared user and sign-in wrappers, suite assignment and set-up helpers, one repository-root helper. The shared helper is a superset; a copy that behaves differently on purpose stays, with a name that says how. **Runs right after WP-00, before Phase 1, as a single branch**, so later WPs write tests against the shared helpers and do not collide with a mass edit of test files. No test may change what it asserts.
- Also provides `TestCulture.Use(name)` (current thread only, restored on dispose) for WP-07.
- From the audit's pass over the tests (register S19): an `AdminDatabaseTests` base class for the 46 classes that copy the same constructor and `Dispose` (keep `currentUser = null` in the base `Dispose`); the FakeTimer copies number eight plus `IdleTimer`, and the `BlockCanvas` FakeHost and the Olympus_2.Tests FakeTransport differ on purpose and stay; one `TestWindows.Show`; one repo-root walk per project (the two `[CallerFilePath]` walks stay). Sixteen families of Facts that differ only in literals become Theories as a separate commit, with the display-name change named in the report and `docs/architecture/10-tests-olympus2.md` updated.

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
| 3 | WP-03a, WP-04, WP-09b, WP-09c, WP-09d, WP-10a, WP-10b, WP-10c, WP-10d, WP-10e, WP-10f, WP-11a, WP-11b, WP-12, WP-13, WP-14, WP-16, WP-20, WP-30, WP-33a, WP-34a, WP-36, WP-41, WP-42, WP-50 | - | Q16, Q17 |
| 4 | WP-03b, WP-05, WP-09a, WP-09e, WP-11c, WP-17, WP-21a, WP-22c, WP-24, WP-27 | - | Q11 |
| 5 | WP-01a, WP-03c, WP-07, WP-07m, WP-09f, WP-21b, WP-21e, WP-22a, WP-35, WP-37 | - | Q2, Q5, Q5b, Q6, Q15 |
| 6 | WP-01b, WP-01c, WP-03d, WP-08, WP-09g, WP-21d, WP-23, WP-32, WP-34d | - (Q1 answered) | Q9, Q13, Q19 |
| 7 | WP-03e, WP-06, WP-07b, WP-21c, WP-22b, WP-25, WP-26, WP-33b, WP-34b, WP-60 | - | Q2, Q18 |
| 8 | WP-08b, WP-15, WP-31, WP-33c, WP-34c, WP-61, WP-62, WP-64 | - | Q8 |
| 9 | WP-63 | - | - |
| 10 | WP-65 | - | - |

**Core set.** These twenty remove the confirmed risk to regulated records and to data: WP-00, WP-02, WP-14, WP-40, WP-36, WP-03a, WP-03b, WP-01a, WP-01b, WP-01c, WP-07b, WP-03c, WP-03d, WP-03e, WP-04, WP-05, WP-06, WP-07m, WP-08, WP-09a. (WP-40 and WP-36 fix nothing themselves; the others build on them.) The plan has done its main job when they are merged. Everything else is worth doing but optional: any other WP can be stopped or dropped without leaving a half-done change, and **the lead asks you before starting Phase 2, Phase 3, Phase 3b or Phase 5.**

Priorities:

1. **WP-00**, then **WP-02** (the backup bug) and **WP-14** (the tube-output example, one line): neither needs anything from you.
2. **WP-40** (shared test support) and **WP-36** (a mechanical file split), so later WPs write tests against shared helpers and land in small files; **WP-00t** (triage) alongside.
3. **WP-03a, WP-03b, then WP-01a, then WP-01c and WP-08.** The lead-equivalent work writes audit rows the first two introduce, and WP-01c (a wrong verification Pass) uses WP-01a's review list. **WP-01b** straight after WP-01a (Q1 is answered); **WP-07b** after WP-08 (it needs a backup copy for its before-and-after run, rule 14).
4. The rest of the core set (WP-03c, WP-04, WP-05, then WP-03d and WP-03e, WP-06, WP-09a, WP-07m), then WP-17 and the rest of Phase 1 (WP-07 needs a backup copy for its scan, rule 14).
5. **WP-20**, then Phase 2: WP-21a, WP-21b, WP-21d, WP-21c in that order, with WP-23 alongside. WP-42 and WP-34a are pulled forward because WP-21d and WP-22c wait for them; WP-24 comes before WP-31. Re-measure before WP-22a.
6. The rest of Phase 3 and Phase 4, then Phase 3b (WP-60 to WP-65, in number order), then the WP-50 sweeps slice by slice.

Run at most three branches at a time: each needs your merge, and every merge means the other open branches must be brought up to date. The table shows what is allowed, not what to start together.

## 6. Risks

| Risk | Guard |
|---|---|
| A fix changes a number in an existing report or record. | Rule 10. WP-01a, WP-07, WP-07b and WP-08 (the radionuclide file) list the affected records before changing code. The one number known to be wrong (the lead equivalent) is printed corrected, with the old value beside it (Q2). Changes to the Previous column and to QC counts (Q11, Q18) are not built until you answer. |
| A cache returns a stale or wrong result. | WP-21a's key is the full parse input; no cache is keyed by a database id; targeted tests (row and session context, two units on one version, concurrency, cap) plus the suite run cold and warm. |
| The plan is too big to finish. | The core set in §5 is twenty WPs; everything after it is optional and stoppable, and the lead asks before each later phase. |
| "Faster" code that is not faster, or work on a cost nobody feels. | WP-20's closing rule: under threshold, closed and not built. |
| A merge of "duplicates" removes a difference that was deliberate. | Characterisation tests first; each merge WP names what stays separate; one duplicated piece per WP. |
| A simulation change breaks reproducibility from a seed. | Rule 9; WP-27 and WP-35 compare with frozen copies bit for bit; WP-35 is not built by default (Q15) and is dropped if that cannot be met. |
| A stricter rule makes stored data unreadable. | Readers of stored data stay tolerant (WP-07 lists, WP-34a templates, WP-08 data files); scans of stored data before each such change. |
| Parallel branches collide. | The "After" column includes same-file ordering; §5's waves and the rule that a wave is only the earliest start; the claims file. |
| You restore an older backup, or open new data with the previous version. | No WP adds a table, and only WP-03e and WP-16 add a column; nothing is marked "done once" in settings; the review list and scans are recomputed, so they are the same after a restore. The only schema changes are the two columns of WP-03e and WP-16, each with a tested upgrade path; an older version ignores them. Each data WP report states what the previous version would write back (WP-01a: the old lead equivalent, which the list finds again; WP-03a and WP-03b: no barrier or point audit rows; WP-06: the old photo name). |
| The plan is wrong about the code. | Rule 3 and rule 4; a WP whose premise fails stops and reports instead of forcing the change. |

## 7. Coverage

Every P1 and P2 finding of the review, and every bug the verification confirmed or left plausible, is owned by exactly one WP (its "Findings" cell) or listed in §1 as out of scope; a script checks this on every revision of the plan. P3 findings are owned by WP-00t's triage. `STATUS.md` is the running record once work starts. **Owned but not settled by a fix** (so nobody reads the table as "fixed"): A18-21 is closed, not built; A13-03 is built only if you choose WP-35; A04-12 waits on Q18 and A22-25 on Q19; A25-03 and A02-04 are fixed only in part (WP-31 and WP-30 say which part). The audit's own findings (M07-1 and the rest) are owned by the WPs added on 24 November; its P3 list (audit report §4.3) not named in a WP joins WP-00t's triage.

## 8. Kick-off message for the lead agent

> Read AGENTS.md, CONTEXT.md, `docs/code-review-2026-11-20/plan.md` (the plan) and `STATUS.md` beside it. You are the lead agent; "you" in the plan means the owner. Pick the next WP: the first in §5's priority list whose state in `STATUS.md` is "not started", whose "After" WPs are all merged into `master`, whose questions are answered or defaulted (§3), and whose files no open branch or claim holds; at most three branches open; ask the owner before starting Phase 2, 3, 3b or 5. For that WP: claim the files; re-find its findings and its P3 fold-ins; write the tests first; implement, or brief the sub-agent the WP names; read the whole diff; get the second-model review where rule 11 asks for it; run the final check; update the docs (rule 7, but never `STATUS.md` on a branch); bump the version (rule 6); commit and push the branch; report in five lines with the branch and hash. A WP is done when its final check is green and its branch is pushed; it counts for "After" only once the owner has merged it. After each merge, update `STATUS.md` on `master` and commit it. If a WP's premise does not hold in the code, stop and report.

