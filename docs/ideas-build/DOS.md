# Dosimetry (DOS): 16 picked ideas

Page summary: Patient dose reports per site with worksheets, notification levels and CT dose monitoring.
Tabs: List, Levels, Timeline, Dose Monitoring

## DOS.01 Fetal dose letter [M, High impact, Addition]
From a Fetal dose report, make a plain letter for the patient or referring physician with the dose, the risk thresholds and the physicist's wording.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Fetal dose letter</span><span class="mk-chip on">Physician</span><span class="mk-chip">Patient</span></div><div class="mk-card mk-small">Estimated fetal dose 4.1 mGy, well below the 50 mGy level where harm to the fetus is expected.</div><div class="mk-row"><span class="mk-btn pri">Save PDF</span><span class="mk-btn">Copy text</span></div></div>

## DOS.02 Earlier reports for the same patient [M, High impact, Addition]
In the editor, list the same MRN's earlier dose reports with a running total of skin or effective dose. Matters for repeat fluoroscopy.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">MRN ••••8831</span></div><div class="mk-list"><div class="mk-li">2026-09-02 · Fluoro · 1.1 Gy</div><div class="mk-li">2026-11-18 · Fluoro · 1.6 Gy</div><div class="mk-li mk-hl">This report · 1.4 Gy</div></div><div class="mk-tile warn"><span class="mk-small">Total 4.1 Gy in 3 months</span></div></div>

## DOS.03 Peak skin dose map [XL, High impact, Addition]
For interventional fluoro, draw the beam entry positions on a body outline and show the skin dose map and the peak value from the angles.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Skin dose map</span><span class="mk-pill bad">Peak 2.3 Gy</span></div><div class="mk-row"><div class="mk-canvas mk-grow" style="height:90px"></div><div class="mk-col"><span class="mk-small">PA 0 deg 0.9 Gy</span><span class="mk-small">LAO 30 deg 1.4 Gy</span></div></div></div>

## DOS.04 Protocol trend over time [M, High impact, Addition]
In Dose Monitoring, chart a protocol's monthly median CTDIvol and DLP with DRL lines, so a creeping dose after a software update is seen.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Chest CT · median DLP</span></div><div class="mk-canvas" style="height:70px"></div><div class="mk-small mk-muted">Jul 380 · Aug 395 · Sep 420 · Oct 470. DRL 440.</div></div>

## DOS.05 Dose monitoring for X-ray and fluoro [L, High impact, Addition]
Import RDSRs for radiography and fluoroscopy too (KAP, Ka,r), with trigger levels such as 5 Gy, not only CT studies.

## DOS.06 Make a report from a flagged study [M, Med impact, Addition]
On a Dose Monitoring study above a level, choose Create dose report to start a worksheet with unit, date and values filled in.

## DOS.07 Exam presets for the worksheet [S, Med impact, QoL]
Save presets (adult head CT, chest radiograph) that fill region, phantom, scan length and typical technique. Fewer fields to type per report.

## DOS.08 Structured notification tracking [M, High impact, Change]
Record who was told (referring physician, patient), when and how, for each above-level report. A chip lists reports still not notified.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Notification</span><span class="mk-pill warn">Pending</span></div><div class="mk-list"><div class="mk-li">Referring physician · not yet</div><div class="mk-li">Patient · letter sent 2026-12-04</div></div><span class="mk-btn pri">Record notification</span></div>

## DOS.09 Export List for dose reports [S, Med impact, QoL]
Save the reports shown, with filters and sort, as a CSV (date, exam, site, level quantity, level, notified). Matches the Follow-ups export.

## DOS.10 Yearly dose summary for the committee [M, Med impact, Addition]
One PDF per site and year: counts per exam type, median level quantity, reports above level and notifications done.

## DOS.11 Notification levels per site [S, Med impact, Change]
Let a site override the practice's levels per exam type or body region, with the override shown on the pill tooltip.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Levels · Cedar Ridge</span></div><div class="mk-list"><div class="mk-li">Fluoroscopy skin dose · 1 Gy <span class="mk-pill info">Practice</span></div><div class="mk-li">CT DLP · 1500 mGy.cm <span class="mk-pill warn">Site override</span></div></div></div>

## DOS.12 Tube output from the last signed test [M, High impact, Addition]
In the radiography worksheet, offer the unit's last measured output (mGy/mAs at kVp) from its signed test, with its date, instead of typing.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Tube output</span></div><div class="mk-row"><div class="mk-input mk-grow">0.062 mGy/mAs at 80 kVp</div><span class="mk-chip on">From test 2026-06-12</span></div><span class="mk-small mk-muted">Use value · Type my own</span></div>

## DOS.13 Side-by-side compare of two reports [S, Low impact, QoL]
Select two reports (repeat exam, before and after optimisation) and compare inputs and results in one panel with differences marked.

## DOS.14 DRL lines for radiography [M, Med impact, Addition]
Add typical-value lines for common radiographs (entrance dose by projection) to the Levels view next to the practice's notification levels.

## DOS.15 Paediatric size bands for DRLs [L, High impact, Addition]
Compare paediatric CT studies with reference levels by age or weight band, using SSDE, instead of adult head, chest and abdomen only.

## DOS.17 Use QC and test corrections in monitoring [L, Med impact, Addition]
Apply a unit's measured CTDIvol display error from its annual test as a correction flag on monitored studies, shown beside raw values.

