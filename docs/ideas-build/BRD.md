# Boards (BRD): 19 picked ideas

Page summary: Task boards, planning lane, My tasks, unit pipeline and archive for planning site visits and retests.
Tabs: Board, My tasks, Unit pipeline, Archive

## BRD.01 Subtasks checklist on a task [M, High impact, Addition]
Add a checklist to a task sheet (for example pack kit, confirm access, upload report) with progress on the card, as visit cards show units tested.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-side"><div class="mk-title">Visit: Main Clinic</div><div class="mk-list mk-hl"><div class="mk-li">[x] Confirm room access</div><div class="mk-li">[x] Pack MR phantom</div><div class="mk-li">[ ] Charge electrometer</div><div class="mk-li">[ ] Print floor map</div></div><span class="mk-pill info">2 of 4</span></div></div>

## BRD.02 Recurring tasks [M, High impact, Addition]
Make a task repeat (monthly QC audit, annual survey, calibration send-out) and create the next card when one is approved. Removes retyping predictable work.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-side"><div class="mk-title">New task</div><div class="mk-input">Send ion chamber for calibration</div><div class="mk-row"><span class="mk-chip on">Repeats</span><span class="mk-chip on">Every 12 months</span><span class="mk-chip">After approval</span></div><div class="mk-small mk-muted mk-hl">Next card: Nov 2027, assigned to Dana</div></div></div>

## BRD.03 Task templates by visit type [M, High impact, Addition]
Start a task from a template such as Annual CT survey or MR ACR check, prefilling kind, checklist, notes and a kit list. Keeps visits consistent between physicists.

## BRD.04 Visit packing list from units [M, High impact, Addition]
Derive the kit needed from the units to test (ion chamber, kVp meter, MR phantom) and check each item is in calibration on the visit date.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Kit for Fri 20 Nov</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> CT dose phantom, 32 cm</div><div class="mk-li"><span class="mk-dot ok"></span> Ion chamber IC-02, cal to Mar 2027</div><div class="mk-li mk-hl"><span class="mk-dot bad"></span> Multimeter MM-01 cal expired</div><div class="mk-li"><span class="mk-dot warn"></span> MR ACR phantom, not checked out</div></div></div>

## BRD.05 Hours and load in planning lane [M, High impact, Addition]
Give tasks an estimate in hours and show each day's total per person against a capacity, flagging overbooked days before you drop a card.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-row"><div class="mk-card mk-grow">Mon<div class="mk-barc" style="width:50%"></div><span class="mk-small">4 h</span></div><div class="mk-card mk-grow mk-hl">Tue<div class="mk-barc" style="width:100%"></div><span class="mk-pill bad">11 h</span></div><div class="mk-card mk-grow">Wed<div class="mk-barc" style="width:20%"></div><span class="mk-small">2 h</span></div></div></div>

## BRD.06 Route order for a day's visits [M, Med impact, Addition]
When a day holds two or more visits, order them by drive time and show the legs between sites on the day chip. Cuts mileage.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Thu 19 Nov · Dana</span><span class="mk-small mk-muted">86 km</span></div><div class="mk-list"><div class="mk-li">08:30 North Clinic</div><div class="mk-li mk-muted">18 min</div><div class="mk-li">11:00 Cedar Ridge</div><div class="mk-li mk-muted">35 min</div><div class="mk-li">14:30 East Imaging</div></div><button class="mk-btn">Reorder by route</button></div>

## BRD.07 Blocked flag with reason [S, Med impact, Addition]
Mark a card Blocked with a short reason (waiting on service, no room access). Shows a chip on the card and filters, so stuck work is visible.

## BRD.08 Card aging indicator [S, Med impact, Addition]
Show how many days a card has sat in its column and tint it after a limit set per column, so stalled reviews stand out.

## BRD.09 Duplicate task and copy to next week [S, Low impact, QoL]
Ctrl+D copies a task with its links and checklist, and a menu item copies it forward a week. Handy for repeat visits at the same site.

## BRD.10 Labels on cards [S, Med impact, Addition]
Add coloured labels such as Mammo, Client request, Parts, Urgent that filter beside Assignee and show on the card. Separate from modality colour coding.

## BRD.11 Multi-select cards for bulk actions [S, Med impact, QoL]
Shift-click cards to move, assign, date or label many at once, for example moving a whole week's tasks to Done after a trip.

## BRD.12 Comments and mentions on tasks [M, High impact, Addition]
A comment thread in the task sheet with mentions that notify the person, and a link to the matching Messages conversation. Keeps context off email.

## BRD.13 Waiting-on links between cards [M, Med impact, Addition]
Link a Retest card as waiting on a service or Fixed step, so it stays unscheduled and moves into Needs planning when the dependency completes.

## BRD.14 Timeline view by physician [L, High impact, Addition]
A fifth tab drawing a multi-week timeline with one lane per physicist, tasks as bars you stretch or drag, and leave or blackout days shaded.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-tabs"><span class="mk-tab">Board</span><span class="mk-tab on">Timeline</span></div><div class="mk-col"><div class="mk-row"><span class="mk-small" style="width:50px">Dana</span><div class="mk-barc" style="width:30%"></div><div class="mk-barc" style="width:20%"></div></div><div class="mk-row"><span class="mk-small" style="width:50px">Sam</span><div class="mk-ph" style="height:12px;width:20%"></div><div class="mk-barc" style="width:45%"></div></div></div></div>

## BRD.15 Board automation rules [L, High impact, Addition]
Define rules such as when a visit moves to Done create a Report task in Review, or when a follow-up resolves, close its retest card. Cuts manual bookkeeping.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Rules · Practice</span><button class="mk-btn pri">Add rule</button></div><div class="mk-card"><b>When</b> Visit moves to Done<br><b>Then</b> create Report task in Review, assign to same person</div><div class="mk-card mk-hl"><b>When</b> follow-up resolved<br><b>Then</b> complete its Retest card</div></div>

## BRD.16 Board flow metrics tab [L, Med impact, Addition]
Show cycle time, throughput per week and cards per column over time, with the longest-open cards. Tells the practice if reports pile up in Review.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-row"><div class="mk-tile info"><div class="mk-small">Cycle time</div><div class="mk-title">6.2 d</div></div><div class="mk-tile ok"><div class="mk-small">Done / week</div><div class="mk-title">9</div></div><div class="mk-tile warn"><div class="mk-small">In Review</div><div class="mk-title">7</div></div></div></div>

## BRD.17 Share planned visits with clients [L, High impact, Addition]
Publish a Visit card as a Planned visit on the client's Client Dashboard, letting them confirm or ask to move it, which also updates the Messages request.

## BRD.18 Visit-to-report pipeline per visit [XL, High impact, Rework]
Each visit becomes a lane of deliverables: test, draft report, peer review, signing, sent to client, with owners and dates. Replaces tracking the report in your head.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">North Clinic · 12 Nov visit</span></div><div class="mk-row"><div class="mk-card mk-grow">Tested<br><span class="mk-pill ok">3/3</span></div><div class="mk-card mk-grow">Draft<br><span class="mk-pill ok">Done</span></div><div class="mk-card mk-grow mk-hl">Peer review<br><span class="mk-pill warn">Dana, 2 d</span></div><div class="mk-card mk-grow">Signed</div><div class="mk-card mk-grow">Sent</div></div></div>

## BRD.19 Two-way calendar sync [XL, Med impact, Addition]
Sync Boards dates with Outlook or Google calendars both ways, so a moved invite moves the task. Today only an .ics export exists.

