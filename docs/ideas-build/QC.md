# Quality Control (QC): 19 picked ideas

Page summary: Cross-site QC lens: every unit's daily and weekly checks, day grid, floor plan, technologist review and trends.
Tabs: QC list, Awaiting review, Health, Week, Month, Floor plan, Model families

## QC.01 Early drift warning on checks [M, High impact, Addition]
Flag a check when five values in a row sit on one side of its mean or trend toward a limit, before it fails. Catches tube or coil decay early.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Water CT number</span><span class="mk-pill warn">Drifting up</span></div><div class="mk-canvas" style="height:70px"></div><div class="mk-hl mk-small">5 values rising, all above the mean. Limit 4.0 HU, last 3.1 HU.</div><div class="mk-row"><span class="mk-btn">Watch</span><span class="mk-btn ghost">Dismiss</span></div></div>

## QC.02 Suggest limits from baseline values [M, Med impact, Addition]
After 20 records on a check with no limits, offer mean plus or minus 2 SD as limits for the physicist to accept. Saves typing limits per unit.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Set limits from baseline</span></div><div class="mk-card"><span class="mk-small">Last 20 values: mean 0.4 HU, SD 0.8</span></div><div class="mk-row"><div class="mk-input mk-grow">Lower -1.2</div><div class="mk-input mk-grow">Upper 2.0</div></div><div class="mk-row"><span class="mk-btn pri">Accept limits</span><span class="mk-btn ghost">Not now</span></div></div>

## QC.03 Missed-check streak notification [S, Med impact, Addition]
Send a bell notice to the unit's physicist when a daily check is missed three working days running, so a silent site is noticed.

## QC.04 Compare a check across similar units [M, High impact, Addition]
Overlay the same check from units of the same make and model on one trend chart. Shows whether one scanner is the outlier.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Water CT number</span><span class="mk-chip on">Model family</span></div><div class="mk-canvas" style="height:80px"></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> CT 1 · Revolution EVO</div><div class="mk-li"><span class="mk-dot ok"></span> CT 2 · Revolution EVO</div><div class="mk-li"><span class="mk-dot warn"></span> CT 3 · Revolution EVO, outlier</div></div></div>

## QC.05 Copy a checklist to similar units [M, High impact, Addition]
Copy one unit's checks and limits to every unit in its model family in one step, with a preview of what will be added.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Copy checklist from CT 1</span></div><div class="mk-list"><div class="mk-li"><span class="mk-chip on">CT 2 · North Clinic</span> 12 checks added</div><div class="mk-li"><span class="mk-chip on">CT 3 · Cedar Ridge</span> 9 added, 3 exist</div><div class="mk-li"><span class="mk-chip">CT 4 · Mill Hospital</span> different model</div></div><div class="mk-row"><span class="mk-btn pri">Copy to 2 units</span><span class="mk-btn ghost">Cancel</span></div></div>

## QC.06 Practice checklist library with versions [M, Med impact, Addition]
Keep the practice's own named checklists per modality (not only the ACR starter) and apply a version to a unit. Shows which units run an old version.

## QC.07 Repeat measurement linked to first value [M, High impact, Change]
When a value fails, the technologist records the repeat as linked to it. A passing repeat is flagged as a recovered failure, not a second fail.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Water CT number</span></div><div class="mk-row"><div class="mk-card mk-grow">1st: 7.2 HU <span class="mk-pill bad">Fail</span></div><div class="mk-card mk-grow mk-hl">Repeat: 1.1 HU <span class="mk-pill ok">Pass</span></div></div><div class="mk-input">Reason: phantom repositioned</div><span class="mk-btn pri">Record repeat</span></div>

## QC.08 Unit closed days [M, High impact, Addition]
Mark days a unit is down, on service or on holiday so its daily checks are not counted missed. Keeps the on-time rate honest.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">MR 1 · Closed days</span><span class="mk-btn">Add range</span></div><div class="mk-list"><div class="mk-li">2026-12-24 to 2026-12-26 <span class="mk-pill info">Holiday</span></div><div class="mk-li">2026-12-02 to 2026-12-04 <span class="mk-pill warn">Service call</span></div></div><span class="mk-small mk-muted">Closed days show as grey cells in the day grid.</span></div>

## QC.09 Show limit changes on the trend [S, Low impact, QoL]
Draw each past limit as a step line on the trend with its change date, so a reader sees which limits applied to which values.

## QC.10 Import QC history from a spreadsheet [M, Med impact, Addition]
Load a client's old QC log (date, check, value) from CSV so the trend starts with years of history instead of zero.

## QC.11 Review by exception [S, High impact, QoL]
Awaiting review hides passing values by default and shows failures and notes first, with Mark all passing reviewed. Cuts the daily review to seconds.

## QC.12 Weekly QC digest to the site [M, Med impact, Addition]
Create a one-page PDF per site each week: done, missed and out-of-range checks plus open items, ready to send to the chief technologist.

## QC.13 Check procedure cards [L, High impact, Addition]
Attach steps and a reference photo to each check (phantom position, window, ROI) so a new technologist records it the same way.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">How: Water CT number</span></div><div class="mk-row"><div class="mk-ph mk-canvas" style="height:70px"></div><div class="mk-col mk-grow"><div class="mk-li">1. Centre phantom at isocentre</div><div class="mk-li">2. Axial 120 kV, 5 mm</div><div class="mk-li">3. ROI 200 mm2 at centre</div></div></div><div class="mk-input">Value</div></div>

## QC.14 Hold flag for out-of-range units [L, High impact, Addition]
Let a physicist set a QC hold on a unit after a serious fail. The hold shows on the Client Dashboard and Daily QC until cleared with a note.

## QC.15 QC against annual test results [L, Med impact, Addition]
On a test result that has a QC twin (water CT number, uniformity), show the unit's QC trend beside it for the same period.

## QC.16 Quick fill from last value [S, Low impact, QoL]
A key on each Today row copies yesterday's value for stable checks (for example a visual check) with one press, then Enter records it.

## QC.17 Fleet heatmap of all checks [XL, High impact, Rework]
One screen: units across, checks down, each cell a z-score colour. Spots a systematic problem across a site or model at a glance.

## QC.18 Scan the unit label to open its QC [L, High impact, Rework]
A technologist scans the unit's QR label at the console and lands on that unit's Today checks with large keypad entry, no navigation.

## QC.19 Link a QC failure to a service call [M, Med impact, Addition]
From a failed QC value, open a service call with the check and value prefilled, and close the QC follow-up when the call closes.

