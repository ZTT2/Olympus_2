# Olympus sync pilot: plan, one-week checklist and rollout guide

Stage 6 of the multi-user sync work (OLY-19 §16.5; `multi-user-sync-plan.md` §5). One test server, two physicist
laptops and one client installation for one week, with **no real patient data**. The server side is in `README.md`
(this folder); the app side is in `docs/user-guide/multi-user-sync.md`. This page says what to do, in what order, and
what evidence to keep.

## What the pilot proves

| Question | Evidence at the end of the week |
|---|---|
| Two physicists who edit the same sites end with the same records | the record lists of both laptops and the server agree (*Day 7*) |
| A day offline at a client site syncs in cleanly that evening | the offline laptop's sync after reconnecting: no stuck changes, conflicts only where both edited the same record |
| A client account sees only its own sites | the client installation lists only its assigned sites, on every page it can open |
| Conflicts are rare and understandable | the server's `Conflicts` table, exported; each one explained |
| Nothing fails silently | zero `[ERROR]` lines in each laptop's log for the week; `docker compose logs sync` has no `fail` |
| The protections work | an idle laptop locks after 15 min; the access log records every request; a backup restores (*Restore drill*) |

## Before the pilot (yours to do)

These need you, your accounts or your money; nothing in the repository can do them.

1. **The server:** a VM, a DNS name and a backup bucket, as `README.md` *Before you start* says. For the pilot a BAA is
   still needed if anything real could reach it; with the pilot copy below (no dose reports, no artifact series) the
   data is equipment and QA records.
2. **The HIPAA checklist** (`hipaa-review-checklist.md`): rows that the pilot itself does not test can wait for the
   rollout, but rows 1–6 (BAA, region, encryption, TLS, ports, no internet for the service) must be ticked first.
3. **The bucket rules:** versioning on; the 6-year lifecycle rule on `olympus-sync/access-log/` (`README.md` *Backups*).
4. **Three computers:** two laptops for the physicists and one computer (or a second Windows account) for the client
   installation. Each runs the same Olympus version, 2.24.9 or later.
5. **Accounts:** one administrator (you), two physicist accounts and one client account with one or two assigned sites.
   Make them in Administration › Accounts on the founding computer *before* the founding upload, so they travel with it.

## The pilot copy (no real patient data)

The pilot runs on a copy of the practice database in **its own data folder**, never on the live one.

1. On the computer that holds the real records, open Administration › Backups and use **Export Database Copy…** to save a
   copy. Keep the recovery key at hand (Administration › Backups › *Show Recovery Key…*): the copy is encrypted.
2. On the founding computer for the pilot (not the live computer), sign in to Windows as a separate account, or move
X
   (Administration › Backups › *Restore From File…*), entering the recovery key when Olympus asks.
3. Remove what must not reach a test server:
   - **Dose reports:** their patient fields never leave a computer (D-1), but for the pilot delete them anyway on the
     Dosimetry page of this copy only.
   - **Demonstration data:** Olympus refuses to sync while it is present (Administration › Data › *Remove
     Demonstration Data*).
   - **Artifact image series** stay on this computer by design (they never sync until a BAA is signed).
4. Check Administration › Data: the database path is the pilot folder, not the live one.

## Setting up (day 0, about two hours)

1. **Server:** `README.md` *First deployment*, then `bash deploy/check-tls.sh <domain>` from your own computer until it
   ends with `TLS CHECK PASSED`.
2. **Founding upload** on the pilot computer (`docs/user-guide/multi-user-sync.md` *Set up a new sync service*): Set
   Up Server with the setup secret, then **Upload This Computer's Records**. Then empty `SYNC_SETUP_SECRET` in `.env`
   and run `docker compose up -d sync`.
3. **Laptop 1 and laptop 2:** start Olympus on each with an empty data folder, sign in as the default administrator,
   choose a new password, then Administration › Multi-user Sync › **Connect** and **Join**
   (*Connect another computer*). Each physicist then signs in with their own sync password and connects their own
   account in Settings.
4. **Client installation:** as step 3, then the client signs in and connects in Settings.
5. **Idle lock:** on every pilot computer, check Administration › Data › Idle Lock says *After 15 minutes*.
6. **Note the start:** the date, each computer's name and Olympus version, and the server's `docker compose ps`.

## The week, day by day

Each day ends with **Sync Now** on every computer, a look at the sidebar's sync status, and two minutes on the
server's logs (`README.md` *Every week: a look*). Write down anything odd with the time and computer.

| Day | What to do | Look for |
|---|---|---|
| 1 | Normal work on both laptops: edit sites, units, tests, follow-ups. The client browses its sites. | Edits from one laptop appear on the other within a sync; the status shows *Synced*. |
| 2 | Both physicists edit **the same** unit and the same test session on purpose, a few minutes apart. Each saves, then syncs. | One *Lost* conflict on the laptop that saved first; the Sync Conflicts card explains it; **Use This Version** puts the other version back on both. |
| 3 | **Offline day:** laptop 2 works a whole day with no network (airplane mode), at a client site if possible: new tests, a signed session, photos. Laptop 1 keeps working online. In the evening laptop 2 reconnects and syncs. | Laptop 2 shows *Offline* all day and keeps working; the evening sync sends everything; files and photos arrive on laptop 1; no change stays stuck. |
| 4 | Deletes and signatures: delete a follow-up on one laptop, sign and amend a session on the other. Add a report with a PDF and open an image series on the second laptop. | A signed record is never overwritten; a deleted record goes from both; the PDF and series download when opened. |
| 5 | The client account: check every page it opens shows only its assigned sites. Revoke the client's device on the Devices list, then let it sign in again. | Nothing of another site anywhere; the revoked device stops at once and works again after signing in. |
| 6 | Leave one laptop idle for 20 minutes during a Sim Med scenario, then again without one. Restart the server (`docker compose restart sync`) while a laptop syncs. | It locks only without the scenario; nothing is lost behind the lock; the sync after the restart completes. |
| 7 | **Evidence day:** stop editing, then sync every computer twice. Collect the evidence below. | Every computer shows *Synced* with nothing waiting. |

## Evidence to keep (day 7)

Put these in one folder with the date; they are the pilot's result.

1. **Server tables:** the service image has no `sqlite3`, so copy a nightly row-store copy off the VM and read it on
   your own computer: on the VM, `cd ~/olympus/deploy && docker compose cp sync:/data/backups/. ./pilot-evidence/`,
   then fetch that folder and open the newest `rows-*.db` with any SQLite tool. Export `Conflicts`, `AccessLog` (or
   the `access-log/` exports, if a month has gone by) and the count of `Rows` by `TableName`. The copy is made at the
   nightly backup: take it the morning after day 7's last sync.
2. **Record counts per computer:** on each laptop, Administration › Data lists the number of records in the main
   tables. Compare the two laptops with each other and with the server's `Rows` counts.
3. **Logs:** each laptop's `Logs` folder (Administration › Data › *Open Log Folder*) for the week. Search for
   `[ERROR]`: there must be none.
4. **Conflicts lists:** a screenshot of each laptop's conflicts list, and a line on each conflict saying why it happened.
5. **Notes:** the day-by-day notes above.

## Pass or fail

The pilot passes when every line of *What the pilot proves* has its evidence and nothing contradicts it. Anything
else is a finding: write it in `docs/backlog.md` with the evidence, and fix it before the rollout.

## Rollout guide (after a pilot that passed)

1. **Fix the findings**, release the version that fixes them, and run the *Restore drill* once more.
2. **Finish the HIPAA checklist** with the reviewer, every row, and sign it.
3. **A fresh service for the practice:** a new data volume (`docker compose down`, remove `olympus-sync_sync-data`,
   `docker compose up -d`), or a new VM. Never reuse the pilot's records: the computers check the service's identity
   and a pilot computer must join the new service again.
4. **Founding upload from the live database**, on the live computer, out of hours (*Set up a new sync service*).
   Then empty the setup secret.
5. **Every other computer joins**, one at a time: before joining, make sure its own unsynced work is on the live
   computer (joining replaces its database; the old one is kept as a backup).
6. **Each person connects their account** in Settings, and an administrator checks the Devices list.
7. **First week:** look at the server logs daily, then weekly (`README.md`). The restore drill goes in the calendar
   every three months.
