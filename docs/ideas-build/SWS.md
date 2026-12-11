# Site Workspace (SWS): 16 picked ideas

Page summary: One place for everything about a site or unit: overview cards, visits, tests, follow-ups, dosimetry, shielding, floor maps, documents and contacts.
Tabs: Site: Overview, Units, Visits, Tests, Follow-ups, Shielding, Dosimetry, Documents, Contacts, Floor Maps, Unit: Overview, Tests, QC, Follow-ups, Performance, Comparisons, Images, Service Log, Components, Documents, Tasks, Protocols, Reference Model

## SWS.01 Pre-visit briefing sheet [M, High impact, Addition]
On Start Visit, one printable page: due units, last findings per unit, open follow-ups, contacts, door codes, equipment to pack. Saves digging through five tabs before driving to site.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Briefing: North Clinic</span><span class='mk-btn pri'>Print / PDF</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>Due units</b><div class='mk-list'><div class='mk-li'>CT 2 · Revolution EVO <span class='mk-pill bad'>Overdue</span></div><div class='mk-li'>Mammo 1 · Selenia <span class='mk-pill warn'>12 days</span></div></div></div><div class='mk-card mk-grow mk-hl'><b>Last time</b><div class='mk-small mk-muted'>CT 2: CTDI 8% high, retest</div><div class='mk-small mk-muted'>Open: 2 follow-ups</div></div></div><div class='mk-card'><b>Pack</b> <span class='mk-chip on'>Ion chamber</span><span class='mk-chip on'>CT phantom</span><span class='mk-chip'>kVp meter</span></div></div>

## SWS.02 Site access and rules card [S, Med impact, Addition]
Structured fields on a site: parking, badge or escort needs, PPE, MRI zone rules, best contact hours. Shown on the Overview and in the visit start screen.

## SWS.03 Pin notes to a unit [S, Med impact, QoL]
Sticky notes on a unit that show as a banner everywhere (Overview, test start, visit list), for example 'Table drifts, use second phantom'. Today notes hide in the unit editor.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>CT 2 · Revolution EVO</span><span class='mk-btn'>Start Test</span></div><div class='mk-tile warn mk-hl'><b>Pinned:</b> Use the 16 cm head phantom, the body phantom is cracked. <span class='mk-muted mk-small'>Pat · 3 Oct</span></div><div class='mk-tabs'><span class='mk-tab on'>Overview</span><span class='mk-tab'>Tests</span><span class='mk-tab'>QC</span></div></div>

## SWS.04 Copy unit details to clipboard [S, Low impact, QoL]
A one-click 'Copy summary' on a unit header: make, model, serial, room, last test, next due as plain text for emails and service tickets.

## SWS.06 Compare two visits side by side [M, Med impact, Addition]
On the Visits tab, pick two visit days and see each unit's results next to each other with changes highlighted. Quick check of what moved since last year.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Visits: compare</span><span class='mk-chip on'>12 Mar 2026</span><span class='mk-chip on'>05 Mar 2025</span></div><div class='mk-list'><div class='mk-li'><span class='mk-grow'>CT 2 · kVp accuracy</span><span>2.1 %</span><span class='mk-pill ok'>1.8 %</span></div><div class='mk-li mk-hl'><span class='mk-grow'>CT 2 · CTDIvol</span><span>9.4 %</span><span class='mk-pill warn'>4.0 %</span></div><div class='mk-li'><span class='mk-grow'>Mammo 1 · AGD</span><span>1.2 mGy</span><span>1.2 mGy</span></div></div></div>

## SWS.07 Per-site test interval and rules [M, Med impact, Change]
Let a site override test intervals and the required test types (for example state requires annual plus acceptance on new units), shown as the reason behind a due date.

## SWS.08 Due-date forecast on site Overview [M, High impact, Addition]
A 12-month strip showing when each unit falls due, so you can see a crunch month and group units into one visit. Click a month to plan it.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Next 12 months</span></div><div class='mk-row'><div class='mk-col mk-grow'><div class='mk-barc' style='width:20%'></div><span class='mk-small mk-muted'>Jan 1</span></div><div class='mk-col mk-grow'><div class='mk-barc' style='width:80%'></div><span class='mk-small mk-muted'>Feb 4</span></div><div class='mk-col mk-grow mk-hl'><div class='mk-barc' style='width:40%'></div><span class='mk-small mk-muted'>Mar 2</span></div><div class='mk-col mk-grow'><div class='mk-barc' style='width:10%'></div><span class='mk-small mk-muted'>Apr 0</span></div></div><div class='mk-small mk-muted'>Feb is heavy: move 2 units to Mar?</div></div>

## SWS.09 Unit lifecycle timeline strip [M, Med impact, Addition]
A thin strip on the unit Overview: installed, acceptance test, software upgrades, tube replacements, moves, last test. Makes age and history visible at a glance, with service call markers.

## SWS.10 Trend sparkline per unit row [M, Med impact, Addition]
On the site Units tab, add a small sparkline of the unit's pass rate or key result (CTDI error) over past tests, so drift shows before it fails.

## SWS.12 Draft client letter from visit [M, High impact, Addition]
After Visit Summary, one button builds a cover email or letter from the visit's results and standard findings, ready to edit, with the reports attached. Replaces retyping the same summary.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Visit Summary</span><span class='mk-btn pri mk-hl'>Draft Letter</span></div><div class='mk-card'><div class='mk-small mk-muted'>To: R. Alvarez, North Clinic</div><div class='mk-small'>Dear Ms. Alvarez, we tested 3 units on 12 March. CT 2 failed CTDIvol accuracy (9.4 %)...</div><div class='mk-row'><span class='mk-chip on'>CT 2 report</span><span class='mk-chip on'>Mammo 1 report</span><span class='mk-btn'>Edit</span><span class='mk-btn pri'>Email</span></div></div></div>

## SWS.13 Bulk document expiry reminders [M, Med impact, Addition]
Site documents get an expiry date (registration, accreditation certificates). Overview shows soon-to-expire ones, and the dashboard calendar gets a reminder.

## SWS.14 Contact roles and notify rules [M, Med impact, Change]
Tag contacts as Radiation Safety Officer, Chief Tech or Billing, and choose who receives which report or follow-up notice. Removes guessing who to email.

## SWS.16 Multi-day visit planner [L, High impact, Addition]
Plan a visit across several days: assign units to days and rooms, with room availability windows from the site, and test equipment bookings per day.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class='mk'><div class='mk-bar'><span class='mk-title'>Plan visit</span><span class='mk-btn pri'>Create</span></div><div class='mk-row'><div class='mk-card mk-grow'><b>Mon 15</b><div class='mk-li'>CT 2 <span class='mk-muted mk-small'>07:00 to 10:00</span></div><div class='mk-li'>CT 1 <span class='mk-muted mk-small'>10:30</span></div></div><div class='mk-card mk-grow mk-hl'><b>Tue 16</b><div class='mk-li'>Mammo 1 <span class='mk-muted mk-small'>after hours</span></div></div><div class='mk-card mk-grow'><b>Unassigned</b><div class='mk-li'>MR 1</div></div></div></div>

## SWS.17 Site portfolio map with route planning [L, Med impact, Addition]
A map of all sites with due-unit counts; pick several and get a suggested driving order and mileage, feeding the travel fields in Visit Summary.

## SWS.18 Site-level annual compliance packet [L, High impact, Addition]
One button builds a year packet: every signed report, shielding status, dose reports, certificates, follow-up closures, as one indexed PDF or zip for accreditation audits.

## SWS.20 Offline visit pack [XL, High impact, Rework]
Before travel, one click caches a site's units, last readings, floor maps and documents on the laptop with a clear offline badge, and syncs back on return. Basements have no signal.

