# Handoff: sync pre-pilot hardening (`claude/sync-6-prep`)

**Written** 3 Dec 2026 by Claude (Cowork, sync lead) for another Claude account to build. **State of master:** `d69c0909`,
version 2.23.8: sync Stages 1–5 and the restore marker are merged. **Decisions:** the user answered every question below
on 3 Dec, so build without asking again. Only something this doc doesn't cover needs a question (AGENTS.md §1.2).

Read first: `AGENTS.md` (the rules, which win over this doc), `CONTEXT.md`, and the sections named below, by line range.
Background: `multi-user-sync-plan.md` §8 (last two entries), `architecture.md` §11 D211–D213 and §12, and
`deploy/hipaa-review-checklist.md` rows 13 and 19.

## The job: three items, one branch

Work in a new worktree branch `claude/sync-6-prep` off master. Raise the version patch once for the branch (to the next
number above master's at the time). Take decision numbers from the next free `D2xx` in `architecture.md` §11 **on
master when you merge**: Sim Rad agents add rows often. The last merge had to renumber three, so check again before
merging. Build the items in this order, each with its own tests and a green filtered run before the next.

### 1. Idle lock (HIPAA checklist row 19). User's choices: lock (not sign-out), 15 min, Sim Med exempt

**What:** after N minutes with no keyboard or pointer input in any Olympus window, the app **locks**.
- **Not lost:** nothing is signed out. The open page, unsaved edits, running simulations and sync (`AppSync` keeps its
  timer and account) all carry on.
- **Lock screen:** covers the main window and every pop-out window, except the ones the next point exempts. It shows
  who is signed in, a password box with **Unlock**, and **Sign out instead** for a different person.
- **Sign out instead:** runs the normal sign-out path (`MainViewModel.Logout`, which asks about unsaved pages and running
  simulations). The lock lifts only after that path finishes or is cancelled; when it is cancelled, the screen stays locked.
- **Unlock:** checks the locking user's own password the way sign-in does, through `UserAuthentication`. Five wrong
  attempts sign the user out, like sign-in's throttle; check what sign-in does and match it. An administrator gets no
  bypass, only *Sign out instead*.

**Setting:**
- **Where:** Administration, in the security or general settings card (find the right card in `AdminView` and follow
  its pattern). Saved through `Data/AppSettings.cs` (`AppSettings.Get/Set`), under a key named per the glossary.
- **Values:** 5–60 minutes, or *Off*. **Default 15.**
- **Scope:** the setting is per installation and is not synced. Check `SyncSchema` that `AppSettings` keys stay local,
  or make this one local.

**Exemptions (user's choice):**
- While a **Sim Med scenario is running**, the idle timer doesn't count: the instructor console must never lock
  mid-run. Find the "scenario is live" state in `ViewModels/SimMedViewModel*.cs` (start with `.Runs.cs`; the run clock
  lives around there). That state isn't pinned down yet, so research it at pickup.
- The **Patient monitor window** (`Views/PatientMonitorWindow`) and the Sim Med panel windows the students see
  (`Views/SimMed/SimMedPanelWindow`, if they show only simulated data; check) **never** lock. They show no PHI.
- **Covered:** `MainWindow`, `DicomViewerWindow`, `ViewerSidePanelWindow`. Check whether there are any other `Window`
  subclasses.

**Idle detection:** one app-wide service, for example `Services/IdleLock.cs`; check `architecture.md` §13 for where it
goes. It hooks input on every open `TopLevel` (Avalonia: `AddHandler(InputElement.KeyDownEvent / PointerMovedEvent /
PointerPressedEvent, …, handledEventsToo: true)` when each window opens) and takes its clock from `TimeProvider`, so
tests can move time. Don't poll the OS idle time: it breaks on macOS and Linux (`CROSS_PLATFORM.md`).

**Names:** read the glossary first. *Lock* is already overloaded: locked records (sync, signed sessions), Approved or
locked designs, and the *Unlock Database* page (D148). Suggested concept name *Idle lock*, screen text "Olympus is
locked", button *Unlock*. Add a "lock" row to "Overloaded words" in the same change.

**Tests:**
- Headless (`Olympus_2.Tests`, Avalonia.Headless) with a fake `TimeProvider`:
  - locks after the set time
  - input resets the timer
  - *Off* never locks
  - unlocking needs the right password
  - *Sign out instead* signs out
  - a running Sim Med scenario holds the timer
  - the patient monitor window never shows the lock
  - after unlocking, the edit is still there and the open page is the same
- `PageOpeningTests` doesn't change unless you add a page.
- AGENTS §5 needs the UI check: screenshot the lock screen and the setting, then run `ui-review`, plus
  `accessibility-audit` because it is new UI. Focus goes to the password box, and Enter unlocks.

**Docs:**
- the user guide page for administrators' settings (`docs/user-guide/`)
- glossary rows
- a decision row
- HIPAA checklist row 19's evidence cell ("Administration › … idle lock, default 15 min")

### 2. Access-log retention (HIPAA checklist row 13). User's choice: 90 days on the server, 6 years in the bucket

**The catch:** the sync service has **no internet** (D212: an `internal` Docker network). It can't write to the bucket.
Only the `blobs-backup` rclone sidecar can, through `deploy/backup-blobs.sh`, and it already copies `/data/backups` and
`/data/blobs`.

**Design:**
1. **New hosted job** `AccessLogArchiveJob` in `Olympus.SyncService`, following `BackupJob.cs` (`BackgroundService`,
   `PeriodicTimer` on `TimeProvider`, never throws out of `ExecuteAsync`). Once a day, for each **whole calendar month**
   whose every row is older than `Sync:AccessLogServerDays` (default 90), it does steps 2–4.
2. **Export:** write that month's `AccessLog` rows to `/data/access-log/access-log-YYYY-MM.jsonl.gz`, through a temp
   file and a rename. It holds every column, `Refused` included.
3. **Check:** read the file back and compare the row count and the first and last `Id` with the table. Write
   `access-log-YYYY-MM.jsonl.gz.sha256` beside it.
4. **Prune:** delete that month's rows from `rows.db`, in one transaction, **only when** the sidecar has confirmed the
   copy, which means `/data/access-log/copied/access-log-YYYY-MM.jsonl.gz` exists (see step 5). Without that, it does
   nothing this time and tries again tomorrow.
5. **Sidecar:** in `backup-blobs.sh`, `rclone copy /data/access-log "$target/access-log" --immutable --checksum
   --exclude "copied/**"`. After a copy that succeeded, for each file now in the bucket (`rclone lsf`), write an empty
   `/data/access-log/copied/<name>`. That is the only signal the service trusts. Check `volume-init` and the sidecar's
   mount, which must be read-write for `/data/access-log/copied`.
6. **Bucket retention:** 6 years. This is a bucket lifecycle rule on the `access-log/` prefix, set in the provider's
   console, plus versioning, which is already on. Document it in `deploy/README.md` *Backups*. Also add a line for the
   practice: "keep 6 years, never delete earlier".
7. **Local files:** keep exported files on the VM for 400 days, then delete the local copy, never the bucket's.

**Config:** `Sync:AccessLogServerDays` (90) and `Sync:AccessLogArchive` (on). The rehearsal turns it on with a short
day count so the drill can exercise it. Optionally, extend `deploy/rehearsal/drill.sh` to check that an export lands in
the stand-in bucket.

**Tests** (`Olympus.SyncService.Tests`, fake `TimeProvider`, temp data folder):
- a month older than 90 days is exported, and its rows stay until the `copied/` stamp exists, then go
- a month that is only partly old is not touched
- a corrupt or short export is never pruned
- a second run is a no-op
- the job survives an exception
- export rows match the table byte for byte when read back

**Docs:** HIPAA rows 13 and 16, the runbook *Backups* table (a new row for the access-log exports), and a decision row.
Remove the §12 row "The access log … has no retention rule".

### 3. Pin the service identity (3b security review, Later)

**Why:** a computer moved to another address keeps syncing with whatever answers there. If that is a *different*
Olympus sync service, two practices' data mix.

**Service:**
- A permanent `serviceId`: 32 hex characters, made once in `SqliteDatabase.EnsureCreated` and stored **inside**
  `rows.db`. Add a column to `ServerState` through `EnsureColumn`, then backfill.
- Being inside `rows.db`, it survives a restore. That is right: a restored service is the same service. Don't confuse
  it with the restore marker (D213), which deliberately lives outside `rows.db`.
- `/sync/hello` returns it.

**Computers:**
- `SyncHello` gets `ServiceId`.
- `SyncState` key `ServiceId`, stored by the founding upload and by joining (`SyncJoining`). It is also stored on the
  first `hello` when absent, which is how installations already connected today pick it up (trust on first use).
- A later `hello` with a different id stops the run with code `wrong_service`, which the status indicator shows as
  *Sync problem*. The message: "This computer is connected to a different sync service than the one it joined.
  Disconnect and join again." Nothing is pushed or pulled.
- *Disconnect* (`MultiUserSyncViewModel`) clears the key.
- Changing the server address on its own does **not** clear it. That is the point: a new VM restored from backups has
  the same id and just works.

**Tests:**
- `Olympus.SyncService.Tests`: the id is stable across restarts and survives a restore. `SyncHarness.SnapshotService` /
  `RestoreService` exist for this.
- `Olympus.Sync.Tests`: a second harness service gives a different id, which leads to `wrong_service` with nothing
  sent; after *Disconnect* and a join it works again; an installation from before the pin stores it on its first run.

**Docs:** glossary (*Service identity (sync)*), a decision row, and a line in the runbook's *Disaster recovery*
("same service, same id").

## How to work here (things that cost the last session time)

- **Shells:**
  - **Cowork:** `device_bash` can read and edit files, but it **can't run git or dotnet** in a worktree (the worktree's
    `.git` points at a Windows path), and recursive `grep` over the whole repo times out. Grep named folders. Run build,
    test and git through **Desktop Commander `start_process`** (PowerShell) on the PC.
  - **Claude Code:** your own shell works as AGENTS §0a says.
- **Leftover processes:** before building, `Get-Process Olympus*` may show an `Olympus_2.Tests` from **another
  worktree**. That doesn't lock your build output; only an `Olympus_2` app process does.
- **Line endings:** files you write keep CRLF (`.sh` and the `deploy/` files keep LF). With Python, write bytes, or use
  `newline=''`, and keep the file's own ending.
- **Claims:** claim your files in `D:\Olympus\Olympus_2\.agent-claims.md` before editing and remove the line when you
  commit. Cowork can't delete files in the main checkout: to edit the claims file, rewrite it in place. Don't use a
  temp file plus `rm`; that left `.agent-claims.tmp` behind last time, which the user may still need to delete.
- **Check runs:** the final check is the Release `-warnaserror` build plus `tools/Run-Tests.ps1`, about 3–4 minutes and
  about 10,750 tests. The last green runs were 10,747 passed and 0 failed on `d69c0909`.
- **Reviews:** before the final check, run `sync-security-reviewer` (Claude Code agent) on items 2 and 3. From Cowork it
  isn't available, so say so in the report and review the hunks yourself.
- **Merging:** the user merges; earlier merges into master were done on request. The order that worked last time:
  1. renumber decision rows on the branch first
  2. `git pull --ff-only` master in the main checkout
  3. `git merge --no-ff --no-commit`
  4. resolve conflicts: `CONTEXT.md` keeps both sides' notes; `architecture.md` keeps both sides' rows; the version takes
     master's patch plus one in both `Olympus_2.csproj` and `Packaging/macOS/Info.plist`
  5. final check on the merged tree
  6. commit and push

## Done means

- All three items are built, with tests and docs, the final check green, committed and pushed on `claude/sync-6-prep`.
- `multi-user-sync-plan.md` §8 has a progress line.
- The HIPAA checklist rows 13 and 19 have their evidence filled in. The ☐ stays for the practice to tick.
- The Project doc `claude/sync-5-handoff.md` "Open before the pilot" list is updated, if you can reach the Project.
- Final report per AGENTS §3.

**Out of scope:** Stage 6 (needs the VM, DNS name and bucket under a BAA), the real-domain `check-tls.sh` run, and
silent re-sign-in after a restore (accepted for the pilot, architecture §12).

## Kick-off message for the other account

> Continue Olympus_2 multi-user sync pre-pilot hardening. Read `docs/sync-6-prep-handoff.md` on master (and AGENTS.md,
> CONTEXT.md). The user's decisions are recorded there; build the three items on a new worktree branch
> `claude/sync-6-prep` in the order given, final check green, commit and push, then report.
