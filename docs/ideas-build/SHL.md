# Shell, sidebar and sign-in (SHL): 12 picked ideas

Page summary: The header, breadcrumb, global search, sidebar, site switcher, bell, sync pill, sign-in, idle lock, shortcuts and first-run tour.
Tabs: 

## SHL.01 Quick capture from anywhere [M, High impact, Addition]
A global shortcut opens a small box to log a note, task, follow-up or message against the current site or unit, without leaving the page. Capture first, tidy later.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-card mk-hl"><div class="mk-input">Quick capture: MR 1 coil 4 noisy, retest</div><div class="mk-row"><span class="mk-chip on">Task</span><span class="mk-chip">Note</span><span class="mk-chip">Follow-up</span><span class="mk-chip">Message</span></div><div class="mk-small mk-muted">Linked to Cedar Ridge · MR 1</div><button class="mk-btn pri">Save</button></div></div>

## SHL.02 Who is here: presence on sites [L, High impact, Addition]
Show colleagues online and what site or unit they have open, and warn Dana is editing this unit before you edit it. Prevents sync conflicts in a multi-user practice.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">CT 2 · Revolution EVO</span><span class="mk-pill warn mk-hl">Dana is editing</span></div><div class="mk-row"><span class="mk-dot ok"></span><span class="mk-small">Sam, Dana online</span></div><div class="mk-card mk-small mk-muted">Edit anyway · Ask Dana</div></div>

## SHL.05 Back and forward through pages [M, High impact, Addition]
Alt+Left and Alt+Right (plus header arrows) step through pages and sites you visited, keeping filters and scroll. Fast return after chasing a failed result.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><button class="mk-btn mk-hl">&lt;</button><button class="mk-btn ghost">&gt;</button><span class="mk-title">Follow-ups</span><span class="mk-small mk-muted">from Cedar Ridge / CT 2</span></div></div>

## SHL.06 Copy a link to this unit [M, Med impact, Addition]
Breadcrumb button copies a link to the current site, unit or test; pasting it in Messages or an email opens the same place for a colleague. No more describing where it is.

## SHL.07 Unread counts on sidebar items [S, Med impact, Addition]
Show small counts beside Messages, Follow-ups and Boards (tasks awaiting approval) in the sidebar, as the bell does for notices.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-side"><div class="mk-list"><div class="mk-li">Dashboard</div><div class="mk-li">Boards <span class="mk-pill warn mk-hl">3</span></div><div class="mk-li">Messages <span class="mk-pill info mk-hl">5</span></div><div class="mk-li">Follow-ups <span class="mk-pill bad">2</span></div></div></div></div>

## SHL.08 Search operators and scopes [S, Med impact, Addition]
Type s: for sites, u: for units, t: for tests, or in:north to limit search to a site. Cuts clutter in a database with thousands of records.

## SHL.09 Search results show status [S, Med impact, Change]
Unit results show their status pill and next due date, test results their outcome, so you judge a hit without opening it.

## SHL.12 Recent actions and undo history [M, Med impact, Addition]
A flyout lists your last 20 changes (edited unit, moved card, sent message) with Undo where possible. Toasts vanish in seconds; this stays.

## SHL.13 Time tracker in the header [M, High impact, Addition]
Start or stop a timer on a site or visit from the header, with the running time shown and saved for billing. Fits consulting billed by the hour.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">North Clinic · Visit</span><span class="mk-pill ok mk-hl">01:42:10</span><button class="mk-btn">Stop</button></div></div>

## SHL.15 Resume where I left off [M, Med impact, Addition]
On sign-in, offer to restore last session pages, filters and open drafts, besides the fixed Start page. Helps after the idle lock sign-out or a reboot.

## SHL.16 Offline readiness indicator [L, High impact, Addition]
Beside the sync pill show whether tomorrow's sites are fully cached, with Prepare for offline. Before a site with no signal, confirm you have everything.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-pill ok">Synced 08:12</span><button class="mk-btn mk-hl">Prepare for offline</button></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> North Clinic ready</div><div class="mk-li"><span class="mk-dot warn"></span> Cedar Ridge: floor maps missing</div></div></div>

## SHL.20 Ask Olympus in search [XL, High impact, Addition]
Type a plain question such as CT units overdue at North Clinic and get the list as a result, built from existing filters. Faster than opening Equipment Manager and filtering.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-input">which CT units are overdue at North Clinic?</div><div class="mk-card mk-hl"><div class="mk-small mk-muted">2 units</div><div class="mk-list"><div class="mk-li"><span class="mk-pill bad">Overdue</span> CT 1 · Aquilion</div><div class="mk-li"><span class="mk-pill bad">Overdue</span> CT 2 · Revolution EVO</div></div></div></div>

