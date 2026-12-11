# Dashboard (DSH): 13 picked ideas

Page summary: Starting page for physicists and administrators: how up to date the units are, where to look first, the calendar, charts and this week.
Tabs: 

## DSH.01 Next visit card with travel and kit [M, High impact, Addition]
A card at the top shows your next site visit: time, units to test, site contact, drive time and Start Survey. Saves hunting through This week before leaving the office.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Next visit</span><span class="mk-pill info">Tomorrow 09:00</span></div><div class="mk-card mk-hl"><div class="mk-title">North Clinic</div><div class="mk-small mk-muted">3 units: CT 2 · Revolution EVO, MR 1, MG 1 · 42 min drive</div><div class="mk-row"><span class="mk-chip on">Floor map</span><span class="mk-chip">Contact: R. Diaz</span><span class="mk-chip">Kit ready</span></div><div class="mk-row"><button class="mk-btn pri">Start Survey</button><button class="mk-btn ghost">Open in Site Workspace</button></div></div></div>

## DSH.02 Pre-visit readiness check [M, High impact, Addition]
Before each planned visit, flag missing pieces: instrument calibration expiring before the date, no suite pinned, no floor map, unsigned previous report. Fix problems days ahead, not on site.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Readiness: Fri 20 Nov, Cedar Ridge</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> Suites pinned for 4 units</div><div class="mk-li"><span class="mk-dot warn"></span> Electrometer calibration expires 19 Nov</div><div class="mk-li mk-hl"><span class="mk-dot bad"></span> No floor map for MR 1 room</div><div class="mk-li"><span class="mk-dot ok"></span> Last report signed</div></div></div>

## DSH.03 What changed since your last visit [L, High impact, Addition]
A feed at the page top listing new failed results, client messages, calibrations that expired and tasks reassigned since you last opened the Dashboard. Replaces re-scanning every tile.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Since Tue 16:10</span><button class="mk-btn ghost">Mark all seen</button></div><div class="mk-list"><div class="mk-li"><span class="mk-pill bad">New</span> CT 2 · kVp accuracy failed (North Clinic)</div><div class="mk-li"><span class="mk-pill info">Msg</span> Cedar Ridge asked to book retest</div><div class="mk-li"><span class="mk-pill warn">Cal</span> Ion chamber IC-04 expired</div><div class="mk-li"><span class="mk-pill ok">Done</span> Dana approved 2 tasks</div></div></div>

## DSH.04 Capacity-aware 12-week horizon [M, High impact, Change]
Overlay available physicist days on the horizon bars so weeks where units due exceed what the team can test show as overloaded. Helps decide to hire a locum or move visits early.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">12-week horizon</span><span class="mk-small mk-muted">units due vs capacity</span></div><div class="mk-col"><div class="mk-row"><span class="mk-small">Wk 47</span><div class="mk-barc" style="width:40%"></div></div><div class="mk-row"><span class="mk-small">Wk 48</span><div class="mk-barc" style="width:55%"></div></div><div class="mk-row mk-hl"><span class="mk-small">Wk 49</span><div class="mk-barc" style="width:95%"></div><span class="mk-pill bad">Over by 6</span></div><div class="mk-row"><span class="mk-small">Wk 50</span><div class="mk-barc" style="width:30%"></div></div></div></div>

## DSH.05 Report turnaround tile [M, High impact, Addition]
A fifth tile: median days from visit to signed report, against a practice target, with the slowest open reports listed. Late reports hurt clients and cash flow.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-row"><div class="mk-tile bad"><div class="mk-small mk-muted">Overdue units</div><div class="mk-title">12</div></div><div class="mk-tile warn"><div class="mk-small mk-muted">Report turnaround</div><div class="mk-title">9 d</div></div><div class="mk-tile ok"><div class="mk-small mk-muted">Target</div><div class="mk-title">7 d</div></div></div><div class="mk-list"><div class="mk-li">Cedar Ridge · MR 1 · 14 d since visit</div><div class="mk-li">North Clinic · MG 1 · 11 d</div></div></div>

## DSH.06 Next best actions queue [XL, High impact, Rework]
One ranked list of what to do now, mixing overdue units, unacknowledged client requests, expired calibrations and awaiting-approval tasks, each with its reason and a one-click action.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Do next</span></div><div class="mk-list"><div class="mk-li mk-hl"><span class="mk-dot bad"></span> <b>Acknowledge request</b> Cedar Ridge, waiting 3 days <button class="mk-btn pri">Open</button></div><div class="mk-li"><span class="mk-dot bad"></span> Replace expired IC-04 before Friday visit</div><div class="mk-li"><span class="mk-dot warn"></span> Approve 2 finished tasks</div><div class="mk-li"><span class="mk-dot info"></span> Plan week 49 (6 units unplanned)</div></div></div>

## DSH.08 Set your own up-to-date target [S, Low impact, Addition]
Mark a target (for example 95 percent) on the headline bar and show the gap in units. Gives the practice a goal, not only a number.

## DSH.12 Draft age and stale warning [S, Med impact, Change]
Your open drafts show days since last edit and the site, with a Stale pill after 14 days. Stops half-written reports slipping past the client deadline.

## DSH.13 Unbilled visits tile [M, Med impact, Addition]
Count completed visits not yet in a Billing Export, with the total hours and mileage waiting. Catches unbilled work before month end.

## DSH.14 Regulatory clock card [L, High impact, Addition]
Show hard regulatory deadlines per unit: mammography annual survey, state registration renewals, accreditation dates, counting down in days. These differ from the practice's own test intervals.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Regulatory clock</span></div><div class="mk-list"><div class="mk-li"><span class="mk-pill bad">9 d</span> MG 1 · annual survey (North Clinic)</div><div class="mk-li"><span class="mk-pill warn">41 d</span> CT 2 · accreditation renewal</div><div class="mk-li"><span class="mk-pill ok">212 d</span> Fluoro 1 · state registration</div></div></div>

## DSH.15 My day mode [M, Med impact, Addition]
A Today toggle replaces the headline with your route, tasks and visits for today in time order, plus anything overdue that is yours. A field start-of-day screen.

## DSH.16 Waiting on client or service tile [M, Med impact, Addition]
Count follow-ups where the ball is with the site (service not booked, fix not confirmed), split by days waiting. Separates what you can do from what you chase.

## DSH.20 Year-over-year chart overlay [M, Low impact, Addition]
In the full-width chart view, overlay the same period last year as a ghost line so seasonality in tests and failures is visible.

