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

1. **The server:** a VM, a DNS name and a backup bucket, as `README.md` *Before you start* says; the practice's AWS server is in `aws.md` (Azure alternative: `azure.md`). For the pilot a BAA is
   still needed if anything real could reach it; with the pilot copy below (no dose reports, no artifact series) the
   data is equipment and QA records.
2. **The HIPAA checklist** (`hipaa-review-checklist.md`): rows that the pilot itself does not test can wait for the
   rollout, but rows 1–6 (BAA, region, encryption, TLS, ports, no internet for the service) must be ticked first.
3. **The bucket rules:** versioning on; the 6-year lifecycle rule on `olympus-sync/access-log/` (`README.md` *Backups*).
4. **Three computers:** two laptops for the physicists and one computer (or a second Windows account) for the client
   installation. Each runs the same Olympus version, at least the service's minimum (`SYNC_MINIMUM_APP_VERSION`, 2.76.0).
5. **Accounts:** one administrator (you), two physicist accounts and one client account with one or two assigned sites.
   Make them in Administration › Accounts on the founding computer *before* the founding upload, so they travel with it.

## The pilot copy (no real patient data)

The pilot runs on a copy of the practice database in **its own data folder**, never on the live one.

1. On the computer that holds the real records, open Administration › Backups and click **Save Pilot Copy…**. It
   saves a copy without any dose report or artifact image series (their audit entries too, and the file rebuilt so
   nothing of them is left).
   The live database is not changed. Keep the recovery key at hand (Administration › Backups › *Show Recovery Key…*):
   the copy is encrypted.
2. On the founding computer for the pilot (not the live computer), sign in to Windows as a separate account, or move
   that account's Olympus data folder aside, so Olympus starts with an empty data folder. Restore the copy there
   (Administration › Backups › *Restore From File…*), entering the recovery key when Olympus asks.
3. Remove what else must not reach a test server:
   - **Demonstration data:** Olympus refuses to sync while it is present (Administration › Data › *Remove
     Demonstration Data*).
4. Check Administration › Data: the database path is the pilot folder, not the live one, and the Dosimetry page shows
   no reports.

## Setting up (day 0, about two hours)

1. **Server:** `README.md` *First deployment*, then `bash deploy/check-tls.sh <domain>` from your own computer until it
   ends with `TLS CHECK PASSED`.
2. **Founding upload** on the pilot computer (`docs/user-guide/multi-user-sync.md` *Set up a new sync service*): Set
   Up Server with the setup secret, then **Upload This Computer's Records**. Then empty `SYNC_SETUP_SECRET` in `.env`
   and run `docker compose up -d sync`.
3. **Laptop 1 and laptop 2:** install Olympus on each (a new data folder). On the sign-in screen leave **Sign in with a
   sync server** ticked (the address is filled in: `https://sync.olympusmedicalphysics.com`) and sign in with your own
   sync account: the computer joins the shared records and opens (D346). No local administrator is needed. The older
   way still works: the default administrator, then Administration › Multi-user Sync › **Connect** and **Join**.
4. **Client installation:** as step 3, with the client's own sync account.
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

1. **The service's evidence:** on the VM, the morning after day 7's last sync,
   ```bash
   cd ~/olympus/deploy
   docker compose exec sync dotnet Olympus.SyncService.dll evidence /data/evidence
   docker compose cp sync:/data/evidence ./pilot-evidence
   ```
   and fetch the `pilot-evidence` folder. It holds `sync-check-server.txt` (every record the service holds, with a
   fingerprint), `conflicts.csv`, `access-log.csv` and `rows-by-table.csv`. Nothing in the service changes. Once you
   have the folder, remove it from the VM: `docker compose exec sync rm -rf /data/evidence`.
2. **A sync check from each computer:** on each laptop and the client, Multi-user Sync › **Save Sync Check…**. Put the
   files beside the server's and compare, on your own computer:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File deploy/compare-sync-checks.ps1 sync-check-server.txt "Sync check Laptop 1 ….txt" "Sync check Laptop 2 ….txt"
   ```
   Both laptops must say *the same*. Every difference is listed in `sync-check-differences.csv`. The client's file
   lists only its own sites, so compare it with the server's for those only.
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
