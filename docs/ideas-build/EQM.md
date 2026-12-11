# Equipment Manager (EQM): 17 picked ideas

Page summary: The register of every unit at every site: filter, sort, group by site, bulk change, import and export; units open in the Site Workspace.
Tabs: List, By site

## EQM.01 Column chooser and saved columns [S, Med impact, QoL]
Let each user show or hide columns and add new ones: department, installed date, software version, reference model, test interval. Saved with the view.

## EQM.02 Days overdue sort and heat colour [S, Med impact, QoL]
Sort by exact days overdue or due, with a subtle shading on Next due that deepens as it gets later. Today Status is a word pill only.

## EQM.03 Select all matching filter [S, Med impact, QoL]
A 'Select all N matching' link after Ctrl+A, so bulk Set Test Interval or Set Primary Physicist can act on a whole filtered result, not just the visible page.

## EQM.04 Bulk undo for batch changes [S, Med impact, QoL]
After a bulk change, an Undo toast reverts every unit changed, with the audit trail recording the reversal. Bulk edits on 80 units are scary today.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Equipment Manager</span></div><div class='mk-list'><div class='mk-li'>CT 2 <span class='mk-pill ok'>Current</span></div></div><div class='mk-tile ok mk-hl'><div class='mk-row'><span class='mk-grow'>Test interval set on 38 units</span><span class='mk-btn'>Undo</span></div></div></div>

## EQM.06 Duplicate serial and data quality check [M, Med impact, Addition]
A Check Data button lists likely errors: missing serial, units without reference model, rooms spelled two ways, units never tested yet installed over a year, with one-click fixes.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Data check: 14 issues</span></div><div class='mk-list'><div class='mk-li'><span class='mk-dot warn'></span><span class='mk-grow'>9 units have no reference model</span><span class='mk-btn'>Fix</span></div><div class='mk-li'><span class='mk-dot warn'></span><span class='mk-grow'>Room 'CT-1' and 'CT 1' differ</span><span class='mk-btn mk-hl'>Merge</span></div><div class='mk-li'><span class='mk-dot info'></span><span class='mk-grow'>3 units without primary physicist</span><span class='mk-btn'>Set</span></div></div></div>

## EQM.07 Workload forecast by month and physicist [M, High impact, Addition]
A chart above the list of units due per month split by physicist, with hours estimated from past tests. Balances load before a month fills up.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Due by month</span><span class='mk-chip on'>By physicist</span></div><div class='mk-col'><div class='mk-row'><span class='mk-small mk-muted'>Pat</span><div class='mk-barc' style='width:70%'></div></div><div class='mk-row'><span class='mk-small mk-muted'>Sam</span><div class='mk-barc mk-hl' style='width:20%'></div></div><div class='mk-small mk-muted'>Mar: Pat 38 h, Sam 9 h. Reassign?</div></div></div>

## EQM.08 Fleet filter by software version [M, Med impact, Addition]
Add Software version, Installed year and Age filters and chips. Answers 'which MR units run VE11C' or 'which CTs are over 12 years old' in seconds.

## EQM.09 Group by modality or manufacturer [S, Med impact, Addition]
Add group-by options beyond By site: modality, manufacturer, physicist. A heading per group with its overdue count, for fleet reviews and vendor discussions.

## EQM.10 Import update with preview [M, High impact, Change]
Import Sites and Units today adds; allow updating existing units by serial, with a diff preview (changed room, new physicist) before it applies. Keeps register synced with a client spreadsheet.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Import preview</span><span class='mk-btn pri'>Apply 12</span></div><div class='mk-list'><div class='mk-li'><span class='mk-pill ok'>New</span><span class='mk-grow'>MR 3 · Skyra</span></div><div class='mk-li mk-hl'><span class='mk-pill warn'>Changed</span><span class='mk-grow'>CT 2: Room 4 to Room 6</span></div><div class='mk-li'><span class='mk-pill'>Same</span><span class='mk-grow'>31 units</span></div></div></div>

## EQM.11 Unit replacement and move wizard [M, Med impact, Addition]
A wizard for swapping a scanner: retires the old unit, creates the new one, copies room, contacts, physicist and interval, and links both histories. Replacement exists only as an event now.

## EQM.12 Export unit list as client inventory [M, Med impact, Addition]
A branded per-site equipment inventory PDF or sheet (units, serials, last tested, next due) to send clients for their own accreditation records.

## EQM.13 Warranty and service contract fields [M, Med impact, Addition]
Track vendor, contract end and warranty date per unit; filter units whose contract expires soon. Useful when follow-ups need a service call and you need to know who pays.

## EQM.14 Inline editing in the list [M, Med impact, Change]
Double-click Room, Primary physicist or Test interval cells to edit in the register without opening the panel. Faster clean-up for a long list.

## EQM.15 Register health strip with drill-down [M, Med impact, Addition]
A strip at the top: overdue, due in 30 days, never tested, out of service, open follow-ups, each a mini-trend over six months. Click one to apply that filter.

## EQM.16 Compare any two or more units [L, Med impact, Addition]
Select several units, press Compare, and see their key results and trends side by side in one table or chart, across sites. Beyond the make and model Comparisons tab.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Compare 3 units</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>CT 2</b><div class='mk-barc' style='width:40%'></div></div><div class='mk-card mk-grow mk-hl'><b>CT 4</b><div class='mk-barc' style='width:85%'></div></div><div class='mk-card mk-grow'><b>CT 7</b><div class='mk-barc' style='width:30%'></div></div></div><div class='mk-small mk-muted'>CTDIvol error, latest test</div></div>

## EQM.17 Map and floor view of the fleet [L, Med impact, Addition]
A third view next to List and By site: a map of sites, or a site's floor map with unit markers coloured by status, using the existing Floor Maps drawings.

## EQM.18 Fleet analytics workspace [XL, High impact, Rework]
A dashboard-style page of fleet insight: failure rate by make and model, mean time between failures, tests per physicist, compliance rate by site. Turns the register into evidence for the practice.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Fleet insights</span><span class='mk-chip on'>Failure rate</span><span class='mk-chip'>On time</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>By make</b><div class='mk-barc' style='width:60%'></div><div class='mk-barc' style='width:35%'></div><div class='mk-barc mk-hl' style='width:15%'></div></div><div class='mk-card mk-grow'><b>On-time rate</b><span class='mk-title'>91 %</span><span class='mk-small mk-muted'>+4 vs last year</span></div></div></div>

