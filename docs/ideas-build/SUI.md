# Test Suites (SUI): 18 picked ideas

Page summary: Administrators build, version and release the test suites that physicists run, with overrides, input pages and a test library.
Tabs: Suites, Releases, Test Library

## SUI.01 Preview impact on past sessions [L, High impact, Addition]
Before publishing, re-run the draft on the last signed sessions of its modality and list tests whose result would change, such as Pass to Fail. Prevents unnoticed limit changes.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Publish v4 · Impact</span><span class='mk-btn pri'>Publish v4</span></div><div class='mk-row'><div class='mk-tile warn mk-grow'>Would flip<br><b>3</b> of 48 sessions</div><div class='mk-tile ok mk-grow'>Unchanged<br><b>45</b></div></div><div class='mk-list'><div class='mk-li'>CT uniformity · North Clinic CT 2 <span class='mk-pill bad'>Pass → Fail</span></div><div class='mk-li'>kVp accuracy · East Imaging CT 1 <span class='mk-pill bad'>Pass → Fail</span></div><div class='mk-li'>Noise · Lakeside CT 3 <span class='mk-pill ok'>Fail → Pass</span></div></div></div>

## SUI.02 Saved test scenarios [M, High impact, Addition]
Keep named sample-reading sets per test ('exactly at limit', 'all zero', 'missing reading') with expected results. They re-run on each edit and before publish like unit tests.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Scenarios · Tube output linearity</span><span class='mk-btn '>Add scenario</span></div><div class='mk-list'><div class='mk-li'><span class='mk-pill ok'>ok</span> Typical readings → Pass</div><div class='mk-li'><span class='mk-pill ok'>ok</span> Exactly at upper limit → Pass</div><div class='mk-li'><span class='mk-pill bad'>bad</span> Reading missing → expected Not performed, got Fail</div></div></div>

## SUI.03 Cite a standard on each limit [M, High impact, Addition]
Add a source to a test or limit: a Resources document and page, or free text such as 'AAPM TG-233'. Shown in the walkthrough and the report, so every limit has its basis.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Edit test · Limits</span></div><div class='mk-list'><div class='mk-li'>Pass within <b>± 5 %</b> of target</div><div class='mk-li'>Fail beyond <b>± 10 %</b></div></div><div class='mk-row mk-hl'><span class='mk-pill info'>Source</span><span class='mk-small'>ACR CT Manual 2022, p. 31</span><span class='mk-btn ghost'>Change</span></div></div>

## SUI.04 Accreditation coverage matrix [L, High impact, Addition]
Map suite tests to the requirements of ACR, state rules or a client contract and show which are covered or missing per modality. Gaps appear before an audit, not after.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Coverage · CT</span><span class='mk-btn ghost'>Requirement set: ACR 2022</span></div><div class='mk-list'><div class='mk-li'><span class='mk-pill ok'>ok</span> Alignment lights · 1 test</div><div class='mk-li'><span class='mk-pill ok'>ok</span> CT number accuracy · 2 tests</div><div class='mk-li'><span class='mk-pill bad'>none</span> Gantry tilt accuracy</div><div class='mk-li'><span class='mk-pill warn'>info only</span> Table indexing</div></div></div>

## SUI.05 Test usage statistics [M, Med impact, Addition]
Per test: how often it is run, marked Not performed, fails, and the median time spent. Tells which tests to prune, reword or move, based on real visits.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Usage · CT suite v3 · last 12 months</span></div><div class='mk-list'><div class='mk-li'>kVp accuracy <div class='mk-barc' style='width:95%'></div> 118 runs · 2 % fail</div><div class='mk-li'>Gantry tilt <div class='mk-barc' style='width:30%'></div> 40 runs · 70 % not performed</div><div class='mk-li'>CT dose index <div class='mk-barc' style='width:92%'></div> 115 runs · 9 % fail</div></div></div>

## SUI.06 Limit sanity check from fleet results [M, Med impact, Addition]
When a limit changes, compare it with the spread of real results for that test and warn if it would fail over 10 % of units or none at all.

## SUI.07 Formula evaluation trace [M, Med impact, Addition]
Under a formula show each sub-expression with its value for the sample readings, so a wrong result can be traced to the step that caused it.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Formula trace</span></div><div class='mk-mono mk-card'>abs(mean(r) - target) / target * 100</div><div class='mk-list mk-mono'><div class='mk-li'>mean(r) = 100.4</div><div class='mk-li'>target = 100</div><div class='mk-li'>abs(0.4) / 100 = 0.004</div><div class='mk-li'>× 100 = <span class='mk-hl'>0.4 %</span> → Pass</div></div></div>

## SUI.08 Find and replace across suites [M, Med impact, Addition]
Search formulas, labels, limits and walkthrough text across every draft and list matches with a replace-selected option. Cuts the pain of renaming a constant or unit label.

## SUI.09 Multi-select tests in the outline [S, Med impact, QoL]
Select several tests with Shift or Ctrl to move, delete, copy to library or set a group. Today each action works on one test.

## SUI.10 Start a suite from another suite [S, Med impact, QoL]
New suite offers 'Copy from' a version of any suite, including another modality, so near-identical suites (DR and CR, or two MR field strengths) are made quickly.

## SUI.11 Auto-write the change note [S, Low impact, QoL]
Pre-fill the Change note at publish from the diff ('2 tests added, kVp limit 5 % → 3 %'). The admin edits instead of typing from scratch.

## SUI.12 Check library copies for drift [M, Med impact, Change]
Show which suite tests were copied from a library entry and have since differed, with a compare and 'update from library' choice per copy. Copies stay independent unless you choose.

## SUI.13 Second-admin publish approval [M, Med impact, Addition]
A draft can be sent for review; another administrator reads the diff and impact, and approves before the version publishes. Mirrors peer review on signed reports.

## SUI.14 Pilot a release with chosen users [M, High impact, Change]
Publish a release to a pin group first, watch for problems, then promote it to practice default in one step. Safer than switching everyone on the first day.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Release 2026-Q4</span><span class='mk-btn pri'>Promote to default</span></div><div class='mk-row'><span class='mk-chip on'>Pilot</span><span class='mk-chip'>Default</span></div><div class='mk-list'><div class='mk-li'>Pinned: A. Chen, R. Patel <span class='mk-pill info'>2 users</span></div><div class='mk-li'>Sessions on release: 7 · Problems: 0 <span class='mk-pill ok'>ok</span></div><div class='mk-li'>Default users: Release 2026-Q2</div></div></div>

## SUI.15 Release differences view [M, Med impact, Addition]
Compare two releases per modality: suite versions, template versions and make templates, with the test-level changes listed. Today only suite versions compare.

## SUI.16 Typical minutes per test [M, Med impact, Addition]
Store or learn an average duration for each test and total it per suite. Visit planning and the calendar can then estimate a CT annual at, say, 4.5 hours.

## SUI.17 Printable suite procedure book [M, Med impact, Addition]
Export a published suite version as a formatted PDF procedure: purpose, equipment, steps with pictures, limits and sources. Useful for new physicists, clients and regulators.

## SUI.19 Starter packs from published reports [L, Med impact, Addition]
Offer ready tests from AAPM or ACR guidance (TG-233 CT, ACR MRI, TG-150 flat field) as installable packs that land in the Test Library, with sources already filled.

