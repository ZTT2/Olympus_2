# Settings (SET): 16 picked ideas

Page summary: Appearance, text size, profile, password, start page, notifications, simulation and sync for your account and this computer.
Tabs: Profile and signature, Password, Start page, Notifications, Multi-user Sync, Appearance, Text size and window, Simulation on this computer, About Olympus

## SET.01 Region: date, time and week start [M, Med impact, Addition]
A Region section sets date format, 12 or 24 hour time, first day of the week and decimal separator. Today these follow Windows only, which is wrong on shared computers.

## SET.02 Quiet hours for the bell [S, Med impact, Addition]
Set hours (for example 18:00 to 07:00 and weekends) when notices wait silently and appear together at the start, besides the daily summary switches.

## SET.03 Per-kind notification channels [M, Med impact, Change]
For each notice kind choose bell, a toast, an OS notification or email, so QC out of limit can pop up while calibrations stay in the summary.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-list"><div class="mk-li">Kind<span class="mk-small mk-muted"> Bell · Toast · OS · Email</span></div><div class="mk-li">QC out of limit <span class="mk-chip on">Bell</span><span class="mk-chip on">Toast</span><span class="mk-chip on mk-hl">OS</span></div><div class="mk-li">Calibration <span class="mk-chip on">Bell</span><span class="mk-chip">Toast</span></div></div></div>

## SET.04 Signature draw pad and initials [M, Med impact, Addition]
Draw a signature with mouse or pen, keep several (full and initials), and preview how it stamps on a report. Replaces having to import a picture.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-card"><div class="mk-title">Signature</div><div class="mk-canvas" style="height:60px"></div><div class="mk-row"><button class="mk-btn">Clear</button><button class="mk-btn ghost">Use picture</button><span class="mk-chip on">Full</span><span class="mk-chip">Initials</span></div><div class="mk-small mk-muted mk-hl">Preview on report: Dana Reyes, MSc, DABR</div></div></div>

## SET.05 My sign-ins and devices [M, Med impact, Addition]
A Security section lists your recent sign-ins and computers, with Sign out other devices. Lets physicists spot someone using their account.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> This computer · LAB-PC · now</div><div class="mk-li"><span class="mk-dot info"></span> FIELD-LAPTOP · Tue 08:12</div><div class="mk-li"><span class="mk-dot warn"></span> Unknown PC · 3 Nov</div></div><button class="mk-btn">Sign out other devices</button></div>

## SET.06 PIN unlock for idle lock [M, Med impact, Addition]
Choose a short PIN or system sign-in to unlock after the idle lock, instead of typing the full password in a shared reading room.

## SET.07 Accessibility section [M, Med impact, Addition]
Reduce motion, thicker focus ring, icons beside status colours and larger click targets, in one place. Beyond text size and Reduce transparency.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-list"><div class="mk-li">Reduce motion <span class="mk-chip on">On</span></div><div class="mk-li">Focus ring <span class="mk-chip">Normal</span><span class="mk-chip on">Thick</span></div><div class="mk-li">Icons on status pills <span class="mk-chip on mk-hl">On</span></div></div></div>

## SET.09 Work defaults section [L, High impact, Addition]
Defaults per account: default author on reports, usual start time, travel mode and mileage rate, favourite test equipment. Pre-fills new visits and reports.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-card"><div class="mk-title">Work defaults</div><div class="mk-row"><span class="mk-small">Mileage rate</span><div class="mk-input">0.67 / mile</div></div><div class="mk-row"><span class="mk-small">Usual start</span><div class="mk-input">08:30</div></div><div class="mk-row"><span class="mk-small">Default kit</span><div class="mk-input mk-hl">Kit A: CT, MG</div></div></div></div>

## SET.10 Export and import my settings [S, Med impact, Addition]
Save appearance, start page, notifications and sidebar order to a file and load it on another computer. Settings tagged This computer do not follow you.

## SET.11 Reset one section to default [S, Low impact, QoL]
A Reset button in each section heading returns only that section to defaults, with Undo. Today only text size and window has reset.

## SET.14 Rebind keyboard shortcuts [L, Low impact, Addition]
Let users change keys for main actions and see conflicts, with Reset to default. The sheet is read only today.

## SET.15 Choose sidebar pages and order [M, Med impact, Addition]
A section to hide pages you never use, reorder them and set the sidebar to start collapsed. Trainee and physician roles differ a lot.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-list"><div class="mk-li">[x] Dashboard<span class="mk-small mk-muted"> up down</span></div><div class="mk-li">[x] Boards</div><div class="mk-li mk-hl">[ ] Dosimetry (hidden)</div><div class="mk-li">[x] Follow-ups</div></div><span class="mk-chip">Start collapsed</span></div>

## SET.16 Computer health check [L, Med impact, Addition]
A panel checks the data folder is writable, free disk space, GPU state, last backup and sync age, with a Fix hint each. Answers why is it slow before a call.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> Data folder writable</div><div class="mk-li"><span class="mk-dot warn"></span> Disk: 3.1 GB free</div><div class="mk-li"><span class="mk-dot ok"></span> GPU working</div><div class="mk-li mk-hl"><span class="mk-dot bad"></span> No backup for 9 days</div></div></div>

## SET.17 Roaming preferences choice [M, Low impact, Change]
Let people choose to make Appearance and text size follow their account to every computer through sync, instead of staying per computer.

## SET.18 Field mode profile [XL, High impact, Addition]
One switch for laptop in the plant room: larger touch targets, compact header, battery saver (Flat style), and prefetch of tomorrow's sites. Back to normal in the office.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-card"><div class="mk-title">Field mode</div><div class="mk-row"><span class="mk-chip on">Large targets</span><span class="mk-chip on">Flat style</span><span class="mk-chip on">Prefetch tomorrow</span></div><div class="mk-small mk-muted">3 sites ready offline</div><button class="mk-btn pri">Turn on</button></div></div>

## SET.20 Settings change history [S, Low impact, QoL]
A list of your recent setting changes with time, each with Undo beyond the few seconds of the notice. Helps when a colour or scale change was accidental.

