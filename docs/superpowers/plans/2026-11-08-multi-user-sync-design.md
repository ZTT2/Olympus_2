# Multi-user sync — replacement design (Stage 0)

**Status:** draft 1 by Daedalus, 8 Nov 2026, for review by Baboogash (difficulty and risk) and
Mohammed (testability). Replaces the lost "multi-user plan". Builds on Atticus's implementation plan
(OLY-16 `plan`). No application code is written in Stage 0.

**Repo state this is based on:** `master` at `640dd9b` (33 tables) plus the 6 Stage A test-suite tables
in progress on OLY-17 (`AppSettings`, `Releases`, `ReleaseItems`, `UserReleasePins`, `TestSuites`,
`TestSuiteVersions`) = **39 tables**. Line numbers below are from that state.

**Words.** "Installation" is one copy of Olympus with its own database (never "client": that is the
client account). "Sync" alone is overloaded (pane synchronisation in the DICOM Viewer,
`FloorplanModel.SyncLinkedSources`, and "asset sync" is an avoided synonym for the asset backup), so
this document says **multi-user sync** for the feature. New terms are proposed in §19.

---

## 1. Goal and non-goals

**Goal.** Each physicist keeps working in their own installation with a local SQLite database, also
offline at client sites. When there is a connection, their changes go to the **master database** on a
**sync service**, and they receive everyone else's changes. Client accounts receive only their
assigned sites, as today.

**Non-goals (this design):** real-time collaboration or locking; a web front end; replacing SQLite or
the hand-written SQL (D2); merging two databases that were filled in separately before multi-user
sync (§14.3 gives the rule instead); syncing per-installation settings files (`backup-settings.json`,
`display-settings.json`, themes).

---

## 2. Repo facts that shape the design

Atticus's §2 holds. These facts are new or correct it:

| # | Fact | Where | Consequence |
|---|---|---|---|
| F1 | Amendments of signed records are **in-place updates** (`Version + 1`, same row), not new rows. The history lives only in `AuditLog`. | `TestManager.SaveSession` :152–234; `ShieldingVerificationManager.Save` :303 | "Signed records are append-only" is true only on the server if the server keeps every superseded version. It does (§8, `RowHistory`). |
| F2 | 11 child tables are **deleted and re-inserted on every parent save**, so their row IDs (and any per-row Uid) change each save: `TestResults`, `TestSessionInstruments`, `ShieldingBarriers`, the five verification child tables, `DoseReportUnits`, `ImageSeriesTests`, `ImageAnnotations` (per slice), and `ClientSites` (per account). | e.g. `TestManager.cs:213`, `ShieldingManager.cs:258`, `ClientAccess.cs:62` | Syncing these row by row would churn delete markers and merge two saves into a union. They sync as part of their parent: an **aggregate** (§4.2). |
| F3 | Local integer IDs are embedded outside link columns: `TestIssues.TestID` = `verification:{id}:{barrierKey}` / `verification:{id}:void:{voidKey}`; asset paths contain local IDs (`Reports/<unit>/`, `Images/<unit>/<series uid>/`, `Shielding/Verifications/<verification id>/`); audit text (`"Unit {UnitId}, …"`, the `Instruments` field lists instrument IDs); `AppSettings.DefaultReleaseID`. | `TestIssues.cs:128`, `TestManager.cs:247,261`, D27, D28 | ID translation must cover embedded IDs and paths, not just link columns (§7). |
| F4 | More orphan cases than §12 lists: deleting a **site** leaves its units, site contacts and dose reports; deleting a **user** leaves calendar tasks; deleting a unit leaves `QcChecks`, `QcRecords`, `TestIssues`, `DoseReportUnits`; deleting a session leaves `TestIssues`. | `EquipmentManager.DeleteSite` :76, `UserManager.DeleteUser` :240 | Stage 1 fixes all of them; an orphan would sync with a link to a Uid that never arrives. |
| F5 | `DeleteUnit` → `ShieldingVerificationManager.DeleteForUnit` / `DeleteForDesign` delete **signed** verifications (and their designs); signed test sessions go with their unit too. | `ShieldingVerificationManager.cs:635,642` | A delete on one installation can remove signed records everywhere. Server rule in §8.4. Ask the user whether deleting a unit with signed records stays allowed (§20 D-6). |
| F6 | Seeded rows are created independently on every new installation: the default `Admin` account, `TestIntervals` defaults, Stage A suites and releases (`SuiteSeeder`). | `DatabaseSchema`, `SuiteSeeder.cs` | Two installations seed the same thing with different Uids. Seeded rows get **deterministic Uids**, and a pulled row that matches a never-pushed local row by natural key is adopted (§4.5). |
| F7 | Natural keys are unique **in code only**: `Users.Username`, `Sites.SiteName`, `Units.SerialNumber`, reference model make + model per modality group. | `EquipmentManager.AddSite` :49, `AddUnit` :118, `EnsureUniqueUsername` | Two offline installations can create the "same" site or unit. The server detects it (§8.5). |
| F8 | `Units.SiteID` is declared `TEXT`; every other `SiteID` is `INTEGER`. | `DatabaseSchema.cs:37` | The link translator converts by value, not by declared type. |
| F9 | Derived columns are rewritten as side effects: `Units.LastTested` / `CurrentStatus` (`TestManager.UpdateUnitStatus` :359), `Sites.CurrentTestStatus`, `Users.LastLoggedIn` (every sign-in), `Units.Make`/`Model` when a reference model is renamed. | | Derived columns are not synced (no spurious conflicts); the receiving installation recomputes them (§5.3). |
| F10 | `CalendarTaskAttachments` keeps file content as a `BLOB` in the database; `CalendarTasks` has the only declared `REFERENCES` clauses (foreign keys are never switched on). | `CalendarTaskRepository.cs:25,43` | Attachments sync inside the row payload, with a size cap (§9.5). |
| F11 | The Client Report Viewer shows **dose reports** (with patient fields) for a client's sites. | `ClientReportViewerViewModel.cs:55` | The PHI decision (§12) also changes what client accounts see. |
| F12 | `ShieldingDesigns.FloorplanData` holds only floorplan-internal Guid ids (no database IDs), but holds **asset paths** (`UnderlayPath`, `items[].ImagePath`). `TestResults.InputData`, `DoseReports.InputsJson`, `ReferenceUnitModels.Data` hold no IDs. | inventory | Only paths inside `FloorplanData` need translation inside JSON. |
| F13 | `GlobalConfig` asset paths (`assetsRoot`, `assetPath_*`) are computed once from `appFolder`; tests only swap `dbLocation_test`. | `GlobalConfig.cs:20–42`, `TestEnvironment.cs:95` | Two installations in one test process need a helper that re-points the data folder (§16.4). |

---

## 3. Approach

The approach in the task holds: **offline-first**; local SQLite stays and all of today's code paths
stay; a new ASP.NET Core **sync service** holds the master database; push/pull by Uid with server
sequence numbers; signed records effectively append-only; last write wins per record for editable
records, with the superseded version kept; files by SHA-256; the server enforces access again.

Four refinements, each with its reason:

| # | Change | Reason |
|---|---|---|
| R1 | **Delete markers live in a sync table (`SyncDeleteMarkers`), written by triggers; local deletes stay hard deletes.** No `DeletedAt` column on the 39 tables. | Atticus's plan names "delete markers instead of hard deletes" the biggest single Stage 1 change: every delete method and every query must hide marked rows. With a marker table, no query and no manager delete changes; the managers' cascades keep working. |
| R2 | **`UpdatedAt` and the change list live in sync tables (`SyncOutbox`, `SyncRowState`), maintained by triggers**, not a new column on every table. | Managers write `ModifiedDate` inconsistently (11 tables have none). Triggers on all tables catch every write, including ones a manager forgets, with no change to manager SQL. |
| R3 | **Parent + replaced-on-save children sync as one aggregate** (one payload, one version, one conflict decision). | F2. Children with changing IDs can't be synced or conflicted row by row. |
| R4 | **The master database is a generic row store** (table name, Uid, JSON payload, sequence number, site), not a copy of the 39-table schema. | The server needs no migration when the app adds a column; old and new app versions can sync together (§6.6); the server stays small. |

Why not a shared central database: Atticus's §3 reasons stand (rewrite of all SQL, no offline use at
client sites, network calls on the UI thread).

---

## 4. Data model

### 4.1 `Uid` on every table

* Column **`Uid TEXT`**, 32 lowercase hex characters (the existing `Guid.NewGuid().ToString("N")`
  format of the image-series tables, `ImageSeries.cs:26`), with
  `CREATE UNIQUE INDEX IF NOT EXISTS UX_<Table>_Uid ON <Table>(Uid)`.
* `ALTER TABLE … ADD COLUMN` can't add `NOT NULL` with a non-constant default, and managers' `INSERT`s
  don't name `Uid`. So for the 35 tables without it: the column is nullable, an **`AFTER INSERT`
  trigger fills it** (`lower(hex(randomblob(16)))`) when the insert left it NULL, and a schema test
  asserts no NULL `Uid` exists after any manager write. The 4 image tables keep their `NOT NULL`.
  Fresh databases use the same nullable column + trigger, so old and new databases have one schema.
* Managers don't need to know about `Uid`. Code that needs a row's Uid reads it back after insert.
* `ImageSeriesTests` gets a new Uid on every link today; as an aggregate child that is harmless.
* Tables with a composite primary key and no `ID` (`ClientSites`, `DoseReportUnits`,
  `TestSessionInstruments`, `ReleaseItems`, `UserReleasePins`, `TestIntervals`, `AppSettings`) also get
  `Uid`, for one rule everywhere (D28's "every table has a Uid").

### 4.2 Table catalogue (sync groups)

Every table is declared once in a **`SyncSchema`** catalogue (code, shared with the server, §10.6): its
group, aggregate root, link columns, embedded links, path columns, local-only and derived columns,
natural key and site path. A test fails if a table or an `…ID` / path column in `sqlite_master` is not
declared (§16.2).

| Group | Rule | Tables (aggregate children in brackets) |
|---|---|---|
| **A. Locked records** | Draft: last write wins per aggregate. Signed: only an amendment on top of the latest version is accepted; signed beats draft; delete of signed refused (§8.2). | `TestSessions` [`TestResults`, `TestSessionInstruments`]; `ShieldingVerifications` [`ShieldingVerificationBarriers`, `ShieldingVerificationPoints`, `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos`] |
| **B. Editable records** | Last write wins per row (or per aggregate); the loser kept in `RowHistory` and listed as a sync conflict (§8.1). | `Sites`, `SiteContacts`, `Units`, `UnitReports`, `QcChecks`, `TestIssues`, `TestInstruments`, `ReferenceUnitModels`, `Resources`, `TestIntervals`; `ShieldingDesigns` [`ShieldingBarriers`]; `DoseReports` [`DoseReportUnits`]; `ImageSeries` [`ImageSeriesFiles`, `ImageSeriesTests`, `ImageAnnotations`]; `CalendarTasks` [`CalendarTaskAttachments`] |
| **C. Append-only** | Insert only; never conflicts; a change to an existing row is refused by the server. | `AuditLog`, `QcRecords`; Stage A: `Releases`, `ReleaseItems`, `TestSuites`, published `TestSuiteVersions` (a draft version is group B) |
| **D. Accounts** | Group B rules plus D18 access rules on the server (§10.2). | `Users` [`ClientSites`, `UserReleasePins`] |
| **E. Local only** | Never leaves the installation. | `AppSettings` (seed markers; `DefaultReleaseID` open, §20 Q-B5); all `Sync*` tables |

**Local-only columns:** `Users.LastLoggedIn`; the `DoseReports` patient columns if the user chooses
option A (§12). **Derived columns** (not synced, recomputed, §5.3): `Units.LastTested`,
`Units.CurrentStatus`, `Sites.CurrentTestStatus`.

### 4.3 New local tables (owned by a new `SyncStore`, `Data/` or `Models/Sync/`)

| Table | Columns | Purpose |
|---|---|---|
| `SyncOutbox` | TableName, RowUid (PK pair), Op (`U`), ChangedAt (UTC text), BaseSeq | One row per changed record (or aggregate root) not yet pushed; coalesces repeated edits. `BaseSeq` = the server sequence number the edit was based on, captured at the first change. |
| `SyncDeleteMarkers` | TableName, RowUid (PK pair), DeletedAt, BaseSeq, PushedSeq | A deleted record. Kept after push (small) so a late pull can't resurrect it by mistake. |
| `SyncRowState` | TableName, RowUid (PK pair), Seq, UpdatedAt, UpdatedBy | The server version this installation has for each record. |
| `SyncApplying` | one row while the applier's transaction runs | Triggers check `NOT EXISTS (SELECT 1 FROM SyncApplying)`, so pulled changes are not echoed back. Uncommitted, so other connections never see it. Works for any tool that opens the file. |
| `SyncInbox` | Seq, TableName, RowUid, Payload, Reason | Pulled changes that can't be applied yet (missing parent) — retried after each batch. |
| `SyncUnresolvedLinks` | TableName, RowUid, Column, TargetUid | Optional links to rows this installation doesn't have (e.g. a client device and `TestInstruments`); resolved when the target arrives. |
| `SyncAttachments` | Uid, OwnerTable, OwnerUid, Column, RelativePath, Sha256, SizeBytes, State (Present/Missing/Uploading/Downloading) | The file registry ("the multi-user `Attachments` shape", D28) for every path column; filled by triggers on path columns, hashed lazily (§9). |
| `SyncState` | key/value: DeviceUid, ServerUrl, AccountUid, LastPulledSeq, SchemaVersion, Joined, LastRun, LastError | Per-database sync state. |
| `SyncConflicts` | pulled list for administrators (§8.6) | Shown on Admin › Multi-user sync. |

`AuditLog` gains **`EntityUid TEXT`** (backfilled where the entity row still exists), so pulled audit
entries can point at the local record. Audit text that names local IDs stays as written; from Stage 1,
new audit text uses labels (serial number, date) instead of IDs (§19 drift row).

### 4.4 Backfill migration (Stage 1)

Runs in `DatabaseSchema.EnsureCreated` through `SyncStore.EnsureSchema()`, additive and idempotent
(§5.3 rules):

1. Before the first sync-schema change, take a **pre-upgrade backup** with `BackupService` (manual
   kind, so pruning keeps it). Detect with `PRAGMA user_version` < sync schema version.
2. Per table, one transaction: `HasColumn("Uid")` or `ALTER TABLE ADD COLUMN Uid TEXT`; `UPDATE … SET
   Uid = <generator> WHERE Uid IS NULL` (deterministic for seeded and natural-key rows, §4.5); unique
   index; then install the table's triggers.
3. `AuditLog.EntityUid` backfill by `Entity` → table mapping.
4. Create the `Sync*` tables. Set `user_version`.
5. Triggers are code, not data: `SyncTriggers.Install` drops and recreates `sync_*` triggers when the
   catalogue version changes. Record this as an exception to "nothing is dropped" in the D-row (§19).

Cost: one `UPDATE` per table; `AuditLog` is the largest. Expected well under a second for today's
databases; the migration test measures a 50 k-row audit log.

### 4.5 Seeded rows and natural keys

* **Deterministic Uid** = first 32 hex characters of SHA-256 of `"olympus:<Table>:<natural key>"`,
  for: the seeded `Admin` account, `TestIntervals` (key = modality), Stage A seeded suites, versions
  and releases (key = modality / suite + version number / release name), and `TestIssues`
  (key = session or verification Uid + `TestID`, so two installations opening the same follow-up
  converge on one record).
* **Adoption rule (applier):** a pulled insert whose natural key matches a local row that has **never
  been pushed** (no `SyncRowState`) takes the server's Uid and values (`UPDATE … SET Uid`), instead of
  failing on the code-level uniqueness. This covers a new installation's seeded `Admin` when it joins.

---

## 5. Change tracking

### 5.1 Triggers, generated from `SyncSchema`

Per synced table, three triggers (`sync_<Table>_ai/_au/_ad`), all `WHEN NOT EXISTS (SELECT 1 FROM
SyncApplying)` except the Uid fill:

* **Insert / update of a root:** `INSERT OR IGNORE` into `SyncOutbox` with `BaseSeq` from `SyncRowState`,
  then `UPDATE SyncOutbox SET ChangedAt = now` (keeps the first `BaseSeq`). Update triggers are
  `AFTER UPDATE OF <synced columns>`, so writes to derived and local-only columns (F9) don't count.
* **Insert / update / delete of an aggregate child:** marks its **root** changed (root Uid looked up
  through the parent link; skipped if the root is already gone).
* **Delete of a root:** moves the outbox entry to `SyncDeleteMarkers` (with `BaseSeq`).
* **Path columns:** upsert `SyncAttachments` with `Sha256 = NULL` (hashed later, off the UI thread).

About 39 × 3 + path triggers ≈ 130 triggers. No manager SQL changes for tracking.

### 5.2 Always on

Tracking runs on every installation from Stage 1, joined or not: the outbox holds at most one row per
record, so it is bounded, and the tests always exercise it. A founding upload (§14.1) clears it.

### 5.3 Derived columns after a pull

The applier records which units and sites it touched and, after its transaction, calls the existing
recomputation (`TestManager.UpdateUnitStatus` per unit; the site status update) in a transaction with
`SyncApplying` set. It never calls manager side effects such as `TestIssues.OpenForFailures`: follow-ups
arrive as their own records.

---

## 6. Sync protocol

JSON over HTTPS, gzip. All requests carry an access token (§10.3), `DeviceUid`, app version and
catalogue version.

### 6.1 Handshake

`GET /sync/hello` → server time, minimum app version, server catalogue version, the account's
scope (access level, assigned site Uids), and `ScopeResetRequired` (§6.5). An installation below the
minimum version can't sync (it says so; local work goes on).

### 6.2 Push

`POST /sync/push` with up to 200 changes, parents before children (catalogue order):

```json
{ "batchId": "<device uid>:<n>",
  "changes": [ { "table": "Units", "uid": "…", "op": "upsert" | "delete", "baseSeq": 1041,
                 "changedAt": "2026-11-08T10:15:02.123Z",
                 "row": { "SiteID": {"uid": "…"}, "SerialNumber": "…", "Photopath": {"file": {…}} },
                 "children": { "ShieldingBarriers": [ { … } ] } } ] }
```

* Links are sent as Uids, paths as file references (§7, §9). Columns not sent are unchanged on the
  server (partial payload; this is how local-only columns and old app versions work).
* Server, in one transaction per batch, **serialised** (one push at a time — a single-row counter
  updated in the transaction, so sequence numbers are assigned in commit order; otherwise a pull can
  skip a lower number that commits later): per change, check access (§10.2), lock rules (§8.2),
  natural keys (§8.5), then resolve (§8) and assign the next `Seq`.
* Response per change: `accepted {seq}` · `lost {seq, winner}` · `rejected {reason}` ·
  `retry {missing parent}`.
* **Idempotent:** the server stores `batchId`; a repeated batch returns the stored response. The
  installation removes outbox entries only after the response, and only if `ChangedAt` didn't move
  meanwhile (an edit during the push stays pending, with the new `BaseSeq`).

### 6.3 Pull

`GET /sync/changes?after=<LastPulledSeq>&limit=500` → the **latest** version of each record changed
after that number, in the account's scope, in `Seq` order, with a `more` flag. Superseded versions
are not sent (the row store holds one current row per Uid). The applier:

1. In one transaction per batch (`SyncApplying` row inserted first): for each change, translate links
   and paths to local values (§7); upsert by Uid (insert or update the root, replace aggregate
   children) or hard-delete with the local cascade from the catalogue; update `SyncRowState`.
2. If the record has a pending local change (`SyncOutbox`), keep the local version and leave the
   outbox entry: the server decides at the next push (its `BaseSeq` is older, so it is a conflict).
3. Changes with a missing required parent go to `SyncInbox` and are retried after the batch.
4. Commit, set `LastPulledSeq`, then file work (§9) and derived columns (§5.3), then notify the UI
   (§11.3).

### 6.4 One run

`hello` → push all (loop until outbox empty or only `retry`) → pull all → push again if the pull
produced adoption updates → file transfers (§9) → `SyncState.LastRun`. Push before pull, so the
server resolves conflicts rather than the installation.

### 6.5 Scope changes

When a client account's assigned sites change, a unit moves to another site, or a site is deleted, the
server sets `ScopeResetRequired` for affected accounts. The installation then pulls its whole scope
(`after=0`) and deletes local rows that are not in it (a client device only; physicist installations
see everything, so they never reset).

### 6.6 App versions

* A newer app adds a column: older installations ignore unknown keys on pull and, because pushes are
  partial, never erase them on the server.
* A newer app adds a table: older installations ignore it; after upgrading, `hello` reports the new
  catalogue version and the installation pulls that table from `after=0`.
* Breaking changes raise the server's minimum app version.

---

## 7. ID translation

* **Local integer IDs stay local**; the wire carries only Uids. Lookup is `SELECT ID FROM <Table> WHERE
  Uid = $uid` on the unique index.
* **Required links** (e.g. `Units.SiteID`, `TestSessions.UnitID`): a missing target parks the change in
  `SyncInbox`. **Optional links** (`TestSessionInstruments.InstrumentID`,
  `ShieldingVerifications.SourceInstrumentID` / `MeterInstrumentID`, `CalendarTasks.*UserID`,
  `ImageSeries.TestIssueID` / `QcRecordID`): a missing target stores 0/NULL locally plus a
  `SyncUnresolvedLinks` row, fixed when the target arrives. These rows already carry snapshots (§5.4 of
  architecture.md), so screens still work.
* **Embedded links** are declared with a pattern: `TestIssues.TestID` `verification:{ShieldingVerifications}:…`
  is sent as `verification:<uid>:…` and rewritten to the local ID on apply; `AppSettings.DefaultReleaseID`
  only if it is synced (§20 Q-B5); `AuditLog.EntityID` via `EntityUid`.
* **Paths are local too** (F3): the wire carries a file reference `{sha256, size, fileName}` and the
  catalogue's **folder rule** (`Reports/{UnitID}`, `Images/{UnitID}/{Uid}`,
  `Shielding/Verifications/{VerificationID}`, …). The applier builds the local path from local IDs, so
  today's folder-by-ID code (deleting a unit's report folder, `VerificationPhotoStore`) keeps working. A
  same-named file with a different hash gets a unique name. Linked resources with absolute paths sync as
  text only (shown as missing elsewhere, §5.5). Paths inside `ShieldingDesigns.FloorplanData` (F12) are
  declared as JSON paths and translated the same way.

---

## 8. Conflict rules

A conflict exists when a pushed change's `BaseSeq` is older than the server's current `Seq` for that
record. Not a conflict: `BaseSeq` equal (fast-forward), or a new record.

### 8.1 Editable records (groups B, D, draft A)

**Last write wins per record (aggregate)** by `changedAt`, clamped to the server's clock (a time more
than 5 minutes ahead of the server counts as the server's time); a tie goes to the later push. The
loser's payload goes to `RowHistory` and a `Conflicts` row. Whole-record, not per column (simpler and
predictable; per-column merge is a later option, §20 Q-B2).

### 8.2 Locked records (group A)

* **Signed beats draft:** an unsigned version never replaces a signed one, whatever its time → `lost`.
* **Amendment:** accepted only if `BaseSeq` = current `Seq` and `Version` = server `Version + 1`.
  Otherwise `rejected (amendment conflict)`: the installation keeps its amendment in the conflicts list
  so the physicist can enter it again on top of the newer version. Nothing signed is overwritten
  automatically.
* Every accepted version is kept in `RowHistory`, so the server holds every signed version (F1).
* Delete of a signed record: refused, except as part of a unit delete if the user keeps F5 (§20 D-6).

### 8.3 Append-only (group C)

Insert only. A changed payload for an existing Uid is `rejected`. Duplicates of the same Uid are
ignored.

### 8.4 Deletes

* **An edit the deleting installation didn't see beats the delete.** Delete with stale `BaseSeq` while
  the record changed after it → `rejected`; the record (with its children) comes back to the deleting
  installation on the next pull, and a conflict row says so. An edit pushed after a delete it hadn't
  seen restores the record the same way.
* **Cascades are judged as a group:** delete markers in one batch whose parent is also deleted in the
  batch form a group under the top-most record. The server accepts or rejects the whole group: it
  rejects if any member is stale, or if the server holds live descendants the deleter didn't send
  (e.g. a test session another physicist added to the unit). No half-deleted unit.
* The server keeps a deleted record's last payload (`Deleted = 1`) so an administrator can restore it.

### 8.5 Duplicates (natural keys)

A new record whose natural key (`Users.Username`, `Sites.SiteName`, `Units.SerialNumber`, reference
model make + model + group, `TestIntervals.Modality`) matches a different live Uid is `rejected
(duplicate)`, except seeded rows (deterministic Uids, §4.5). The installation shows it in the conflicts
list with two actions: *Rename* (edit the local record) or *Use the existing record* (re-point local
links from the local duplicate to the existing record's local copy, then delete the duplicate locally;
a catalogue-driven update of every link column). The second action is the hardest piece of Stage 3
(§18).

### 8.6 What the user sees

* Admin › Multi-user sync › **Sync conflicts**: record, winner and loser (who, which installation,
  when), differing fields, and *Keep* (dismiss) / *Use this version* (pushes the loser as a new write).
  Visible to administrators; a physicist sees their own lost changes.
* Open editors: the applier raises `SyncEvents.RecordsChanged(table, uids)`; an editor showing one of
  them shows a banner *Changed on another computer by <name>. Reload* (Stage 3b, unit, site, test
  session draft and shielding design editors first). Without this, a user can save over a change
  they never saw, and it doesn't even count as a conflict (the pull already moved `BaseSeq`). This is
  a known residual risk for the other editors.

---

## 9. File sync

1. **Hashing:** a background worker hashes `SyncAttachments` rows with `Sha256 IS NULL` (thread pool,
   like `SeriesSaver`), re-hashing when size or modified time changed. `ImageSeriesFiles` already
   stores hashes and is registered directly.
2. **Upload** before pushing the referring row: `POST /files/check` with hashes → the missing ones →
   `PUT /files/{sha256}` (streamed, `.partial` on the server, hash verified, then renamed). A row whose
   file isn't uploaded yet waits in the outbox.
3. **Download** after a pull: missing files are fetched into `Assets/.sync-staging/`, verified, then
   moved to the local path (D27/D28 staged-write pattern); `State` = Present. Screens show "missing"
   until then (§5.5 rule, no crash). Resume: restart the file (files are small except image series;
   HTTP range requests are a Stage 4 option).
4. **Image series** (large): download on first open, or all eagerly — §20 D-5.
5. **`CalendarTaskAttachments`:** the BLOB travels base64 in the row payload, limit 10 MB per
   attachment (server-enforced); larger ones are refused with a message.
6. **Server store:** content-addressed (`blobs/ab/cd/<sha256>`), never modified; a file is downloadable
   only if a record in the account's scope references its hash. Unreferenced blobs are removed after 90
   days.
7. **Local deletes:** a pulled delete removes local files only when no other `SyncAttachments` row
   references the same path.

---

## 10. Sync service and access rules

### 10.1 Shape

New solution projects (architecture change → D-row, §19):

| Project | Contents |
|---|---|
| `Olympus.Sync.Contracts` (class library, net10.0, no Avalonia) | `SyncSchema` catalogue, wire records, conflict resolver (pure), Uid generator, `PasswordHasher` (moved, so app and server verify the same hash). |
| `Olympus.SyncService` (ASP.NET Core minimal API) | Endpoints, row store, blob store, accounts, devices, access log. |
| `Tests/Olympus.SyncService.Tests` | API and access tests (in-process). |

The desktop app stays one project (D1) and references the contracts library.

**Row store** (§3 R4), hand-written SQL like D2: `Rows(Table, Uid PK, Seq, SiteUid, ParentUid,
Deleted, Payload, ChangedAt, ChangedBy, DeviceUid)`, `RowHistory`, `Conflicts`, `Batches`, `Devices`,
`Blobs`, `AccessLog`, `ServerState` (sequence counter). `SiteUid` is computed on push from the catalogue's
site path (`ParentUid` chain) and updated for descendants when a unit moves (§6.5). Engine: SQLite for
the pilot and a practice of this size (pushes are serialised anyway); PostgreSQL behind the same
`IRowStore` if hosting needs it (§13).

### 10.2 Access rules (server, again)

The server trusts an authenticated physicist's installation for business validation (limits,
calibration rules); it enforces identity, access and lock rules.

| Account | Push | Pull |
|---|---|---|
| Administrator | everything | everything |
| Physicist | everything except other accounts' `Users` rows and `ClientSites` (own profile and password only, D18) | everything |
| Client account | own `Users` row only, profile fields and password (not `Username`, `AccessLevel`) | site-scoped records of assigned sites; global reference tables (reference models, resources, test intervals, suites, releases); own `Users` row. **Not:** other accounts, `AuditLog`, `CalendarTasks`, `TestInstruments`. `DoseReports` per §12. |
| Nobody / expired / revoked device | nothing | nothing |

Plus: draft test sessions and verifications are not sent to client devices (the Client Report Viewer
shows only complete ones; Stage 2 copies the exact filters from `ClientReportViewerViewModel` and
`ImageSeriesManager` into the catalogue, and a test compares both). Every pull and push is written to
`AccessLog` (account, device, tables, counts, whether patient fields were sent).

### 10.3 Accounts, devices and tokens

* **Accounts are the synced `Users` rows**; the server signs in with the same PBKDF2 hash (600,000
  iterations). An account with *Password change required* can't get a token until it changes the
  password (offline or online).
* **Connect an installation:** Admin › Multi-user sync › *Connect*: server address, sign in → the
  server registers a `Device` and returns a refresh token (random 256-bit, stored hashed on the server;
  on Windows encrypted with DPAPI in the data folder, on macOS/Linux a user-only file — §20 Q-B4).
* **Access tokens:** opaque, 15 minutes, from the refresh token (no JWT signing keys to manage).
  Refresh tokens: 30 days sliding; an administrator can revoke a device; changing a password revokes
  the account's other devices.
* **Which account syncs:** the signed-in account. Nobody signed in → no sync. Switching account on one
  installation: if the new account's scope is narrower (client account on a physicist laptop), sync
  is refused with a message (the local database already holds more than that account may see). Today
  one installation has one main user, so this is an edge case.

### 10.4 Bootstrapping

The service starts empty. The first installation does a **founding upload** (§14.1) with an
administrator account; that account becomes the server's first account.

### 10.5 Server operations

TLS only (reverse proxy or Kestrel certificate), nightly backup of the row store and blobs, logs
without patient values (D12), a health endpoint.

### 10.6 Shared catalogue

`SyncSchema` is the single source for both sides: the app generates triggers and the translator from
it; the server derives access, site paths, natural keys and lock rules from it. Its version number is
part of every request.

---

## 11. Threading and global state

### 11.1 Rules

* The **sync engine runs on the thread pool** (`SyncScheduler` → `Task.Run`), one run at a time
  (`SemaphoreSlim`).
* It takes an immutable **`SyncContext`** at the start of a run: connection string, asset root, device
  and account Uids, token provider, catalogue. It **never reads `GlobalConfig` during a run** (F13,
  §6.7). A test runs the engine with `GlobalConfig` pointing at another folder to prove it.
* It opens its own connections through `Db.Open` (busy timeout 5 s). Write transactions are short (≤ 200
  rows per batch), so a UI write waits at most a fraction of a second; WAL lets UI reads continue.
* **Cancellation:** sign-out, database restore (`DatabaseRestored`), Design/Prod switch
  (`GlobalConfig.appState`), and exit cancel the run and wait for it (at most 10 s; exit gives the
  final push at most 30 s, like the asset backup's bounded exit run).
* **When it runs:** after sign-in, every 5 minutes while signed in and the server answers, *Sync now*,
  and on exit.
* Errors are logged and shown in the status indicator; they never reach `CrashHandler` as UI errors.

### 11.2 Design database and demonstration data

* Only the **Prod** database (`Olympus2.db`) syncs. The Design database (`Olympus2_Test.db`) never does.
* Demonstration data must not reach the master database: sync refuses to run while demonstration data
  is present (*Remove demonstration data first*). Simpler and safer than filtering `DEMO-` rows.

### 11.3 UI updates

After a pull batch commits, the engine posts `SyncEvents.RecordsChanged(tables, uids)` with
`Dispatcher.UIThread.Post`. Pages reload their lists when no dialog is open; editors react as in §8.6.
The status indicator (header) shows *Synced 10:42*, *Syncing…*, *Offline*, or *Sync problem* (opens
the details).

---

## 12. Patient data in `DoseReports`

`DoseReports` holds `PatientMRN`, `PatientName`, `PatientDOB`; `Notes` and the worksheet JSON can hold
free text; `ExamDate` is a date tied to a patient. Under HIPAA's Safe Harbor method, names, record
numbers, **all dates except the year** tied to an individual, and ages over 89 are identifiers.

| Option | What syncs | Needs | Effect |
|---|---|---|---|
| **A. Patient fields stay local** (recommended to start) | Dose report without `PatientMRN`, `PatientName`, `PatientDOB`, `Notes`; `ExamDate` reduced to the year on the server (exact date stays local); worksheet keys that could identify (patient age, weight) declared local-only after review. | Local-only columns in the catalogue (already designed: partial payloads). A human check that the remaining fields aren't identifiers. | Other installations and client devices see the report's dose results without patient identity: *Patient details are on the computer of <physicist>*. **Client accounts lose the patient fields they see today** (F11) unless they keep using the physicist's report PDF. |
| **B. Everything syncs** | All fields. | A HIPAA-compliant server: a BAA with the host, encryption at rest and in transit, unique accounts, access logs of patient-data reads (§10.2 `AccessLog`), automatic sign-out, encrypted backups, a risk assessment, a breach procedure. A human (compliance or legal) signs off. | Same experience as today on every installation. Highest cost and responsibility. |
| **C. Patient fields encrypted end to end** | Patient fields as ciphertext with a practice key held only by installations. | Key distribution and recovery (a lost key loses the names). Encrypted PHI is still PHI. | Server can't read them; more engineering; later option only. |

Two related findings for the human HIPAA review, whatever the option:

* **Artifact-record image series** may come from patient scans. D28 anonymises them but **keeps study
  dates**; under Safe Harbor those dates are identifiers. Syncing them puts limited patient data on the
  server even with option A. Options: shift or truncate dates for artifact records before sync, or treat
  image series like option B.
* Laptops already hold PHI today. Full-disk encryption (BitLocker) on every installation is advisable
  regardless of sync.

---

## 13. Hosting options

| Option | Fits | Needs | Notes |
|---|---|---|---|
| **1. Practice's own computer** (Windows PC or small server in the office) | Option A or B | Fixed address or VPN, TLS certificate (reverse proxy such as Caddy or IIS), backups, someone to keep it running | Cheapest; patient data stays on premises; physicists at client sites need internet access to the office (VPN). |
| **2. Cloud virtual machine with a BAA** (Azure, AWS) | Option B (and A) | A BAA under the provider's terms, a HIPAA-eligible service, the operations in §10.5 | Managed hardware; low monthly cost for one small VM (Atticus to price). |
| **3. Managed app hosting + managed PostgreSQL with a BAA** | Option B | As 2; `IRowStore` on PostgreSQL | Least operations, highest cost. |
| **4. Plain hosting without a BAA** | Option A only, and only if artifact image series are handled (§12) | As 2 without the BAA | Not suitable for patient data. |

Recommendation for the pilot: option 1 or 2 with a test server and no real patient data (Design data
copied from a Prod backup without dose reports).

---

## 14. Joining, first sync and recovery

### 14.1 Founding upload

One installation, chosen by the user (the one with the real data), uploads its whole database: a full
snapshot of every syncable record (not the outbox) in catalogue order, files after. Then `LastPulledSeq`
= the server's sequence number and the outbox is cleared.

### 14.2 Joining

Every other installation **joins from empty**: Olympus backs up its current database, starts a new
one with seeding suppressed, signs in, and pulls everything. Its old database stays as a backup.

### 14.3 Two databases with real data

The design does not merge two separately filled databases automatically. If another installation
holds records the founding one doesn't (§20 D-3), options: enter them again; or a later one-off
"import from backup" tool that pushes that database's records and resolves duplicates through §8.5.

### 14.4 Restore

Restoring a backup (`BackupService.Restore`) cancels sync. After a restore the outbox may hold changes
the server already has (idempotent: same Uid, older `changedAt` — they lose by last write wins and are
dropped), and `LastPulledSeq` is older (the next pull catches up). Records deleted on the server after
the backup come back to the restored database as deletes. A restore of a backup older than the join
is refused for a joined database (it would push pre-join records under different Uids).

---

## 15. User interface (Stage 3b)

* Admin › **Multi-user sync** section: server address, *Connect* / *Disconnect*, status, last run,
  *Sync now*, devices of this account, **Sync conflicts** list (§8.6). Administrators also see all
  devices and can revoke one.
* Header **sync status indicator** (§11.3).
* Editor banner for records changed on another computer (§8.6).
* Labels follow the glossary (§19). User guide pages in `docs/user-guide/` (page recipe, CODEBASE
  §14.2).

---

## 16. Test strategy

Bar as today: 0 warnings, all tests pass, serial execution. Target for the new tests: under 30 s added
to the 40 s suite.

### 16.1 Pure tests (`Olympus.Sync.Contracts`)

Conflict resolver as a table of cases (every rule in §8, including clock clamping, signed beats draft,
amendment version checks, delete groups); Uid generator (deterministic seeds); payload mapping; folder
rules.

### 16.2 Local database tests (existing project, real SQLite)

* **Catalogue coverage:** every table in `sqlite_master` is in `SyncSchema`; every column ending in
  `ID` or holding a path is declared (link, embedded link, local, path) — fails when a new column is
  added without a decision.
* **Migration tests, one per migration:** fixture databases made from older commits (e.g. `640dd9b`
  with demonstration data) under `Tests/…/Fixtures/`; after `EnsureCreated`: same row counts, every
  `Uid` non-null and unique, deterministic Uids where required, `AuditLog.EntityUid` filled, triggers
  present, pre-upgrade backup present; a second `EnsureCreated` changes nothing (same Uids).
* **Every write is tracked:** drive each guarded write method (the list behind
  `ClientReportViewerTests.Client_accounts_cannot_change_anything`) and assert one outbox entry (root
  for aggregate children) or one delete marker; nothing while `SyncApplying` is set; derived-column
  updates leave the outbox empty.
* **Orphan fixes** (Stage 1a): deleting a site, unit, session or user leaves no rows that point to it.

### 16.3 Server tests (`Olympus.SyncService.Tests`)

In-process with `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory`), row store in a temp
folder: sign-in and tokens (expiry, revocation, *password change required*); every access rule in
§10.2 for each access level, including **a client token can't pull or download another site's records
or files** and **can't push**; lock rules; duplicate detection; idempotent batch replay; serialised
sequence numbers under concurrent pushes (no pull skips a number); scope reset after reassignment.

### 16.4 Two-installation simulation

* `SyncHarness`: one in-process server; two or three installations, each with its own data folder. A
  small test-only `GlobalConfig.UseDataFolder(path)` (Stage 3) re-points `appFolder`, `assetsRoot`,
  `assetPath_*` and the database path (F13). `harness.As(installation, account, () => manager call)`
  swaps `GlobalConfig` and restores it; `harness.Sync(installation)` runs the real engine against the
  in-process `HttpClient`.
* **Time control:** sync code uses `TimeProvider`; trigger times can be set with a test helper
  (`harness.SetChangedAt`) for last-write-wins cases.
* **Scenario catalogue** (each a test): offline edits of different units on A and B; the same unit
  (last write wins + conflict row); signed on A while draft edited on B; two amendments of one signed
  session; delete on A, edit on B (both orders); unit delete with a session added elsewhere (group
  rejected); duplicate serial number (*Rename*, *Use the existing record*); client account receives only
  its site and loses a reassigned site after scope reset; unit moved between sites; file added on A
  appears on B with the same hash; same file name, different content; image series folder by local unit
  ID; follow-up opened on both (deterministic Uid, one record); new installation joins (seeded `Admin`
  adopted); restore of a backup; app version with an extra column (partial payload keeps it).
* **Fault injection:** an `HttpMessageHandler` that drops the connection after N requests or before the
  response (idempotent replay, no duplicates, no loss); server restart between push and pull; clock
  skew of ±1 hour.
* **Convergence test:** random sequences of manager operations on 3 installations, synced in random
  order, then until quiet; assert all three local databases and the server have the same records
  (canonical dump by Uid, local IDs ignored). Seeded, so a failure can be replayed.

### 16.5 Pilot acceptance (Stage 6)

Mohammed writes the manual plan: two physicists' laptops and a test server for a week, including a
day offline at a client site.

---

## 17. Stages

Corrects the plan's Stage 1–6 table: Stage 1 is split into slices that ship separately and are useful
without sync; triggers replace the delete-marker rewrite, so Stage 1 is smaller; the UI is its own
slice.

| Stage | What | Owner | Review / tests | Size | Depends on |
|---|---|---|---|---|---|
| **0. Design** | This document, reviewed. | Daedalus | Baboogash, Mohammed | — | — |
| **0b. Decisions** | §20 user decisions (D-1 to D-7). | User | Atticus prepares | — | 0 |
| **1a. Orphans and audit gaps** | Fix F4/§12 orphan cases (cascade or refuse); audit sites, unit and account creation, account deletion, reference models, resources, shielding designs, instruments, calendar tasks; audit text without local IDs. | Baboogash | Mohammed: delete tests per entity | 3–4 days | 0 |
| **1b. Uid and catalogue** | `Olympus.Sync.Contracts` with `SyncSchema`; `Uid` on 35 tables; deterministic seeds; `AuditLog.EntityUid`; pre-upgrade backup; coverage test. | Baboogash | migration tests on fixtures | 3–4 days | 0 (after OLY-17's tables land) |
| **1c. Change tracking** | Triggers, `SyncOutbox`, `SyncDeleteMarkers`, `SyncRowState`, `SyncApplying`, `SyncAttachments` + background hasher. | Baboogash | "every write is tracked" tests | 3–4 days | 1b |
| **2. Sync service** | Project, row store, accounts and devices, push/pull, lock and access rules, blob store, access log. | Second engineer or Baboogash | server tests §16.3 | 2 weeks | 1b (catalogue), 0b (hosting only for deploy) |
| **3a. Sync engine** | Push, pull, applier, ID and path translation, inbox, adoption, founding upload, joining, scheduler, cancellation. | Baboogash | two-installation scenarios, fault injection, convergence | 2–2.5 weeks | 1c, 2 |
| **3b. Sync UI** | Admin section, status indicator, conflicts list with *Use the existing record*, editor banners, user guide. | Baboogash | `PageOpeningTests`, view-model tests | 1 week | 3a |
| **4. File sync** | Upload/download by hash, staging, image series policy, calendar BLOB limit. | Second engineer or Baboogash | file scenarios | 1 week | 2, 3a |
| **5. Security and compliance** | TLS, token expiry and revocation, abuse tests, PHI handling as decided, server backups, human HIPAA review. | Daedalus (review), human | Mohammed (abuse tests) | 3–5 days | 2–4 |
| **6. Pilot** | Test server, two laptops, one week, rollout guide. | Atticus, Clio | Mohammed | 1–2 weeks | 5 |

**Estimate:** about 9–11 weeks with one engineer; 6–7 weeks with a second engineer on stages 2 and 4.
Stages 1a–1c can be done between roadmap features.

---

## 18. Risks

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| Patient data on a server | decision-dependent / high | §12 option A to start; human review; access log. |
| Trigger approach misses a write or echoes pulled changes | medium / high | Generated from one catalogue; "every write is tracked" and coverage tests; `SyncApplying` guard tested. |
| A saved editor overwrites a change pulled while it was open (§8.6) | medium / medium | Editor banners for the main editors; superseded versions kept on the server. |
| *Use the existing record* (re-pointing links) is wrong | medium / high | Catalogue-driven, convergence test, backup before; can ship after 3b if needed (then only *Rename*). |
| Unit delete removes signed records everywhere (F5) | low / high | Server group rule; user decision D-6. |
| Sequence-number gaps lose changes | low if serialised / high | Serialised pushes; concurrency test. |
| Migration on real databases | low / high | Additive, idempotent, pre-upgrade backup, fixture tests. |
| OLY-17 schema changes during Stage 1 | high / low | Stage 1b starts after Stage A's tables are on `master`; coverage test catches the rest. |
| Engineer bottleneck | high / schedule | As Atticus's §5: second engineer on the server after 0b. |

---

## 19. Documentation changes (made with the code, not now)

**`architecture.md` decision rows** (next free numbers when built): multi-user sync model (offline-first,
generic row store, aggregates, triggers + marker tables, last write wins with kept versions, signed
beats draft); new projects `Olympus.Sync.Contracts` and `Olympus.SyncService` (amends D1); triggers are
dropped and recreated on catalogue change (exception to §5.3's "nothing is dropped"); server-side
access rules (extends D5/D18). Update §1 (no longer "no server"), §5.3, §6.1, §6.8, §12 (remove the
orphan and audit-coverage rows when 1a lands).

**Glossary rows to add** (section "Data and operations" unless noted):

| Term | Definition | On screen | Code / database | Avoid |
|---|---|---|---|---|
| Multi-user sync | Exchange of changes between installations through the sync service. | Multi-user sync | `Services/Sync/`, `SyncEngine` | sync (alone), replication |
| Installation | One copy of Olympus with its own database and data folder. | This computer | `SyncState.DeviceUid`; server `Devices` | client (means client account), device (in UI text) |
| Sync service | The server program that holds the master database. | Server | `Olympus.SyncService` | cloud, backend (in UI) |
| Master database | The sync service's store of every record. | | row store `Rows` | central database |
| Record Uid | The 32-hex identifier of a record, the same on every installation. | | `<Table>.Uid` | GUID, global ID; not a DICOM UID |
| Local ID | A record's integer `ID` in one database; differs between installations. | | `<Table>.ID` | |
| Pending change | A local change not yet accepted by the sync service. | Changes waiting | `SyncOutbox` | outbox (in UI) |
| Delete marker | The record that a record was deleted, kept for multi-user sync. | | `SyncDeleteMarkers` | tombstone, soft delete |
| Aggregate | A record with the child rows saved with it, synced and conflicted as one. | | `SyncSchema` aggregate root | |
| Sequence number | The server's increasing number for each accepted change. | | `Seq`, `LastPulledSeq` | version (means amendment version) |
| Sync conflict | Two installations changed or deleted the same record; one version won and the other is kept. | Sync conflicts | `Conflicts`, `SyncConflicts` | merge conflict |
| Founding upload / join | The first installation uploading its database; another installation starting from the master database. | Upload this database / Join | `SyncEngine.FoundAsync`, `JoinAsync` | |

**Overloaded words:** add "sync" (multi-user sync · pane synchronisation · `SyncLinkedSources`) and
"UID" (record Uid · DICOM UID). **Known drift:** audit text with local IDs (`TestManager.cs:247,261`)
until 1a.

---

## 20. Decisions and open questions

### 20.1 Decisions for the user (Stage 0b)

Each decision says what you need to know and what each choice does.

* **D-1. Patient data in dose reports.** Patient names, record numbers and birth dates are in dose
  reports. Choose A, B or C in §12.
  * A: Patient details stay on the computer that made the report. The server gets no names. Client
    accounts see dose results but no patient names. This is the lowest risk.
  * B: Patient details go to the server. The server must meet HIPAA. You need a BAA and a human
    compliance check.
  * C: Patient details go to the server encrypted. This needs more work. Do this later, if at all.
* **D-2. Hosting.** Choose where the server runs (§13): an office computer, a cloud computer with a BAA,
  or managed cloud hosting. If you choose A in D-1, plain hosting is possible.
* **D-3. Existing databases.** Tell us how many computers have real data now. One computer uploads its
  data first. The other computers start from the server copy. Data that exists only on another
  computer must be entered again, or we build an import tool later.
* **D-4. Number of users at launch.** Tell us how many physicists and client accounts will sync. This
  sets the server size and the pilot.
* **D-5. Image series download.** Choose "download when opened" or "download all". "Download when
  opened" saves disk space. "Download all" makes images available offline.
* **D-6. Deleting a unit that has signed records.** Today this deletes the signed tests and surveys.
  With multi-user sync it deletes them on all computers. Choose "keep as today" or "refuse the delete
  while signed records exist".
* **D-7. Image series from patient scans.** Artifact records keep scan dates. Choose "remove or shift
  the dates before sync" or "treat them as patient data" (D-1 option B rules).

### 20.2 Open questions for Baboogash

* Q-B1. Triggers on ~39 tables: any manager that relies on `changes()` / `last_insert_rowid()` after a
  statement whose trigger inserts rows? (`last_insert_rowid()` is not changed by trigger inserts in
  SQLite, but please confirm against `Db`.)
* Q-B2. Row-level last write wins vs per-column merge for `Units` and `Sites` (cost estimate).
* Q-B3. Server engine: SQLite first with `IRowStore`, or PostgreSQL from the start?
* Q-B4. Refresh-token storage on macOS/Linux (file permissions vs a keychain library).
* Q-B5. `AppSettings.DefaultReleaseID` and `UserReleasePins`: practice-wide (sync) or per installation?
  Depends on Stage A's intent.
* Q-B6. Annotations: whole image series as one aggregate means two people annotating the same series
  offline lose one set to a conflict. Acceptable, or make `ImageAnnotations` its own group B rows with
  stable Uids (they are kept when the caller passes them)?
* Q-B7. Moving `PasswordHasher` into the contracts library — any objection?
* Q-B8. Where is `Sites.CurrentTestStatus` recomputed, and can the applier call it?

### 20.3 Open questions for Mohammed

* Q-M1. Fixture databases for migration tests: generated by a script from old commits, or checked-in
  `.db` files (size)?
* Q-M2. Is the scenario catalogue in §16.4 complete for your acceptance plan? What is missing?
* Q-M3. Time budget: are 30 s of extra test time acceptable, or should the convergence test run with
  fewer iterations by default and more on demand?
