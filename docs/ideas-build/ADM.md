# Administration (ADM): 17 picked ideas

Page summary: Administrator page for accounts, practice brand and intervals, backups and recovery, security and audit trail, sync and maintenance.
Tabs: Accounts, Practice, Backups and recovery, Security, Multi-user Sync, Maintenance

## ADM.01 Export the audit trail to CSV [S, High impact, Addition]
A button saves the filtered trail (user, record, field, old and new value, time) to CSV. Auditors and the privacy officer can read it outside Olympus.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Security · Audit Trail</span><span class="mk-btn mk-hl">Export CSV…</span></div><div class="mk-row"><span class="mk-chip on">Last 30 days</span><span class="mk-chip on">Record: User</span><span class="mk-chip">User</span></div><div class="mk-list"><div class="mk-li"><span class="mk-small mk-mono">04 Dec 09:12</span><span class="mk-grow">admin set Access Client to Physicist</span></div><div class="mk-li"><span class="mk-small mk-mono">04 Dec 09:10</span><span class="mk-grow">admin created user jlee</span></div></div><div class="mk-muted mk-small">2 rows will be saved</div></div>

## ADM.02 Same sites as another client [S, Med impact, QoL]
When adding a client, copy the site list from an existing account with one pick. Staff at one hospital group almost always see the same sites.

## ADM.03 Suspend an account [S, High impact, Addition]
A Suspended state blocks sign-in without deleting the person. Their name stays on audit entries and tests. Better for a departed technologist or a locum than Delete.

## ADM.04 Keep forever on a backup [S, Med impact, QoL]
A pin on a backup row stops automatic cleanup removing it (the year-end copy, the one before a big import). Also lets the administrator add a short label.

## ADM.05 Low-disk warning on backups [S, Med impact, Addition]
The Database backup tile warns when the Backups folder drive has under 10 GB free, or when the next backups will not fit. Prevents silently failing backups.

## ADM.06 Show last sign-in as a column [S, Low impact, QoL]
The Accounts table gets a Last signed in column with sorting, not only the 90-day warning pill. Easier access reviews at year end.

## ADM.07 Verify a backup without restoring [M, High impact, Addition]
A Verify button opens the backup read-only, runs the integrity check and counts the main tables. The row then says Verified today, 18,204 records. Trust before the day you need it.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Backups in the Backups folder</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span><span class="mk-grow">Automatic · 10 Dec 08:02 · 212 MB</span><span class="mk-pill ok">Verified</span></div><div class="mk-li mk-hl"><span class="mk-dot info"></span><span class="mk-grow">Manual · 1 Dec · 208 MB</span><span class="mk-btn">Verify</span></div><div class="mk-li"><span class="mk-dot"></span><span class="mk-grow">Before restore · 18 Nov</span><span class="mk-small mk-muted">Not checked</span></div></div></div>

## ADM.08 State interval presets [M, Med impact, Addition]
Choose a state or regulator (Colorado, Michigan, Tennessee) and Test Intervals fill with its rules per modality. Custom edits remain. Saves checking mammography and CT intervals by hand.

## ADM.09 Sign-in history per account [M, High impact, Addition]
A Security panel lists sign-ins and failed attempts: time, computer, result. Click an account to see its history. Helps answer a privacy officer's question quickly.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Sign-in history · jlee</span><span class="mk-chip on">30 days</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span><span class="mk-grow">9 Dec 08:14 · NORTH-PC2</span><span class="mk-pill ok">OK</span></div><div class="mk-li mk-hl"><span class="mk-dot bad"></span><span class="mk-grow">8 Dec 23:51 · unknown</span><span class="mk-pill bad">3 failed</span></div><div class="mk-li"><span class="mk-dot ok"></span><span class="mk-grow">8 Dec 07:58 · NORTH-PC2</span><span class="mk-pill ok">OK</span></div></div></div>

## ADM.10 Access end date [M, Med impact, Addition]
An account can have an Active until date. Trainees, locums and contract physicists lose access on their own and the Needs attention chip warns a week before.

## ADM.11 Invite a client wizard [M, Med impact, Rework]
Steps for a new client: pick sites, set the Daily QC flag, set a temporary password, then print a welcome sheet with sign-in steps and the physicist's contact. Replaces a manual email.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Add a client</span><span class="mk-small mk-muted">Step 2 of 4</span></div><div class="mk-row"><span class="mk-pill ok">1 Person</span><span class="mk-pill info mk-hl">2 Sites</span><span class="mk-pill">3 Access</span><span class="mk-pill">4 Welcome</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span> North Clinic</div><div class="mk-li"><span class="mk-dot ok"></span> Lakeshore Hospital</div></div><div class="mk-btn pri">Next</div></div>

## ADM.12 Import accounts from CSV [M, Med impact, Addition]
Upload a CSV of names, roles and sites to create 20 client technologists for a hospital system at once. A preview shows errors before anything is saved.

## ADM.13 Practice health panel [M, High impact, Addition]
The Maintenance tab shows one health card: database integrity, size growth, orphan files, last backup, free disk, sync lag and errors in the last 7 days. Each line has a fix button.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Maintenance · Health</span><span class="mk-btn">Check now</span></div><div class="mk-list"><div class="mk-li"><span class="mk-dot ok"></span><span class="mk-grow">Database integrity</span><span class="mk-pill ok">OK</span></div><div class="mk-li"><span class="mk-dot warn"></span><span class="mk-grow">Free disk (Backups)</span><span class="mk-pill warn">9 GB</span></div><div class="mk-li"><span class="mk-dot ok"></span><span class="mk-grow">Sync lag</span><span class="mk-pill ok">2 min</span></div><div class="mk-li"><span class="mk-dot bad"></span><span class="mk-grow">Errors in 7 days</span><span class="mk-pill bad">4</span></div></div></div>

## ADM.14 Recent errors viewer [M, Med impact, Addition]
Maintenance shows the last errors from the log in a list with Copy for support. Open Log Folder remains. No more hunting in daily text files.

## ADM.15 Weekly admin digest [M, Med impact, Addition]
A short summary (backup status, new accounts, sync conflicts, failed sign-ins, accounts not used for 90 days) shown on opening Administration on Monday, or mailed.

## ADM.16 Role and permission matrix [L, High impact, Rework]
Replace the four fixed access levels with editable capabilities: sign reports, delete tests, see billing, enter Daily QC, approve peer reviews. Presets stay as starting points.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Access · Permissions</span><span class="mk-chip on">Physicist</span><span class="mk-chip">Trainee</span><span class="mk-chip">Client</span></div><div class="mk-list"><div class="mk-li"><span class="mk-grow">Sign reports</span><span class="mk-pill ok">On</span></div><div class="mk-li"><span class="mk-grow">Delete tests</span><span class="mk-pill bad mk-hl">Off</span></div><div class="mk-li"><span class="mk-grow">See billing</span><span class="mk-pill ok">On</span></div><div class="mk-li"><span class="mk-grow">Approve peer reviews</span><span class="mk-pill ok">On</span></div></div></div>

## ADM.19 Recover one record from a backup [XL, High impact, Rework]
Open a backup read-only, browse it like the real data, and restore a single deleted unit, test or site without replacing the whole database. Today only a full restore exists.
Mock-up (HTML sketch of the idea, yellow dashed = new part):
<div class="mk"><div class="mk-bar"><span class="mk-title">Backup 1 Dec (read only)</span><span class="mk-pill info">Browsing</span></div><div class="mk-row"><div class="mk-card mk-grow"><div class="mk-small">North Clinic</div><div class="mk-list"><div class="mk-li">CT 2 · Revolution EVO</div><div class="mk-li mk-hl">XR 3 · DR room (deleted now)</div></div></div><div class="mk-side"><div class="mk-title">XR 3</div><div class="mk-small">14 tests, 2 follow-ups</div><div class="mk-btn pri">Restore this unit</div></div></div></div>

