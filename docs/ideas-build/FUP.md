# Follow-ups (FUP): 15 picked ideas

Page summary: Every open failure from tests, shielding and QC until fixed: severity, owner, site told, resolution.
Tabs: List, By site, Timeline

## FUP.01 Due date with severity defaults [M, High impact, Addition]
Each follow-up gets a target fix date, preset by severity (for example Critical 7 days) and set per site. Overdue ones get a pill and sort up.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Collimator misalignment</span><span class="mk-pill bad">Critical</span></div><div class="mk-row"><div class="mk-input mk-grow">Fix by 2026-12-18</div><span class="mk-pill warn">7 days left</span></div><div class="mk-small mk-muted">Default for Critical: 14 days from opening.</div><div class="mk-list"><div class="mk-li">Kv accuracy · Cedar Ridge <span class="mk-pill bad">Overdue 3 d</span></div></div></div>

## FUP.02 Draft the client notice [M, High impact, Addition]
Mark Site Told offers a prefilled email or PDF letter naming the unit, failed test, measured and limit values and a suggested action.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Tell the site</span></div><div class="mk-input">To: Dr. Kim, North Clinic</div><div class="mk-card mk-small">The CT 2 slice thickness test measured 7.1 mm against 5 mm plus or minus 1 mm. We advise a service visit.</div><div class="mk-row"><span class="mk-btn pri">Copy and mark told</span><span class="mk-btn">Save PDF</span></div></div>

## FUP.03 Waiting-on status with reason [S, Med impact, Addition]
Add a hold status: Waiting on service, parts, client or retest booking, with a reminder date. Stops waiting items from looking stale.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Status</span></div><div class="mk-row"><span class="mk-chip">Open</span><span class="mk-chip on">Waiting on parts</span><span class="mk-chip">Waiting on client</span></div><div class="mk-input">Remind me on 2026-12-20</div></div>

## FUP.04 Group follow-ups under one root cause [L, High impact, Rework]
Merge several failed tests from one fault (for example a weak tube) into one parent issue with a shared fix and resolution.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Issue: X-ray tube output drop</span><span class="mk-pill info">3 linked</span></div><div class="mk-list"><div class="mk-li">kVp accuracy <span class="mk-pill bad">Fail</span></div><div class="mk-li">Output linearity <span class="mk-pill bad">Fail</span></div><div class="mk-li">HVL <span class="mk-pill warn">Fail</span></div></div><span class="mk-btn pri">Resolve all 3…</span></div>

## FUP.05 Repeat-failure pill [S, Med impact, Addition]
Show a pill when the same test failed on the same unit in an earlier session, with the earlier date, so chronic faults stand out.

## FUP.07 Reuse past resolution wording [S, Med impact, QoL]
The Resolve box suggests earlier resolutions from the same test or modality as one-click snippets, so wording stays consistent.

## FUP.08 Clinical impact field [M, High impact, Addition]
Record whether the unit stays in use: No restriction, Use with restriction, or Remove from use. It shows in the list and on the unit.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Clinical impact</span></div><div class="mk-row"><span class="mk-chip">None</span><span class="mk-chip on">Restrict use</span><span class="mk-chip">Remove from use</span></div><div class="mk-input">No paediatric protocols until retest</div></div>

## FUP.09 Open-items PDF for a site [M, High impact, Addition]
Export the open follow-ups of a site as a branded PDF grouped by severity, with ages and status. Fits a client meeting better than a CSV.

## FUP.10 Review meeting mode [M, Med impact, Addition]
Step through open follow-ups one by one in a large view with Told, Assign and Resolve keys. Built for a call with the site.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Review · 3 of 11</span><span class="mk-btn ghost">Next</span></div><div class="mk-card"><span class="mk-title">Cedar Ridge · MR 1</span><div class="mk-small">SNR below limit, open 24 days</div></div><div class="mk-row"><span class="mk-btn">Mark told</span><span class="mk-btn">Assign</span><span class="mk-btn pri">Resolve</span></div></div>

## FUP.11 Board view by stage [L, Med impact, Rework]
Show follow-ups as lanes: Not told, Told, Awaiting service, Retest booked, Resolved. Drag a card to change stage and the matching date.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-row"><div class="mk-col mk-grow"><span class="mk-small">Not told</span><div class="mk-card">kVp · CT 2</div></div><div class="mk-col mk-grow"><span class="mk-small">Awaiting service</span><div class="mk-card">SNR · MR 1</div><div class="mk-card">HVL · XR 3</div></div><div class="mk-col mk-grow"><span class="mk-small">Retest booked</span><div class="mk-card mk-hl">Output · XR 1</div></div></div></div>

## FUP.12 Attach photos and files [M, Med impact, Addition]
Attach photos, service reports and emails to a follow-up, not only DICOM artifact records. Keeps the proof for the fix with the item.

## FUP.13 Prompt to resolve after a passing test [M, High impact, Addition]
When a later signed test passes the same test on that unit, ask whether to resolve the follow-up, even if it was not run as a linked retest.

## FUP.14 Failure frequency by test and model [L, Med impact, Addition]
A view showing which tests fail most per modality and make across all sites. Informs test suite tolerances and client advice.

## FUP.16 Unit context pane in the sheet [L, High impact, Rework]
The side sheet shows the unit's last QC trend, open service calls and earlier failures of the same test beside the follow-up.

## FUP.18 Bulk resolve with one note [S, Med impact, QoL]
Select several follow-ups fixed by the same retest and resolve them together with one shared resolution and Undo.

