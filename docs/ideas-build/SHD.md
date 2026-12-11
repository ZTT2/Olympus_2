# Shielding (SHD): 18 picked ideas

Page summary: NCRP 147 shielding designs with floorplan editor, and verifications of installed barriers.
Tabs: Designs, Verifications, Rooms, Floorplan, Details, Setup, Measurements, Inspection, Void Test, Results

## SHD.01 Duplicate a design [M, High impact, Addition]
Copy a design to another room or unit, with its floorplan, barriers and workload, then edit. Twin CT rooms take minutes, not hours.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Duplicate design</span></div><div class="mk-list"><div class="mk-li">From: CT 1 · Room 104 · Rev 2</div><div class="mk-li mk-hl">To: CT 2 · Room 106</div></div><div class="mk-row"><span class="mk-chip on">Floorplan</span><span class="mk-chip on">Workload</span><span class="mk-chip">Areas</span></div><span class="mk-btn pri">Create copy</span></div>

## SHD.02 Revision history with compare [M, High impact, Addition]
List every saved revision of a design and show a side-by-side diff: which barriers changed thickness, material or required lead. Aids approval.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Rev 2 vs Rev 3</span></div><div class="mk-list"><div class="mk-li">North wall · 1.5 mm Pb to 2.0 mm Pb <span class="mk-pill warn">Changed</span></div><div class="mk-li">Door · 1.0 mm Pb <span class="mk-pill info">Same</span></div><div class="mk-li">Workload · 120 to 160 pt/wk <span class="mk-pill warn">Changed</span></div></div></div>

## SHD.03 Wall assembly library [M, Med impact, Addition]
Save named wall builds (two layers of gypsum plus lead sheet) once and apply them to barriers. Keeps material choices consistent across designs.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Assemblies</span></div><div class="mk-list"><div class="mk-li">Std CT wall · 2 mm Pb + 2x gypsum</div><div class="mk-li">Door 1.5 mm Pb, steel frame</div><div class="mk-li mk-hl">Concrete 200 mm</div></div><span class="mk-btn pri">Apply to barrier</span></div>

## SHD.04 Workload from real dose monitoring [M, High impact, Addition]
For a CT design, fill procedures per week and DLP per procedure from the site's imported dose monitoring studies, with the date range shown.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">CT workload</span><span class="mk-chip on">From Dose Monitoring</span></div><div class="mk-row"><div class="mk-input mk-grow">Body 96 per wk</div><div class="mk-input mk-grow">DLP 640 mGy.cm</div></div><span class="mk-small mk-muted">Based on 412 studies, 2026-06 to 2026-11.</span></div>

## SHD.05 Design assumptions versus actual use [L, High impact, Addition]
Warn when a site's real workload exceeds what an approved design assumed, so shielding is re-checked when patient volume grows.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-tile warn"><span class="mk-title">Room 104 · Rev 2</span><div class="mk-small">Designed 80 pt/wk. Last 6 months 126 pt/wk (+58 %).</div></div><div class="mk-row"><span class="mk-btn pri">Start re-review</span><span class="mk-btn ghost">Dismiss</span></div></div>

## SHD.06 Approval readiness checklist [S, Med impact, Addition]
Before a design moves to In Review or Approved, check areas have T and P, every barrier has a source and the scale is set. List gaps.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Ready to approve?</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> All areas have T and P</div><div class="mk-li"><span class="mk-dot ok"></span> Scale set</div><div class="mk-li"><span class="mk-dot bad"></span> East wall: no source selected</div></div></div>

## SHD.07 Suggest occupancy from room type [S, Med impact, QoL]
Suggest an occupancy factor when the room name matches a typical NCRP 147 type (control room, corridor, waiting room), editable.

## SHD.08 Round up to stock lead sheets [S, Med impact, Addition]
Show the nearest commercial lead sheet that meets each required thickness, with weight per area, for the contractor and client quote.

## SHD.10 Re-verify failed barriers only [M, High impact, Addition]
Start a new verification that copies the passing barriers and reopens only the failed ones after remediation, linked to the earlier survey.

## SHD.11 Shortfall in the follow-up text [S, High impact, Change]
A failed barrier follow-up states the shortfall and a suggested remedy (for example add 0.5 mm Pb) so the client can quote the repair.

## SHD.12 Scan lane for void tests [M, Med impact, Addition]
Generate a row of numbered scan positions along a wall and enter readings quickly, with a strip that colours positions above threshold.

## SHD.13 Paste readings from a meter log [M, Med impact, Addition]
Paste or import a meter's logged CSV and match rows to measurement points by order, instead of typing each reading.

## SHD.14 Plain-language summary page [S, Med impact, Addition]
Add a first page to the shielding report that says in plain words whether the room passes, what failed and what to do. Clients read that.

## SHD.15 State filing pack [L, High impact, Addition]
Make the forms a state regulator asks for (room sketch, workload, barrier table) from the design in one export, per state template.

## SHD.16 Stale design after a unit swap [M, High impact, Addition]
When a unit is replaced by another model, mark the room's design Needs review and list barriers whose assumptions the new unit changes.

## SHD.17 Pull rooms and uses from Floor maps [L, High impact, Addition]
Start a design from the Floor maps room outline and prefill adjacent areas, their use and the rooms above and below from the building stack.

## SHD.18 Dose heat map on the floorplan [XL, High impact, Rework]
Colour the floorplan by weekly dose beyond each barrier compared with its goal P. Shows weak spots and doors at a glance.

## SHD.19 3D room preview [XL, Low impact, Addition]
Extrude the floorplan to a simple 3D room with wall heights, floor and ceiling slabs and the beam direction. Helps explain the design to clients.

