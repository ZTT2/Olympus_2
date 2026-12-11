# Testing dialog and Focus mode (TST): 17 picked ideas

Page summary: The core workflow: Start Test opens the testing dialog (Tests, Walkthrough, Summary, Test equipment, Images) with side-by-side report preview, Focus mode, signing, amendments and peer review.
Tabs: Tests, Walkthrough, Summary, Test equipment, Images, Report preview, Focus mode

## TST.01 Failed test quick actions [S, High impact, QoL]
When a reading fails, show inline buttons: re-measure, add standard finding, note possible cause, create follow-up now. Today the failure only counts up on Summary.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-card'><div class='mk-row'><b class='mk-grow'>kVp accuracy @ 120</b><span class='mk-pill bad'>Fail 6.2 %</span></div><div class='mk-row mk-hl'><span class='mk-btn'>Re-measure</span><span class='mk-btn'>Add finding</span><span class='mk-btn'>Likely cause</span></div></div></div>

## TST.02 Per-test notes with photo [S, Med impact, Addition]
A note field and camera or file button on each test card, printed under that test in the report. Session notes today are one big box.

## TST.03 Test timer and time per section [S, Low impact, Addition]
An optional running clock for the test with elapsed time per section, saved on the test. Gives real data for quoting visits and spotting slow tests.

## TST.04 Jump to next failed or empty [S, Med impact, QoL]
Keyboard shortcut and header button to jump to the next failed or unanswered reading across tabs, in both normal and Focus mode.

## TST.05 Flag a test to review later [S, Med impact, Addition]
A flag button on a test card marks 'check this with the vendor / recheck'. Flags list on Summary and block signing until cleared or dismissed.

## TST.06 Environmental conditions record [M, High impact, Addition]
Capture room temperature, pressure and humidity once per test, auto-fill ion chamber correction factors, and print them in the report. Common manual step for dosimetry readings.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Conditions</span></div><div class='mk-row'><div class='mk-input'>21.4 °C</div><div class='mk-input'>101.3 kPa</div><div class='mk-input'>42 %</div></div><div class='mk-tile info mk-hl'>Pressure/temperature correction: 1.003 applied to ion chamber readings</div></div>

## TST.07 Instrument calibration factors on readings [M, High impact, Addition]
Pick a test instrument and its calibration factor applies to raw meter readings automatically, shown beside the value. Removes mental math and typos in dose tests.

## TST.08 Reading history sparkline in the card [M, Med impact, Addition]
Each test card shows the last five results as a sparkline with the limit band, beside the existing Previous value. Drift is visible while you are still at the unit.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-card'><div class='mk-row'><b class='mk-grow'>CTDIvol accuracy</b><span class='mk-small mk-muted'>Prev 3.1 %</span></div><div class='mk-row'><div class='mk-barc' style='width:30%'></div><div class='mk-barc mk-hl' style='width:55%'></div><div class='mk-barc' style='width:70%'></div></div><span class='mk-small mk-muted'>Trending up, limit 10 %</span></div></div>

## TST.09 Pass, fail and trend explanation [M, Med impact, Addition]
A 'why' popover on any result: the formula with your numbers, the limit, the source (state rule, AAPM report) and what the margin is. Helps trainees and client questions.

## TST.10 Suggested follow-up text on Complete [M, High impact, Change]
Before Complete, preview the follow-ups it will create, with editable wording, severity and responsible person, instead of creating them blind afterwards.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Complete test: 2 follow-ups</span></div><div class='mk-card'><div class='mk-row'><span class='mk-pill bad'>High</span><span class='mk-grow'>Recalibrate CTDI (9.4 %)</span><span class='mk-btn'>Edit</span></div><div class='mk-row'><span class='mk-pill warn'>Med</span><span class='mk-grow'>Replace phantom cap</span><span class='mk-btn'>Edit</span></div></div><div class='mk-row'><span class='mk-btn ghost'>Cancel</span><span class='mk-btn pri mk-hl'>Complete</span></div></div>

## TST.11 Reading entry by dictated sequence [M, Med impact, Change]
In Focus mode, speak a whole row ('one two point one, one two point three') and Olympus splits it across the row's cells. Voice entry today handles one reading at a time.

## TST.12 Shared bench: two-person split entry [L, Med impact, Addition]
Two physicists enter different sections of one test at the same time from two devices, with live conflict markers. Today the Phone companion is one person only.

## TST.13 Auto-fill from scanner or dose report [L, High impact, Addition]
Import a CT dose structured report or Mammo RDSR from the unit to prefill technique, CTDIvol and DLP readings, with a diff against what you typed.

## TST.14 Test plan before start [M, Med impact, Addition]
A pre-test sheet: which tests apply to this make and model, required instruments with calibration status, phantoms and estimated time. Skip or defer tests up front with a reason.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Plan: CT 2 · Revolution EVO</span><span class='mk-btn pri'>Begin</span></div><div class='mk-list'><div class='mk-li'><span class='mk-dot ok'></span>Ion chamber 4 <span class='mk-muted mk-small'>cal. valid</span></div><div class='mk-li'><span class='mk-dot warn'></span>Phantom 16 cm <span class='mk-muted mk-small'>cal. due 18 days</span></div><div class='mk-li mk-hl'>Skip: MTF (vendor did, attach report)</div></div></div>

## TST.15 Review mode for peer reviewers [L, Med impact, Rework]
A dedicated reviewer view: only changed or failed readings, inline comments pinned to a test, and a checklist before Approve. Better than reading the whole report.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Review: CT 2 test</span><span class='mk-btn'>Return</span><span class='mk-btn pri'>Approve</span></div><div class='mk-row'><div class='mk-col mk-grow'><div class='mk-li mk-hl'>CTDIvol 9.4 % <span class='mk-pill bad'>Fail</span></div><div class='mk-li'>kVp 1.8 % <span class='mk-pill ok'>Pass</span></div></div><div class='mk-side'><b>Comments</b><div class='mk-small mk-muted'>Pat: recheck chamber position</div><div class='mk-input'>Add comment…</div></div></div></div>

## TST.16 Smart retest of marginal results [M, Med impact, Change]
Mark readings within 10 percent of a limit as marginal and offer to repeat them once before Complete, storing both attempts and the mean. Cuts avoidable failures.

## TST.17 Trainee guidance overlay [L, Med impact, Addition]
For supervised trainees, show an expandable hint per test: the physical setup, common mistakes and the walkthrough image, with a supervisor sign-off per section.

