# Multi-user sync — replacement design (Stage 0)

**Status:** draft 3 by Daedalus, 8 Nov 2026 — **accepted for Stage 1** by both reviewers once the draft 3
additions are in. Draft 2 was revised from Baboogash's difficulty and risk review (OLY-20, 3 blockers,
7 majors) and Mohammed's testability review (OLY-21, 5 blockers); both were *accept with changes*. Draft
3 adds the conditions from their confirmation passes (OLY-25, OLY-26). Every finding is accepted; §21
maps each finding to the section that answers it, and lists the two places where draft 2 chose
differently from a reviewer's suggestion. Replaces the lost
"multi-user plan". Builds on Atticus's implementation plan (OLY-16 `plan`). No application code is
written in Stage 0. **Stage 0b answered** by the board on 8 Nov 2026 (OLY-16): the answers are in §20.1
and applied in §4.2, §6.2, §8.2, §8.4, F5, §9, §10.1, §12, §13, §14.3, §16.7, §17, §18 and §20.
Mohammed's review of the docs PR (OLY-44) is applied too; §21 lists where.

**Repo state this is based on:** `master` at `640dd9b` (33 tables) plus the 6 Stage A test-suite tables
in progress on OLY-17 (`AppSettings`, `Releases`, `ReleaseItems`, `UserReleasePins`, `TestSuites`,
`TestSuiteVersions`) = **39 tables**. Line numbers below are from that state.

**Words.** "Installation" is one copy of Olympus with its own database (never "client": that is the
client account). "Sync" alone is overloaded (pane synchronisation in the DICOM Viewer,
`FloorplanModel.SyncLinkedSources`, and "asset sync" is an avoided synonym for the asset backup), so
this document says **multi-user sync** for the feature. "Local ID" already means `Units.LocalID` (the
site's own identifier for a unit), so a record's integer `ID` is its **local row ID**. New terms are
proposed in §19.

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
| F2 | 11 child tables are **deleted and re-inserted when their parent is saved**, so their row IDs change each save: `TestResults`, `TestSessionInstruments`, `ShieldingBarriers`, the five verification child tables, `DoseReportUnits`, `ImageSeriesTests` (deleted by series *and* by session, `ImageSeriesManager.cs:350,503`), `ImageAnnotations` (per **slice**, `:524`, not per series save), and `ClientSites` (per account). | e.g. `TestManager.cs:213`, `ShieldingManager.cs:258`, `ClientAccess.cs:62` | Syncing these row by row would churn delete markers and merge two saves into a union. Most sync as part of their parent: an **aggregate** (§4.2). `ImageAnnotations` is the exception (§4.2, §21 deviation 2). |
| F3 | Local row IDs are embedded outside link columns: `TestIssues.TestID` = `verification:{id}:{barrierKey}` / `verification:{id}:void:{voidKey}`; asset paths contain local row IDs (`Reports/<unit>/`, `Images/<unit>/<series uid>/`, `Shielding/Verifications/<verification id>/`); audit text (`"Unit {UnitId}, …"`, the `Instruments` field lists instrument IDs); `AppSettings.DefaultReleaseID`. Site and unit photo file names are built from the site name (`ImageService.SavePng(…, "{Site.Name}_{Site.State}")`), so two installations can make the same file name with different bytes. | `TestIssues.cs:128`, `TestManager.cs:247,261`, D27, D28 | ID translation must cover embedded IDs and paths, not just link columns (§7). The same-name rule in §7 covers the photo names. |
| F4 | More orphan cases than §12 lists: deleting a **site** leaves its units, site contacts and dose reports; deleting a **user** leaves calendar tasks; deleting a unit leaves `QcChecks`, `QcRecords`, `TestIssues`, `DoseReportUnits`; deleting a session leaves `TestIssues`. | `EquipmentManager.DeleteSite` :76, `UserManager.DeleteUser` :240 | Stage 1a fixes all of them; an orphan would sync with a link to a Uid that never arrives. |
| F5 | `DeleteUnit` deletes **signed** verifications (and their designs) through `ShieldingVerificationManager.DeleteForUnit` / `DeleteForDesign`, and **signed test sessions** with their results (`EquipmentManager.cs:174–177`). It is **not one transaction**: `DeleteReportsForUnit`, `DeleteDesignsForUnit` and `ImageSeriesManager.DeleteForUnit` each open and commit their own connection before the final transaction for verifications, sessions and the unit (`:163–181`). | `ShieldingVerificationManager.cs:635,642` | A delete on one installation could remove signed records everywhere; D-6 answer: the delete is refused while signed records exist (§8.4, §20 D-6). A crash or sync run between the steps sends a half-deleted unit; Stage 1a makes it atomic (§8.4). |
| F6 | Seeded rows are created independently on every installation: the default `Admin` account (only when no user named `Admin` exists, `DatabaseSchema.cs:148`), `TestIntervals` defaults, Stage A suites and releases (`SuiteSeeder`, including the "Imported protocols" release). | `DatabaseSchema`, `SuiteSeeder.cs` | Two installations seed the same thing. Seeded rows get **deterministic Uids**, so both copies are the same record (§4.5). |
| F7 | Natural keys are unique **in code only**: `Users.Username`, `Sites.SiteName`, `Units.SerialNumber`, reference model make + model per modality group, and the `Resources` key in `ReferenceDataManager` (to be confirmed in 1b). | `EquipmentManager.AddSite` :49, `AddUnit` :118, `EnsureUniqueUsername` | Two offline installations can create the "same" site or unit. The server detects it (§8.5). |
| F8 | `Units.SiteID` is declared `TEXT`; every other `SiteID` is `INTEGER`. | `DatabaseSchema.cs:37` | The link translator converts by value, not by declared type. |
| F9 | Columns rewritten as side effects: `Units.LastTested` / `CurrentStatus` are **derived** (`TestManager.UpdateUnitStatus` :359, `private static`, takes a `SqliteTransaction`, reads no `GlobalConfig`). `Users.LastLoggedIn` changes at every sign-in. `Units.Make`/`Model` are rewritten when a reference model is renamed. `Users.PasswordHash` is rewritten at sign-in when `NeedsRehash` (`UserManager.cs:84`). **`Sites.CurrentTestStatus` is not derived**: the user types it in the site editor (`EditSiteViewModel.cs:57,82`; `EquipmentManager.cs:44,71`). | | Only the two unit status columns are derived (not synced, recomputed, §5.3). `LastLoggedIn` is local-only. `CurrentTestStatus`, `Make`/`Model` and `PasswordHash` sync as ordinary edits (§4.2). |
| F10 | `CalendarTaskAttachments` keeps file content as a `BLOB` in the database; `CalendarTasks` has the only declared `REFERENCES` clauses (foreign keys are never switched on). | `CalendarTaskRepository.cs:25,43` | Attachments sync inside the row payload, with a size cap (§9.5). |
| F11 | The Client Report Viewer shows **dose reports** (with patient fields) for a client's sites. | `ClientReportViewerViewModel.cs:55` | The PHI decision (§12) also changes what client accounts see. |
| F12 | `ShieldingDesigns.FloorplanData` holds only floorplan-internal Guid ids (no database IDs), but holds **asset paths** (`UnderlayPath`, `items[].ImagePath`). `TestResults.InputData`, `DoseReports.InputsJson`, `ReferenceUnitModels.Data` hold no IDs. | inventory | Only paths inside `FloorplanData` need translation inside JSON. |
| F13 | `GlobalConfig` asset paths (`assetsRoot`, `assetPath_*`) are computed once from `appFolder`; tests only swap `dbLocation_test`. `Db.Open()` reads `GlobalConfig.ConnectionString` (`Data/Db.cs:20`). Manager guards call `ClientAccess.EnsureCanEdit()` → `GlobalConfig.currentUser`. | `GlobalConfig.cs:20–42`, `TestEnvironment.cs:95` | The engine can't call managers or `Db.Open()` and stay independent of `GlobalConfig` (§11.1). Two installations in one test process need a helper that re-points the data folder (§16.4). |
| F14 | Tables are created in many places: `DatabaseSchema.EnsureCreated` (:85) calls 12 manager `CreateTables`; `CalendarTaskRepository.EnsureTables` is separate (`App.axaml.cs:92`, `BackupService.cs:409`, the test helper); Stage A adds suite steps. `EnsureCreated` also changes data at every start: `UpgradeStoredPasswords`, and `LinkUnitsToReferenceModels`, which picks "the lowest local row ID" for a duplicate make + model (different per installation). | | Trigger installation runs last, and the start-up data fixes must not create pending changes (§4.4). |
| F15 | Managers open deferred transactions (`connection.BeginTransaction()`) and many read before they write (`EnsureCanEdit`, uniqueness checks). Under WAL, such a transaction fails at once with `SQLITE_BUSY_SNAPSHOT` if another connection committed after its read; `busy_timeout` does not help. | `Db`, all managers | With the engine committing every few minutes, "database is locked" errors become possible in the UI (§11.1). |
| F16 | `last_insert_rowid()` is restored after a trigger program ends; all 29 call sites use it on the same connection right after their `INSERT` → unaffected. `changes()` is not used. `ExecuteNonQuery()` excludes trigger work, so the "added?" checks (`AddSite` :59, `AddUnit` :128) stay correct. `TestSchedule.cs:162` uses `INSERT … ON CONFLICT DO UPDATE` (the update trigger fires on that path). No `INSERT OR REPLACE`, `PRAGMA foreign_keys`, `recursive_triggers`, `WITHOUT ROWID` or `user_version` today. | Baboogash, Q-B1 | Triggers are safe with `Db` and all managers (§5.1). All tables are rowid tables, so triggers can address rows by `rowid`. |
| F17 | `SavedAnnotationMapper` builds every `SavedAnnotation` with an empty `Uid` (`:24`), so `SaveAnnotations` gives every annotation a new Uid on each save, although it keeps a Uid that the caller passes (`ImageSeriesManager.cs:532`). | | Stage 1c makes the viewer keep annotation Uids (§4.2). |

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

### 4.1 `Uid` on every conflict unit

* Column **`Uid TEXT`**, 32 lowercase hex characters (the existing `Guid.NewGuid().ToString("N")`
  format of the image-series tables, `ImageSeries.cs:26`), with
  `CREATE UNIQUE INDEX IF NOT EXISTS UX_<Table>_Uid ON <Table>(Uid)`.
* **Which tables:** the 24 tables whose rows are conflict units: aggregate roots and stand-alone rows
  (§4.2, all groups except aggregate children). 22 get the new column; `ImageSeries` and
  `ImageAnnotations` already have it. **Aggregate children (15 tables) get no `Uid`**: their row IDs
  change on every save and nothing addresses them by Uid; on the wire they are an ordered array inside
  the root's payload (§6.2). `ImageSeriesFiles` and `ImageSeriesTests` keep their existing Uid columns,
  unused by sync. This narrows D28's "every table has a Uid" (and plan B line 19); the D-row in §19
  records it, with the reason: about 45 fewer triggers and indexes, a shorter migration, and no
  meaning lost (§21 deviation 1).
* `ALTER TABLE … ADD COLUMN` can't add `NOT NULL` with a non-constant default, and managers' `INSERT`s
  don't name `Uid`. So the column is nullable and the table's single **`AFTER INSERT` trigger fills it**
  first (§5.1). A test asserts no NULL `Uid` exists after any write. The image tables keep their
  `NOT NULL`. Fresh databases use the same nullable column + trigger, so old and new databases have
  one schema.
* Managers don't need to know about `Uid`. Code that needs a row's Uid reads it back after insert.

### 4.2 Table catalogue (sync groups)

Every table is declared once in a **`SyncSchema`** catalogue (code, shared with the server, §10.6).
**Every column of every table is classified**: synced, link, embedded link, path, local-only, or
derived. A table also declares its group, aggregate root and child sort key, natural key, site path,
the pushable columns per access level (§10.2) and, for group A roots, a **lock predicate** and
**version column**. The coverage test fails on any table or column in `sqlite_master` that has no
classification (§16.2), so `Units.LocalID` and `TestIssues.TestID` (names ending in `ID` that are not
links) and path columns that a name search can't find are all declared on purpose.

| Group | Rule | Tables (aggregate children in brackets) |
|---|---|---|
| **A. Locked records** | Draft: last write wins per aggregate. Signed: only an amendment on top of the latest version is accepted; signed beats draft; delete of signed refused (§8.2). | `TestSessions` [`TestResults`, `TestSessionInstruments`] — lock predicate `SignedDate IS NOT NULL` (`IsLocked`), version `Version`; `ShieldingVerifications` [`ShieldingVerificationBarriers`, `ShieldingVerificationPoints`, `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos`] — lock predicate `Status = 'Signed'` (`ShieldingVerificationManager.cs:312,320`), version `Version`; `ShieldingDesigns` [`ShieldingBarriers`] — lock predicate `Status = 'Approved'`, version `Version` (stays 1: an Approved design is never amended; moved from B on 1 Dec 2026, D145) |
| **B. Editable records** | Last write wins per record (aggregate); the loser kept in `RowHistory` and listed as a sync conflict (§8.1). | `Sites`, `SiteContacts`, `Units`, `UnitReports`, `QcChecks`, `TestIssues`, `TestInstruments`, `ReferenceUnitModels`, `Resources`, `TestIntervals`, `ImageAnnotations`; `DoseReports` [`DoseReportUnits`]; `ImageSeries` [`ImageSeriesFiles`, `ImageSeriesTests`]; `CalendarTasks` [`CalendarTaskAttachments`] |
| **C. Append-only** | Insert only; never conflicts; a change to an existing row is refused by the server. | `AuditLog`, `QcRecords`; Stage A: `Releases` [`ReleaseItems`], `TestSuites`, published `TestSuiteVersions` (a draft version is group B) |
| **D. Accounts** | Group B rules plus D18 access rules on the server (§10.2). | `Users` [`ClientSites`, `UserReleasePins`] |
| **E. Local only, with synced keys** | Rows stay on the installation, except the keys the catalogue lists. | `AppSettings`: `DefaultReleaseID` syncs as a practice setting (deterministic Uid by key, embedded link to `Releases`, §7); `SuiteSeed*` and every other key stay local. All `Sync*` tables are local. |

* **`ImageAnnotations` are their own group B rows**, not children of `ImageSeries`. A whole-series
  aggregate would re-send every `ImageSeriesFiles` row (hundreds per CT series) for one annotation
  edit and lose a slice of work to a conflict (Baboogash, Q-B6). The rows keep the Uid they already
  have. Stage 1c makes the viewer pass each annotation's Uid back on save (F17), so a re-saved slice
  re-inserts the same Uids (rule M2 in §5.1). §21 deviation 2 explains why rows and not slices.
* **Local-only columns:** `Users.LastLoggedIn`; the `DoseReports` patient columns if the user chooses
  option A (§12). A local-only column must be nullable or declare a placeholder that the applier
  writes on insert (`DoseReports.PatientMRN` is `NOT NULL`, `DoseReports.cs:58`: placeholder `""`,
  shown as *On another computer*). The coverage test checks this.
* **Local-only rows: artifact records (§20 D-7; default until D-2).** From Stage 1b the catalogue
  declares a **row filter** on `ImageSeries`: a row with `Kind = 'Artifact'` (an artifact record) is
  local-only, and so are its children (`ImageSeriesFiles`, `ImageSeriesTests`), its `ImageAnnotations`
  (filtered through `ImageAnnotations.ImageSeriesID`) and its files. The triggers make no pending change
  and no `SyncAttachments` row for them, and the founding upload (§14.1) and the import (§14.3) skip
  them. Other installations don't see these records; a follow-up's artifact count shows only the local
  ones. They start to sync only when D-2 picks hosting with a BAA (§13 option 1, 2 or 3): a catalogue
  version change removes the filter, and the next run pushes them as new records. `Kind` is written
  only on insert (`ImageSeriesManager.cs:270`), so a row never crosses the filter; a guard test asserts
  that no update changes `Kind`. Test series sync as usual.
* **Derived columns** (not synced, recomputed, §5.3): `Units.LastTested`, `Units.CurrentStatus`.
* **Accepted side-effect writes** (synced as ordinary edits, may cause conflicts nobody chose):
  `Units.Make`/`Model` after a reference model rename (each rewritten unit is an edit by the renaming
  installation). (`Users.Password` after a rehash at sign-in is not one: password hashes never sync,
  decision Q20 of 28 Nov 2026, §10.3.)

### 4.3 New local tables (owned by a new `SyncStore`, `Data/` or `Models/Sync/`)

| Table | Columns | Purpose |
|---|---|---|
| `SyncOutbox` | TableName, RowUid (PK pair), ChangedAt (UTC text, ms), LocalVersion, BaseSeq, State (`Pending` / `Blocked`), BlockReason | One row per changed record (or aggregate root) not yet accepted; coalesces repeated edits. `BaseSeq` = the server sequence number the edit was based on, captured at the first change. `LocalVersion` is incremented by every trigger hit (§6.2). `Blocked`: held, not sent (duplicate, parent duplicate, upgrade required). |
| `SyncDeleteMarkers` | TableName, RowUid (PK pair), LocalRowId, ParentTable, ParentUid, DeletedAt, BaseSeq, PushedSeq | A deleted record that the server knows. `ParentUid` (found from the deleted row's own foreign-key value, §5.1) lets the push packer form delete groups (§8.4). `LocalRowId` lets a child deleted after its parent find the parent's Uid. Removed when `LastPulledSeq ≥ PushedSeq` (§6.3). |
| `SyncRowState` | TableName, RowUid (PK pair), Seq, UpdatedAt, UpdatedBy, AcceptedHash | The server version this installation has for each record. No row = never accepted by the server. `AcceptedHash` = SHA-256 of the canonical payload (the §16.4 projection) last accepted, lost to or pulled; the packer uses it to drop no-op changes (§6.2). |
| `SyncApplying` | one row, only inside the applier's transaction | Triggers check `NOT EXISTS (SELECT 1 FROM SyncApplying)`, so pulled changes are not echoed back. Rules in §5.1. |
| `SyncInbox` | Seq, TableName, RowUid, Payload, Reason | Pulled changes that can't be applied yet (missing required parent) — retried after each batch. |
| `SyncUnresolvedLinks` | TableName, RowUid, Column, TargetUid | Optional links to rows this installation doesn't have (e.g. a client device and `TestInstruments`); resolved when the target arrives. |
| `SyncAttachments` | Uid, OwnerTable, OwnerUid, Column, RelativePath, Sha256, SizeBytes, State (Present/NotDownloaded/Missing/Uploading/Downloading) | The file registry ("the multi-user `Attachments` shape", D28) for every path column; filled by triggers on path columns, hashed lazily (§9). |
| `SyncState` | key/value: DeviceUid, ServerUrl, AccountUid, LastPulledSeq, SchemaVersion, Joined, LastRun, LastError, ClockOffsetMs | Per-database sync state. |
| `SyncConflicts` | Uid, TableName, RowUid, Kind, LocalPayload, ServerSeq, Winner, CreatedAt, Dismissed | Local copy of this installation's lost or rejected changes (with the losing payload, so *Use this version* can push it again) plus the conflicts pulled for administrators (§8.6). |

**Built in Stage 1c (1 Dec 2026, D146)** with three differences: `SyncAttachments` keeps the stored path
(`LocalPath`, plus `ColumnName` and `ModifiedTicks`) instead of `RelativePath`, because the folder-rule translation is
the engine's (3a); its JSON-path entries come from the background hasher, not a trigger; and `SyncState` is created now
(it holds the triggers' signature). `SyncInbox`, `SyncUnresolvedLinks` and `SyncConflicts` come with 3a.

`AuditLog` gains **`EntityUid TEXT`** (backfilled where the entity row still exists), so pulled audit
entries can point at the local record. Audit text that names local row IDs stays as written; from
Stage 1a, new audit text uses labels (serial number, date) instead of IDs (§19 drift row).

### 4.4 Backfill migration and schema order (Stage 1b/1c)

`SyncStore.EnsureSchema()` is the **last** step of `DatabaseSchema.EnsureCreated`, after every table
exists. Stage 1b moves `CalendarTaskRepository.EnsureTables` into `EnsureCreated` (and removes the
separate calls in `App.axaml.cs:92`, `BackupService.cs:409` and the test helper), so the calendar
tables exist before the triggers. `EnsureSchema` also tolerates a catalogue table that is missing.
Additive and idempotent (architecture §5.3 rules):

1. Before the first sync-schema change, take a **pre-upgrade backup** with `BackupService` (manual
   kind, so pruning keeps it). Detect with `PRAGMA user_version` < sync schema version.
2. Per table, one transaction: `HasColumn("Uid")` or `ALTER TABLE ADD COLUMN Uid TEXT`; `UPDATE … SET
   Uid = <generator> WHERE Uid IS NULL` (deterministic for seeded rows, §4.5); unique index.
3. `AuditLog.EntityUid` backfill by `Entity` → table mapping.
4. Create the `Sync*` tables. Delete any row left in `SyncApplying` (start-up self-check, §5.1).
5. Install triggers last: `SyncTriggers.Install` drops and recreates `sync_*` triggers when the
   catalogue version changes. Record this as an exception to "nothing is dropped" in the D-row (§19).
   Any future table rebuild or `RENAME COLUMN` must be followed by `SyncTriggers.Install`; Stage 1c adds
   this to CODEBASE §14.3.
6. Set `user_version`.

**Start-up data fixes (F14) do not create pending changes.** They run inside an `SyncApplying` scope
(the same pattern as the applier), because each installation computes them for itself:

* `UpgradeStoredPasswords`: local only. No hash is ever pulled (Q20, §10.3); a pulled account's local
  password is the hash-shaped `PasswordHasher.Unusable`, which the upgrade leaves alone.
* `LinkUnitsToReferenceModels`: Stage 1b makes the choice deterministic (the **lowest Uid**, not the
  lowest local row ID), so every installation links the same model.

Cost: one `UPDATE` per table; `AuditLog` is the largest. Expected well under a second for today's
databases; the migration test reports the time for a 50 k-row audit log (loose bound ≤ 10 s).

### 4.5 Seeded rows and deterministic Uids

* **Deterministic Uid** = first 32 hex characters of SHA-256 of `"olympus:<Table>:<key>"`, for:
  * the seeded `Admin` account (key = `DefaultAdminUsername`; the backfill gives it to the row with that
    username),
  * `TestIntervals` (key = modality),
  * Stage A seeded suites, versions and releases, including "Imported protocols" (key = modality /
    suite + version number / release name),
  * synced `AppSettings` keys (key = the setting name),
  * `TestIssues` (key = the session or verification Uid + `TestID` in its **translated** form,
    `verification:<uid>:…`, never the local row ID form; F3), so two installations opening the same
    follow-up make one record.
* Because both installations compute the same Uid, the second seeded copy **is** the same record: a
  pulled row whose Uid matches a local row updates it.
* **Deterministic seed payloads (Stage 1b).** A seed writes fixed values in its audit-style columns:
  `CreatedBy` / `PublishedBy` = `'system'`, `CreatedDate` / `PublishedDate` = a fixed date per seed (the
  date of the commit that adds it). Two installations that seed the same row then push the same payload,
  and the server answers `accepted` without a new `Seq` (§6.2). Databases seeded **before** Stage 1b
  still hold real dates under the backfilled deterministic Uid, so the payloads can differ; §8.3 defines
  that case (the first copy on the server wins).
* **`Admin` is seeded only into an empty `Users` table on a database that is not joined.** Today
  `SeedDefaultAdministrator` (`DatabaseSchema.cs:188`) seeds `Admin` with the default password whenever
  no user is named `Admin`, so a database whose `Admin` was renamed gets a new default `Admin` at every
  start. From Stage 3a that row would be pushed to every installation. Stage 1b changes the condition;
  a guard test uses the hand-written fixture's renamed `Admin` (§16.6) and asserts that no user is added.
* **No adoption by natural key.** Draft 1 let a pulled row take over a never-pushed local row with the
  same natural key. That pre-empted the duplicate rule (§8.5): an offline site "North" could be taken
  over silently, without a conflict row. A natural-key match with a **different** Uid is always a
  duplicate (§8.5).
* **Joining** starts from an empty database with seeding suppressed until the first full pull has
  finished (§14.2), so a joining installation never seeds its own `Admin`.

---

## 5. Change tracking

### 5.1 Triggers, generated from `SyncSchema`

Per synced table, generated from the catalogue:

* **Roots: one `AFTER INSERT` trigger with ordered statements** (`sync_<T>_ai`). SQLite runs several
  `AFTER INSERT` triggers on one table in no fixed order, and `NEW.Uid` stays NULL even after another
  trigger fills it, so one trigger does both in order:
  1. `UPDATE <T> SET Uid = lower(hex(randomblob(16))) WHERE rowid = NEW.rowid AND Uid IS NULL;` — no
     `SyncApplying` guard (the applier always supplies `Uid`, so this is a no-op for pulled rows).
  2. If `NOT EXISTS (SELECT 1 FROM SyncApplying)`: read the Uid back with
     `(SELECT Uid FROM <T> WHERE rowid = NEW.rowid)`; **delete any marker for that Uid** (rule M2); upsert
     the outbox row (keep the first `BaseSeq` from `SyncRowState`, set `ChangedAt`, increment
     `LocalVersion`).
* **Roots: `AFTER UPDATE OF <synced columns>`** (`sync_<T>_au`), with
  `WHEN NOT EXISTS (SELECT 1 FROM SyncApplying) AND (OLD.c1 IS NOT NEW.c1 OR OLD.c2 IS NOT NEW.c2 …)`.
  The column list excludes `Uid`, derived and local-only columns. The `WHEN` clause matters because the
  managers write every column on save (e.g. `EditSite`, `EquipmentManager.cs:71`): without it, saving an
  unchanged record makes a pending change and then a conflict with no differing fields.
* **Roots: `AFTER DELETE`** (`sync_<T>_ad`), guarded, with the two marker rules:
  * **M1 — never accepted:** no `SyncRowState` row → delete the outbox row only; **no marker**. A
    record that the server never saw needs no delete.
  * Otherwise: delete the outbox row and insert a marker with `BaseSeq`, `LocalRowId = OLD.ID` and
    `ParentUid`.
  * **`ParentUid` comes from the deleted row's `OLD.<FkColumn>`**, never from a search for a parent row
    that may be gone: an `ON DELETE CASCADE` foreign key deletes the parent before the child, so the
    child's trigger can't find the parent row. The generated lookup is
    `COALESCE((SELECT Uid FROM <Parent> WHERE ID = OLD.<Fk>), (SELECT RowUid FROM SyncDeleteMarkers WHERE
    TableName = '<Parent>' AND LocalRowId = OLD.<Fk> ORDER BY DeletedAt DESC LIMIT 1))`. The catalogue
    lists which links have `ON DELETE CASCADE`.
  * A marker with a NULL `ParentUid` while `OLD.<Fk>` is not NULL/0 is a bug. The Stage 1c test deletes
    every aggregate in both orders (parent first, children first) and asserts that no such marker exists.
* **Rule M2 — same-Uid re-insert:** a manager that deletes and re-inserts the same logical record with
  the same Uid (`TestIssues`, `ImageAnnotations` per slice, `TestIntervals` after a reset) must end
  with an upsert, not a delete. The insert trigger removes the marker for that Uid (step 2 above), so
  the push sends an upsert. If the marker was already pushed, the upsert restores the record on the
  server (§8.4).
* **Aggregate children:** `AFTER INSERT`, `AFTER UPDATE` (same `WHEN` pattern) and `AFTER DELETE`
  triggers that mark the **root** changed (root Uid looked up through the parent link; skipped if the
  root is already gone — children are deleted before the root in every manager read, and a test
  covers the reverse order).
* **No-op saves of aggregates and re-inserted rows.** Replace-on-save children (F2) fire their insert and
  delete triggers on every save, and an M2 re-insert fires the insert trigger, so no `WHEN` clause can
  see that nothing changed. The trigger still makes the outbox row; the push packer then drops it when
  the packed payload's hash equals `SyncRowState.AcceptedHash` (§6.2). Only a real change is sent.
* **Path columns:** upsert `SyncAttachments` with `Sha256 = NULL` (hashed later, off the UI thread).
* **Times:** `ChangedAt` comes only from the trigger, as `strftime('%Y-%m-%dT%H:%M:%fZ','now')` (UTC,
  milliseconds), never from manager dates (`CalendarTaskRepository` uses local `DateTime.Now`). No custom
  SQLite clock function is registered: triggers must work for any tool that opens the file. Tests set
  trigger times with `harness.SetChangedAt` (§16.4).

About 24 roots × 3 + 15 children × 3 + path triggers ≈ 120 triggers, all generated. No manager SQL
changes for tracking.

**`SyncApplying` rules.** The applier inserts the row **inside its own transaction** and deletes it in
a `finally` before commit, so it is never committed and other connections never see it. A committed row
would silently switch off tracking for good, so `EnsureSchema` deletes any row it finds at start-up,
and a test asserts the table is empty after start-up. A `TEMP` table can't be used: a non-temporary
trigger may not refer to a temporary object. The §4.4 start-up fixes and the §5.3 recomputation use
the same pattern.

### 5.2 Always on

Tracking runs on every installation from Stage 1c, joined or not: the outbox holds at most one row per
record, so it is bounded, and the tests always exercise it. A founding upload (§14.1) clears it. Stage
1c measures what the triggers add to `TestDatabase.Create()` (§16.6).

### 5.3 Derived columns after a pull

The applier records which units it touched and, after its transaction, calls
`TestManager.UpdateUnitStatus` per unit in a transaction with `SyncApplying` set. Stage 1c makes that
method `internal` (it already takes only a `SqliteTransaction` and reads no `GlobalConfig`). There is no
site status recomputation: `Sites.CurrentTestStatus` is user-entered and syncs normally (F9). The
applier never calls manager side effects such as `TestIssues.OpenForFailures`: follow-ups arrive as
their own records.

---

## 6. Sync protocol

JSON over HTTPS, gzip. All requests carry an access token (§10.3), `DeviceUid`, app version and
catalogue version.

### 6.1 Handshake

`GET /sync/hello` → server time, minimum app version, server catalogue version and the minimum
catalogue version per aggregate for pushes (§6.6), the account's scope (access level, assigned site
Uids), and `ScopeResetRequired` (§6.5). An installation below the minimum version can't sync (it says
so; local work goes on). The engine stores `ClockOffsetMs` = server time − device time (§8.1).

### 6.2 Push

`POST /sync/push` with up to 200 changes, parents before children (catalogue order):

```json
{ "batchId": "<device uid>:<n>",
  "changes": [ { "table": "Units", "uid": "…", "op": "upsert" | "delete", "baseSeq": 1041,
                 "changedAt": "2026-11-08T10:15:02.123Z",
                 "row": { "SiteID": {"uid": "…"}, "SerialNumber": "…", "Photopath": {"file": {…}} },
                 "children": { "ShieldingBarriers": [ { … } ] } } ] }
```

* Links are sent as Uids, paths as file references (§7, §9), children as an array in the catalogue's
  child sort order. Root columns not sent are unchanged on the server (partial payload; this is how
  local-only columns and old app versions work).
* **Delete groups are never split across batches.** The packer groups delete markers by their
  `ParentUid` chain and sends each group whole in one batch, even if that batch goes over 200 changes.
  A marker is small (Uid and `BaseSeq`), so the upper limit is **2,000 markers per group**. On a joined
  database, `DeleteUnit`, `DeleteSite` and `DeleteUser` count the markers the delete would make (from the
  catalogue) before they start; above 2,000 the delete is refused with a message that tells the user to
  delete the units (or sessions) first. So the server never holds the push lock for a larger group.
* **No-op filter.** Before it sends an upsert, the packer computes the canonical payload hash; if it
  equals `SyncRowState.AcceptedHash`, it drops the outbox row and sends nothing (§5.1). The server keeps
  its own hash check below.
* `Blocked` outbox rows are not sent.
* **Insert-only changes (Stage 3d import, §14.3).** A change can carry `"insertOnly": true`. The server
  then first checks whether the Uid is in `Rows`, live or `Deleted`: if it is, it answers
  `skipped {already present}` and changes nothing (no last write wins, no restore of a delete group,
  no new `Seq`). A new record whose required parent is `Deleted` on the server gets
  `skipped {parent deleted}`; it never restores the parent. Any other insert-only change is judged as a
  new record by the normal rules (access, natural keys).
* Server, in one transaction per batch, **serialised** (one push at a time — a single-row counter
  updated in the transaction, so sequence numbers are assigned in commit order; otherwise a pull can
  skip a lower number that commits later): per change, check catalogue version (§6.6), access
  (§10.2), lock rules (§8.2), natural keys (§8.5), then resolve (§8) and assign the next `Seq`. If the
  resolved payload is identical to the current one (payload hash), the server keeps the current `Seq`
  and answers `accepted` (no new version, no pull traffic). **This never applies to a restore** (§8.4):
  the payload is the same but `Deleted` changes, so every restored row always gets a new `Seq`.
* **Responses per change:**

  | Response | Carries | Installation does |
  |---|---|---|
  | `accepted {seq}` | — | Drop the outbox row (or set `PushedSeq` on the marker); set `SyncRowState.Seq` and `AcceptedHash`. |
  | `lost {seq, payload}` | the winner's full payload and `Seq` | Apply the payload as a pulled change (`SyncApplying` set), drop the outbox row, set `SyncRowState.Seq` and `AcceptedHash`, store the losing local payload in `SyncConflicts`. **Unless `LocalVersion` moved** (see below). |
  | `rejected {reason, seq?, payload?}` | for `amendment conflict`, `signed conflict`, `stale delete`, `signed delete` (§8.4), `seed conflict` (§8.3): the server's current payload and `Seq` (for a delete, the whole restored group, §8.4) | As `lost`. For a rejected delete: re-insert the record and its group, files included (§9.3), remove the markers. |
  | `rejected {duplicate \| upgrade required}` | the existing record's Uid (duplicate) | Set the outbox row to `Blocked`; children whose parent is blocked become `Blocked (parent duplicate)`; conflict row (§8.5). |

  **`lost` or `rejected` with a payload while the user saved again during the push** (`LocalVersion`
  moved since the batch was packed): do **not** apply the winner's payload, because that would
  overwrite the newer local edit without a trace. Instead set `SyncRowState.Seq` and the outbox row's
  `BaseSeq` to the winner's `Seq`, keep the outbox row `Pending`, and store the pushed payload in
  `SyncConflicts`. The next push is then judged against the winner by the normal rules (§8.1, §8.2).
  For a rejected delete in this state the same applies to each group member whose `LocalVersion` moved;
  the other members are re-inserted.
  | `skipped {already present \| parent deleted}` | — | Insert-only changes only (import, §14.3): nothing changes locally; the import counts the record as *already present* or *skipped*. |
  | `retry {missing parent}` | the missing parent's Uid | Keep pending; the parent is in a later batch of the same run. If the parent is `Blocked`, block the child instead of retrying. |

  Draft 1 said a lost or rejected record "comes back on the next pull". That is false: its `Seq` can be
  below `LastPulledSeq`, so the pull never sends it again and the installation would keep its losing
  version for good. Carrying the payload in the response closes that gap.
* **Idempotent:** the server stores `batchId`; a repeated batch returns the stored response. The
  installation removes outbox entries only after the response, and only if `LocalVersion` didn't move
  meanwhile (an edit made during the push stays pending, with the new `BaseSeq`). `LocalVersion` is a
  counter, not a time, so two edits in the same millisecond are never confused.

### 6.3 Pull

`GET /sync/pull?after=<LastPulledSeq>&limit=500` (named `/sync/changes` before Stage 2, D147) → the **latest** version of each record changed
after that number, in the account's scope, in `Seq` order, with a `more` flag. Superseded versions
are not sent (the row store holds one current row per Uid). The applier works in transactions of at
most **100 changes** (or a time cap of 1 s), so it never holds the write lock long:

1. Open an **immediate** transaction (`Db.BeginWrite`, §11.1), insert the `SyncApplying` row. For each
   change, translate links and paths to local values (§7), then:
   * **Upsert:** insert or update the root by Uid, replace the aggregate children. A delete marker for
     the Uid with `PushedSeq` set and `Seq > PushedSeq` is removed and the record re-inserted (a
     legitimate restore, §8.4); with `Seq ≤ PushedSeq` the change is ignored.
   * **Delete:** before the local cascade from the catalogue runs, check the record **and every local
     descendant** (catalogue child relations) for pending or blocked outbox rows. If there are any,
     do not delete: keep the root and its pending descendants, leave them pending, and write a local
     conflict row. The next push reaches the server, which restores the group (§8.4). A signed record
     that is not yet on the server is never deleted by a pull. A **`Blocked`** descendant (for example a
     duplicate) keeps the root until the user resolves it, and the conflict row names that descendant.
     A pending **delete marker** on a descendant is not a reason to keep the root: it agrees with the
     pulled delete.
   * Update `SyncRowState`.
2. If the record itself has a pending local change (`SyncOutbox` or an unpushed marker), keep the local
   version and leave the pending change: the server decides at the next push, and its answer carries
   the result (§6.2).
3. Changes with a missing required parent go to `SyncInbox` and are retried after the batch.
4. Delete the `SyncApplying` row, commit, set `LastPulledSeq`, prune markers with
   `PushedSeq ≤ LastPulledSeq`, then file work (§9) and derived columns (§5.3), then notify the UI
   (§11.3).

### 6.4 One run

`hello` → push all (loop until outbox empty or only `retry` / `Blocked`) → pull all → file transfers
(§9) → `SyncState.LastRun`. Push before pull, so the server resolves conflicts rather than the
installation.

### 6.5 Scope changes

When a client account's assigned sites change, a unit moves to another site, or a site is deleted, the
server sets `ScopeResetRequired` for affected accounts. The installation then pulls its whole scope
(`after=0`) and deletes local rows **and their files** that are not in it, under `SyncApplying`. A reset
runs only when the local signed-in account's `AccessLevel` is a client account, even if the server sets
the flag for another account by mistake; physicist installations see everything and never reset.

### 6.6 App versions

* A newer app adds a **root** column: older installations ignore unknown keys on pull and, because
  root pushes are partial, never erase them on the server.
* A newer app adds an **aggregate child** column: children are replaced whole, so an older
  installation's push would erase it. A change to an aggregate's child columns therefore raises the
  server's **minimum catalogue version for pushes of that aggregate**; an older installation's push of
  it gets `rejected (upgrade required)` and stays `Blocked` until the app is updated. It can still pull.
* A newer app adds a table: older installations ignore it; after upgrading, `hello` reports the new
  catalogue version and the installation pulls that table from `after=0`.
* Breaking changes raise the server's minimum app version.

---

## 7. ID translation

* **Local row IDs stay local**; the wire carries only Uids. Lookup is `SELECT ID FROM <Table> WHERE
  Uid = $uid` on the unique index.
* **Required links** (e.g. `Units.SiteID`, `TestSessions.UnitID`): a missing target parks the change in
  `SyncInbox`. **Optional links** (`TestSessionInstruments.InstrumentID`,
  `ShieldingVerifications.SourceInstrumentID` / `MeterInstrumentID`, `CalendarTasks.*UserID`,
  `ImageSeries.TestIssueID` / `QcRecordID`): a missing target stores 0/NULL locally plus a
  `SyncUnresolvedLinks` row, fixed when the target arrives. These rows already carry snapshots (§5.4 of
  architecture.md), so screens still work.
* **Embedded links** are declared with a pattern: `TestIssues.TestID` `verification:{ShieldingVerifications}:…`
  is sent as `verification:<uid>:…` and rewritten to the local row ID on apply;
  `AppSettings.DefaultReleaseID` is sent as the release Uid and resolved to the local
  `DefaultReleaseID` on apply; `AuditLog.EntityID` via `EntityUid`.
* **Paths are local too** (F3): the wire carries a file reference `{sha256, size, fileName}` and the
  catalogue's **folder rule** (`Reports/{UnitID}`, `Images/{UnitID}/{Uid}`,
  `Shielding/Verifications/{VerificationID}`, …). The applier builds the local path from local row IDs
  with path builders that take the asset root from `SyncContext` (§11.1), so today's folder-by-ID code
  (deleting a unit's report folder, `VerificationPhotoStore`) keeps working. A same-named file with a
  different hash gets a unique name (this covers the site-name photo names, F3). Linked resources with
  absolute paths sync as text only (shown as missing elsewhere, §5.5). Paths inside
  `ShieldingDesigns.FloorplanData` (F12) are declared as JSON paths and translated the same way.
* **Order:** a file can arrive before the row that gives its local folder. The applier writes rows
  first and files after (§9.3); `SyncAttachments` rows are keyed by owner Uid, so a file is placed when
  its owner exists.

---

## 8. Conflict rules

A conflict exists when a pushed change's `BaseSeq` is less than the server's current `Seq` for that
record. Not a conflict: `BaseSeq` equal (fast-forward), or a new record. The pure resolver
(`Olympus.Sync.Contracts`) has one answer for each case in this section; §16.1 tests it as a table.

### 8.1 Editable records (groups B, D, draft A)

**Last write wins per record (aggregate)** by `changedAt`:

* The engine adds `ClockOffsetMs` (from `hello`) to the trigger's `ChangedAt` before it sends it, so
  a device clock that is behind or ahead is corrected in both directions. The server then clamps: a
  time more than 5 minutes ahead of the server's clock counts as the server's time.
* Times are compared as UTC instants at millisecond precision. The server stores the adjusted,
  clamped value as `ChangedAt` and the device's original as `DeviceChangedAt`.
* A tie goes to the **incoming** change (pushes are serialised, so "later" is well defined).
* The server reads time only through `TimeProvider`, so tests can fake its clock.

The loser's payload goes to `RowHistory` and a `Conflicts` row; the losing installation also keeps it
in `SyncConflicts` (§6.2). Whole-record, not per column: per-column merge for `Units`/`Sites` would cost
1.5–2 weeks plus UI (Baboogash, Q-B2), and row-level loses a record only when two people edit the same
one offline, with the loser kept. Revisit after the pilot.

### 8.2 Locked records (group A)

"Signed" means the catalogue's lock predicate for the table (§4.2); "version" means its version column.
The server and the resolver tests use the same definition.

| Incoming | Server holds | Result |
|---|---|---|
| Draft | Draft | Last write wins (§8.1). |
| Draft | Signed | `lost` — an unsigned version never replaces a signed one, whatever its time. |
| Signed, Version 1 | Draft | Accepted (signed beats draft). |
| Signed, Version 1 | Signed, Version 1 (another installation signed the same draft offline) | `rejected (signed conflict)`: the second signature goes to the conflicts list. |
| Signed, Version n + 1, `BaseSeq` = current `Seq` | Signed, Version n | Accepted (amendment). |
| Signed, any other version or stale `BaseSeq` (e.g. Version 1 after Version 2 was accepted, or two amendments of Version n) | Signed | `rejected (amendment conflict)`: the physicist enters the amendment again on top of the newer version. |

Nothing signed is overwritten automatically. Every accepted version is kept in `RowHistory`, so the
server holds every signed version (F1). Delete of a signed record: refused, also as part of a unit
delete (§20 D-6 answer: refuse the delete while signed records exist; §8.4).

### 8.3 Append-only (group C)

Insert only. A changed payload for an existing Uid is `rejected`. Duplicates of the same Uid with the
same payload are ignored (`accepted`, no new `Seq`).

**Seeded rows in group C** (Stage A suites, published suite versions, releases, §4.5) can reach the
server with different payloads under the same Uid when they were seeded before Stage 1b. The **first
copy on the server wins**: a later different copy gets `rejected {seed conflict}` with the server's
payload and `Seq`, and the installation applies it as for `lost` (§6.2), so its outbox empties. This is
not shown to the user as a conflict (both copies are the same seed); it is recorded in `SyncConflicts`
with `Dismissed = 1`.

**An insert that the server never accepted (no `BaseSeq`) for a Uid the server already holds** — a seed,
or a record re-pushed after a restore (§14.4) — is judged as `BaseSeq = 0`, so it is a conflict: last
write wins for groups B and D (for example `TestIntervals`), §8.2 for group A, and the first copy wins
for group C as above.

### 8.4 Deletes

**Atomic deletes first (Stage 1a).** `DeleteUnit`, `DeleteSite` and `DeleteUser` each run in **one
transaction**, with transaction-taking overloads of `DeleteReportsForUnit`, `DeleteDesignsForUnit` and
`ImageSeriesManager.DeleteForUnit` (F5). Each entity's orphan decision (cascade or refuse, F4) is
recorded in Stage 1a before Stage 3a starts.

**Signed records block a unit delete (§20 D-6).** `DeleteUnit` refuses, before it deletes anything,
while the unit has a signed test session or a signed shielding verification (the catalogue's lock
predicate, §8.2), and tells the user which signed records exist. Drafts are still deleted with the
unit. If Stage 1a chooses *cascade* for sites, `DeleteSite` applies the same check to each of its
units. The server enforces the same rule: a delete group that contains a signed group A member is
`rejected {signed delete}` (§8.2, below), so an older or modified client can't remove signed records everywhere. This rule ships
in Stage 1a, with the atomic delete, and is useful without sync.

**Delete groups.** A delete marker and every marker whose `ParentUid` chain leads to it form a group
under the top-most record; the push sends a group in one batch (§6.2). The server finds the record's
live descendants from `Rows.ParentUid` and judges the group as a whole:

* **Accepted** only if every member's `BaseSeq` equals its current `Seq`, **and** the batch contains a
  marker for every live descendant the server holds, **and** no member is signed (§8.2, D-6). All members are marked `Deleted = 1` with
  `DeleteGroup = <top-most Uid>:<batch>`.
* **Rejected (signed delete)** if a member is signed. Nothing is deleted; the response carries the
  group as for a stale delete, and the conflicts list shows *Not deleted: signed records* (§8.6).
* **Rejected (stale delete)** otherwise — for example a test session that another physicist added to
  the unit. No half-deleted unit.
* **Rejected (still linked)** while a live record outside the group points at a member through a required
  link (a verification made elsewhere against a design), unless the same batch deletes that record too
  (architecture D178, added in Stage 3b). The group comes back as for a stale delete.

**An edit beats a delete, on both sides.**

* *On the server:* an upsert for a record that is `Deleted` (any `BaseSeq`), or for a descendant of a
  deleted record, **restores the whole delete group**: the record, its required ancestors (a session
  edit on a deleted unit brings back the unit and, if it went in the same group, its site) and every
  member of the group. The server **re-stamps** each restored row with a new `Seq`, so every
  installation that applied the delete pulls the rows back.
  * **Ancestor in another delete group** (for example the site was deleted later than the unit, in its
    own group): restore only the **chain** — that ancestor and its own required ancestors — not the other
    members of its group. One session edit never brings back a whole site with all its other units.
  * **Restore against natural keys (§8.5):** if a restored member collides with a live record created
    after the delete (the same serial number or shortcode), nothing is restored. The upsert that caused
    the restore gets `rejected {duplicate}` for the whole group, with the existing record's Uid, and stays
    `Blocked` on its installation (§8.5).
* *On the deleting installation:* a rejected delete returns the restored group in the push response
  (§6.2); the installation re-inserts it, files included, and removes its markers. It does not wait for
  a pull, because the group's old `Seq` values can be below its cursor.
* *On a pulling installation:* the applier never cascades over pending or blocked descendants (§6.3
  step 1). It keeps them, and its push then restores the group on the server.

**Marker versus restore.** On pull, an upsert with `Seq > marker.PushedSeq` is a legitimate restore
(remove the marker, re-insert). Anything older is ignored. An unpushed marker is a pending change: the
pull leaves it alone and the push response decides (§6.3 step 2). After a later real delete, the old
marker does not block it: it was removed with the restore.

The server keeps a deleted record's last payload so an administrator can restore it.

### 8.5 Duplicates (natural keys)

A record — **new or edited** — whose natural key (`Users.Username`, `Sites.SiteName`,
`Units.SerialNumber`, reference model make + model + group, `TestIntervals.Modality`, the `Resources`
key) matches a different live Uid is `rejected (duplicate)`. Seeded rows have deterministic Uids
(§4.5), so they never match a *different* Uid. The installation sets the outbox row to `Blocked`, holds
its children as `Blocked (parent duplicate)` (not retried), and shows a conflict row with:

* *Rename* (Stage 3b): edit the local record; the edit unblocks it and its children.
* *Use the existing record* (Stage 3c, after pilot feedback): re-point every local link from the
  duplicate to the existing record's local copy (catalogue-driven); also the embedded IDs (F3), the asset
  folders named by local unit ID (`Images/<unit>/…`, `Reports/<unit>/` moved to the surviving unit's
  folder), `AuditLog.EntityID`, and the duplicate's blocked children; then delete the duplicate locally
  without a marker (M1: the server never accepted it). The existing record's fields win; the user is
  told so before confirming. Rules differ for sites, units, users and reference models.

### 8.6 What the user sees

* Admin › Multi-user sync › **Sync conflicts**: record, winner and loser (who, which installation,
  when), differing fields, and *Keep* (dismiss) / *Use this version* (pushes the loser from
  `SyncConflicts` as a new write, which then wins as the newest change). Visible to administrators; a
  physicist sees their own lost changes.
* Open editors: the applier raises `RecordsChanged(table, uids)` through the notifier (§11.3); an editor
  showing one of them shows a banner *Changed on another computer by <name>. Reload* (Stage 3b: unit,
  site, test session draft and shielding design editors first). Without this, a user can save over a
  change they never saw, and it doesn't even count as a conflict (the pull already moved `BaseSeq`).
  This is a known residual risk for the other editors; Stage 3a adds a test that records today's
  behaviour as a baseline.

### 8.7 Shared input pages

Input pages are stored in the `TestResults.InputData` keys. No new sync table is needed.

* The page with the highest `@page#rev` revision wins.
* Two different versions with the same revision are a conflict. The conflict appears under *Sync conflicts* (§8.6).
* There is no per-cell merge. A whole page is the conflict unit.

Sources: S§6.2, S§8.3, P-Q1, P-Q21.

**Stage 2b spec must carry**

The Stage 2b sync spec, when written, must carry this rule as an acceptance test of the sync client. A client built without it loses a physicist's page data on a merge.

---

## 9. File sync

1. **Hashing:** a background worker hashes `SyncAttachments` rows with `Sha256 IS NULL` (thread pool,
   like `SeriesSaver`), re-hashing when size or modified time changed. `ImageSeriesFiles` already
   stores hashes and is registered directly. In the test harness the hasher runs inline (§16.4).
2. **Upload** before pushing the referring row: `POST /files/check` with hashes → the missing ones →
   `PUT /files/{sha256}` (streamed, `.partial` on the server, hash verified, then renamed). A row whose
   file isn't uploaded yet waits in the outbox.
3. **Download** after the rows are applied (pull, or a restored group in a push response): missing files
   are fetched into `Assets/.sync-staging/`, verified, then moved to the local path (D27/D28 staged-write
   pattern); `State` = Present. A hash mismatch sets `Missing` (no crash). Screens show "missing" until
   then (§5.5 rule). Resume: restart the file (files are small except image series; HTTP range requests
   are a Stage 4 option).
4. **Image series** (large): **downloaded when opened** (§20 D-5 answer). The rows and their
   `SyncAttachments` entries sync as usual; the files are `NotDownloaded` (not `Missing`) until a user
   opens the series, then download through the staging folder as in step 3, with progress shown in the
   viewer. The Images tab shows such a series as *Not downloaded yet* (*Opens on first use*; offline:
   *Not available offline*). `Missing` keeps its meaning: a failed or mismatched download, or a file
   that is gone, shown as "missing". Artifact records don't sync until D-2 (§4.2).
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
| `Olympus.Sync.Contracts` (class library, net10.0, references only the BCL) | `SyncSchema` catalogue, wire records, conflict resolver (pure), Uid generator, `PasswordHasher` (moved in Stage 1b, so app and server verify the same hash; iteration count 600,000 and stored format unchanged; `Iterations` stays public for the tests). |
| `Olympus.SyncService` (ASP.NET Core minimal API) | Endpoints, row store, blob store, accounts, devices, access log. `public partial class Program` for `WebApplicationFactory`. |
| `Tests/Olympus.SyncService.Tests` | API and access tests (in-process), with its own module initializer that lowers `PasswordHasher.Iterations`. |

The desktop app stays one project (D1) and references the contracts library.

**Row store** (§3 R4), hand-written SQL like D2: `Rows(Table, Uid PK, Seq, SiteUid, ParentUid,
Deleted, DeleteGroup, PayloadHash, Payload, ChangedAt, DeviceChangedAt, ChangedBy, DeviceUid)`,
`RowHistory`, `Conflicts`, `Batches`, `Devices`, `Blobs`, `AccessLog`, `ServerState` (sequence counter).
`SiteUid` is computed on push from the catalogue's site path (`ParentUid` chain) and updated for
descendants when a unit moves (§6.5). Engine: **SQLite first behind `IRowStore`** (Q-B3): WAL, one writer
connection for pushes, a busy timeout for concurrent requests, nightly `VACUUM INTO` backup. The SQL
stays ANSI-simple (no `INSERT OR`, no `json_extract` in hot paths), so a PostgreSQL port is mechanical if
hosting needs it (§13).

**Launch size (§20 D-4 answer: 4 physicists, 100 client accounts).** This does not change Q-B3. Pushes
come almost only from the 4 physicists' installations, which one serialised writer handles easily; the
100 client accounts mostly pull and download, which are reads that WAL serves in parallel with the
writer. Stage 2 adds two things for this size: the pull schedule spreads client pulls with a random
offset (no 100 requests on the same minute), and the parallel-pusher and pull tests (§16.3, §16.7 2)
also run ≥ 100 concurrent pulling clients against one pusher. `IRowStore` on PostgreSQL stays a hosting
choice (§13 option 3), not a load requirement, until the practice grows well beyond this size.

### 10.2 Access rules (server, again)

The server trusts an authenticated physicist's installation for business validation (limits,
calibration rules); it enforces identity, access and lock rules. **The pushable columns per access level
are listed in the catalogue**, not in prose, and the server tests run every level against every table.

| Account | Push | Pull |
|---|---|---|
| Administrator | everything | everything |
| Physicist | everything except other accounts' `Users` rows; on their own `Users` row only profile fields — not `AccessLevel`, `Username`, `UserReleasePins` or `ClientSites` (D18); the password is changed on the server, never pushed (Q20) | everything |
| Client account | own `Users` row only, profile fields (not `Username`, `AccessLevel`; the password as for a physicist) | site-scoped records of assigned sites; global reference tables (reference models, resources, test intervals, suites, releases); own `Users` row. **Not:** other accounts, `AuditLog`, `CalendarTasks`, `TestInstruments`. `DoseReports` per §12 (scoped by their own `SiteID`, `DoseReports.cs:56`). |
| Nobody / expired / revoked device | nothing | nothing |

Plus: draft test sessions and verifications are not sent to client devices (the Client Report Viewer
shows only complete ones; Stage 2 copies the exact filters from `ClientReportViewerViewModel` and
`ImageSeriesManager` into the catalogue, and a test compares both). Every pull and push is written to
`AccessLog` (account, device, tables, counts, whether patient fields were sent).

### 10.3 Accounts, devices and tokens

* **Accounts are the synced `Users` rows, without their passwords** (decision Q20 (c), 28 Nov 2026,
  replacing "the server signs in with the same hash"). `Users.Password` (the PBKDF2 hash with its salt
  and work factor) is local only in the catalogue (`SyncSchema`): it is never pushed or
  pulled, so a stolen laptop or backup holds only the hashes of that installation's own accounts. The
  server keeps its own hash per account (`Accounts.PasswordHash`, same `PasswordHasher`, 600,000
  iterations) and changes it only through its `/auth` endpoints. A `Users` row pulled to a new
  installation gets `PasswordHasher.Unusable` as its local password (hash-shaped, 600,000 iterations,
  never verifies) and a local `PasswordResetFlag` of 0 (the flag is local only too, so a pulled 0 cannot
  clear a forced change an administrator set on that installation), so
  **signing in on a new installation needs the server**; how the desktop then signs in online is a
  Stage 2b/3 design point. An account with *Password change required* can't get a token until it
  changes the password on the server.
* **Connect an installation:** Admin › Multi-user sync › *Connect*: server address, sign in → the
  server registers a `Device` and returns a refresh token (random 256-bit, stored hashed on the server).
  Only the refresh token is stored on the installation, never the password: on Windows encrypted with
  DPAPI in the data folder; on macOS/Linux a user-only file (mode 0600) for the pilot. A keychain
  library is deferred to Stage 5 (Q-B4).
* **Access tokens:** opaque, 15 minutes, from the refresh token (no JWT signing keys to manage).
  Refresh tokens: 30 days sliding; an administrator can revoke a device; changing a password revokes
  the account's other devices.
* **Which account syncs:** the signed-in account. Nobody signed in → no sync. Switching account on one
  installation: if the new account's scope is narrower (client account on a physicist laptop), sync
  is refused with a message (the local database already holds more than that account may see). Today
  one installation has one main user, so this is an edge case.

### 10.4 Bootstrapping

The service starts empty. The first installation does a **founding upload** (§14.1) with an
administrator account; that account becomes the server's first account. The account made by `/admin/bootstrap` is linked to the founding
upload's `Users` record by username (D147).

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
* **The engine never reads `GlobalConfig`** (rule (a) of Mohammed's finding 5). It takes an immutable
  **`SyncContext`** at the start of a run: connection string, asset root, device and account Uids,
  local access level, token provider, catalogue, `TimeProvider`, and the notifier (§11.3). To make that
  possible:
  * Stage 1c adds `Db.Open(string connectionString)`; the engine uses only that overload.
  * Path builders for the folder rules take the asset root as a parameter (§7).
  * The applier writes with its own catalogue-generated SQL and **does not call managers**, so manager
    guards (`ClientAccess.EnsureCanEdit`, which would throw on a client device) don't run for pulled
    data.
  * **The only app methods the engine may call:** `TestManager.UpdateUnitStatus(SqliteTransaction, int)`
    (made `internal`), `Db.Open(string)` / `Db.BeginWrite`, the `Db` query helpers that take a
    connection or transaction, and `PasswordHasher`. A new entry needs a design note. A test runs the
    engine while `GlobalConfig` points at another folder and a client account is signed in, and asserts
    the pulled data lands in the context's database without an `UnauthorizedAccessException`.
* **Write locks (F15).** Stage 1c adds `Db.BeginWrite(connection)`, which opens an **immediate**
  transaction (`BeginTransaction(deferred: false)`). The engine uses it for every write, and Stage 1c
  moves the managers that read before they write onto it. Apply transactions hold at most 100 changes
  or 1 s (§6.3); busy timeout 5 s; WAL lets UI reads continue. A stress test runs the engine applying
  while a manager saves in a loop and expects no lock error.
* **Cancellation:** sign-out, database restore (`DatabaseRestored`), a change of data folder
  (`UseDataFolder`; the Design/Prod switch is gone, D144), and exit cancel the run and wait for it (at most 10 s; exit gives the
  final push at most 30 s, like the asset backup's bounded exit run). A cancelled run leaves no partial
  batch: each batch is one transaction.
* **When it runs:** after sign-in, every 5 minutes while signed in and the server answers, *Sync now*,
  and on exit. Retry and back-off use the context's `TimeProvider`.
* Errors are logged and shown in the status indicator; they never reach `CrashHandler` as UI errors.

### 11.2 The database that syncs, and demonstration data

* **Changed 1 Dec 2026 (D144, rev. 2 P1).** WP-13 removed the Prod/Test switch: every installation has one
  database, `Olympus2_Test.db` in its data folder (the name is historical). That database is the one that
  syncs. A design or demonstration copy lives in a separate data folder (`UseDataFolder`) that is never
  connected. *Was:* "only the Prod database (`Olympus2.db`) syncs; the Design database never does."
* Demonstration data must not reach the master database: sync refuses to run while demonstration data
  is present (*Remove demonstration data first*). Simpler and safer than filtering `DEMO-` rows.
* Both are guard tests (§16.4).

### 11.3 UI updates

After a pull batch commits, the engine raises `RecordsChanged(tables, uids)` through the **notifier**
in `SyncContext` (an interface). The app's notifier posts to the UI thread with
`Dispatcher.UIThread.Post`; tests use a recording notifier (plain `[Fact]` tests have no dispatcher).
Pages reload their lists when no dialog is open; editors react as in §8.6. The status indicator
(header) shows *Synced 10:42*, *Syncing…*, *Offline*, or *Sync problem* (opens the details).

---

## 12. Patient data in `DoseReports`

`DoseReports` holds `PatientMRN`, `PatientName`, `PatientDOB`; `Notes` and the worksheet JSON can hold
free text; `ExamDate` is a date tied to a patient. Under HIPAA's Safe Harbor method, names, record
numbers, **all dates except the year** tied to an individual, and ages over 89 are identifiers.

| Option | What syncs | Needs | Effect |
|---|---|---|---|
| **A. Patient fields stay local** (recommended to start) | Dose report without `PatientMRN`, `PatientName`, `PatientDOB`, `Notes`; `ExamDate` reduced to the year on the server (exact date stays local); worksheet keys that could identify (patient age, weight) declared local-only after review. | Local-only columns in the catalogue (partial payloads), with placeholders for `NOT NULL` columns (§4.2). A human check that the remaining fields aren't identifiers. | Other installations and client devices see the report's dose results without patient identity: *Patient details are on the computer of <physicist>*. **Client accounts lose the patient fields they see today** (F11) unless they keep using the physicist's report PDF. |
| **B. Everything syncs** | All fields. | A HIPAA-compliant server: a BAA with the host, encryption at rest and in transit, unique accounts, access logs of patient-data reads (§10.2 `AccessLog`), automatic sign-out, encrypted backups, a risk assessment, a breach procedure. A human (compliance or legal) signs off. | Same experience as today on every installation. Highest cost and responsibility. |
| **C. Patient fields encrypted end to end** | Patient fields as ciphertext with a practice key held only by installations. | Key distribution and recovery (a lost key loses the names). Encrypted PHI is still PHI. | Server can't read them; more engineering; later option only. |

Two related findings for the human HIPAA review, whatever the option:

* **Artifact-record image series** may come from patient scans. D28 anonymises them but **keeps study
  dates**; under Safe Harbor those dates are identifiers. Syncing them puts limited patient data on the
  server even with option A. Options: shift or truncate dates for artifact records before sync, or treat
  image series like option B. **Answer (§20 D-7): treat them as patient data.** With D-1 = A, the rest
  of the server holds no patient data, but artifact image series do; so the server needs the option B
  safeguards (BAA, encryption at rest, access log of reads) for them, unless artifact image series stay
  local-only. This is an input to the hosting decision (§13, §20 D-2). **Until D-2 is decided, artifact
  records are local-only** (catalogue row filter, §4.2, from Stage 1b), so no artifact image series
  reaches a server without a BAA.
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

Recommendation for the pilot: option 1 or 2 with a test server and no real patient data (a design copy
of the database, in its own data folder, without dose reports).

**Chosen (U4, 27 Nov 2026; D143): option 2.** One Linux VM under a HIPAA BAA (Azure or AWS, US region):
Docker Compose with Caddy (TLS) and the sync service, Litestream to encrypted object storage plus the
nightly `VACUUM INTO`, provider disk encryption; about $25–40 a month. Artifact image series stay
local-only until the BAA is signed; then a catalogue version change removes the row filter.

**Consequence of the Stage 0b answers (input to D-2).** D-1 = A keeps dose-report patient fields off
the server, but D-7 treats artifact image series as patient data. So **option 4 (plain hosting, no BAA)
is possible only if artifact image series stay local-only** (the catalogue row filter in §4.2:
artifact records, their annotations and files don't sync, and other installations don't see them).
If they sync, the server needs a BAA: option 1, 2 or 3. The board decides this together with D-2
before the pilot. **Default until then:** local-only (§4.2); Stages 1b–3a build that.

**Server size (§20 D-4).** For 4 physicists and 100 client accounts, one small server is enough for
options 1 and 2 (for example 2 vCPU, 4 GB memory). Storage is mostly blobs: image series, photos and
report PDFs, plus `RowHistory`; size it from the practice's current `Assets` folder × 2, with backups
on top. Downloading image series when opened (D-5) keeps client devices small, not the server.

---

## 14. Joining, first sync and recovery

### 14.1 Founding upload

One installation, chosen by the user (the one with the real data), uploads its whole database: a full
snapshot of every syncable record (not the outbox) in catalogue order, files after. It is idempotent
(batch ids), so an interrupted upload is retried. Then `LastPulledSeq` = the server's sequence number
and the outbox is cleared.

### 14.2 Joining

Every other installation **joins from empty**: Olympus backs up its current database, starts a new
one with seeding suppressed until the first full pull has finished, signs in, and pulls everything. Its
old database stays as a backup.

### 14.3 Two databases with real data

The design does not merge two separately filled databases automatically during joining. Today there is
no real data, and test data is on one computer only (§20 D-3 answer), so the founding upload covers the
launch. The board also asked for an import tool, so it is **in scope as Stage 3d, *Import from another
database*** (§17):

* An Admin action on a joined installation picks another Olympus database file (a backup or another
  computer's copy). It is opened read-only through `Db.Open(string)` and migrated in a temporary copy if
  its schema is older (§4.4); the source file is never changed.
* **Uids.** A source record that already has a Uid keeps it. A file without Uids (older schema) gets
  **deterministic import Uids**, not the random backfill of §4.4 step 2: the first 32 hex characters of
  SHA-256 of `"olympus-import:<source id>:<Table>:<local row ID>"`, where `<source id>` is the SHA-256
  of the source file as picked (before migration). Seeded rows get their §4.5 Uids. So the same file
  always gives the same Uids. A different file (a later backup) gives different Uids; its records then
  meet the existing ones by natural key (§8.5).
* **Insert-only.** Its syncable records are pushed in catalogue order as **insert-only** changes
  (§6.2), with files after (§9); the installation then pulls them like any other change. The
  founding-upload batching and retry rules apply (§14.1). A record whose Uid the server already holds,
  live or deleted, is skipped and counted as *already present*: it is never upserted, never wins last
  write wins over newer content on the server, and never restores a delete group (§8.4). This covers a
  backup of a joined database (this installation's or another's). A new record whose required parent is
  deleted on the server is skipped too. Artifact records are skipped while the §4.2 row filter applies.
* Records that match an existing record's natural key go through the normal duplicate path (§8.5):
  `rejected {duplicate}`, then *Keep* or *Rename* in the conflicts list (*Use the existing record* once
  Stage 3c ships).
  Children of a blocked record wait as blocked children (§8.5).
* A summary shows the counts: imported, already present, skipped (parent deleted, artifact records),
  duplicates waiting, refused (access rules, §10.2). Running it again on the same file adds nothing:
  every Uid is already present.

### 14.4 Restore

Restoring a backup (`BackupService.Restore`) cancels sync. After a restore the outbox may hold changes
the server already has (idempotent: same Uid, older `changedAt` — they lose by last write wins, and the
`lost` response brings the server's version back), and `LastPulledSeq` is older (the next pull catches
up). Records deleted on the server after the backup come back to the restored database as deletes. A
restore of a backup older than the join is refused for a joined database (it would push pre-join
records under different Uids).

---

## 15. User interface (Stages 3b, 3c)

* Admin › **Multi-user sync** section: server address, *Connect* / *Disconnect*, status, last run,
  *Sync now*, devices of this account, **Sync conflicts** list (§8.6). Administrators also see all
  devices and can revoke one.
* Header **sync status indicator** (§11.3).
* Editor banner for records changed on another computer (§8.6).
* *Rename* in Stage 3b; *Use the existing record* in Stage 3c (§8.5).
* Labels follow the glossary (§19). User guide pages in `docs/user-guide/` (page recipe, CODEBASE
  §14.2).

---

## 16. Test strategy

Bar as today: 0 warnings, all tests pass, serial execution. **Budget: 30 s as a ceiling for everything
multi-user sync adds, including the trigger cost to existing tests** (§16.6). Split: pure < 2 s, local
database < 8 s, server < 8 s, harness and convergence < 12 s.

### 16.1 Pure tests (`Olympus.Sync.Contracts`)

The conflict resolver as a table of cases with one expected answer each: every row of §8.1 (UTC ms
comparison, clock offset, clamping, incoming wins a tie), §8.2's table, §8.3 (including the seed
conflict and a no-`BaseSeq` insert over an existing Uid), §8.4 (group accepted /
rejected, restore with ancestors, marker versus restore by `Seq`), §8.5 (new and edited natural keys,
blocked children). Uid generator (deterministic seeds, `TestIssues` over the translated `TestID`).
Payload mapping; folder rules.

### 16.2 Local database tests (existing project, real SQLite)

* **Catalogue coverage:** every table and **every column** in `sqlite_master` is classified in
  `SyncSchema` (§4.2); local-only columns are nullable or have a placeholder. Fails when a table or
  column is added without a decision.
* **Catalogue-driven trigger test:** for every synced table, a raw SQL insert, update and delete (values
  from a small per-table factory) → assert the outbox row, the marker (or none, rule M1), the root
  marked for a child, and: Uid fill gives exactly one outbox row; an unchanged update gives none; a
  same-Uid re-insert ends as an upsert (M2); nothing while `SyncApplying` is set; derived-column writes
  give none. Inserting a row without a `Uid` gives exactly one outbox row, holding the generated `Uid`;
  the `sync_<T>_au` column list never contains `Uid`. This test covers new tables automatically.
* **Delete order:** every aggregate deleted parent first and children first (`ON DELETE CASCADE`
  included) → every marker of a table with a parent link has a `ParentUid` (§5.1).
* **Manager-level aggregate tests:** one root entry per save for each replace-on-save aggregate (F2);
  `last_insert_rowid()` unchanged after a tracked insert (F16); saving an unchanged record through a
  manager — **roots and aggregates** — leaves the outbox empty **after a packer pass** (roots: no entry
  at all, by the `WHEN` clause; aggregates and M2 re-inserts: the entry is dropped by the
  `AcceptedHash` check, §6.2). Re-saving an unchanged annotation slice gives nothing to push (needs the
  Stage 1c `SaveAnnotations` change, §17).
* **Seeding:** re-seeding on a database whose `Admin` was renamed adds no user; seeds write the fixed
  `'system'` values (§4.5).
* **`SyncApplying` start-up:** empty after start-up; a stale row is removed.
* **Locking:** the §11.1 stress test.
* **Migration tests, one per migration**, on fixtures (§16.6): same row counts, every `Uid` non-null and
  unique, deterministic Uids equal the pure-test values, `AuditLog.EntityUid` filled where the entity
  exists, triggers present, pre-upgrade backup present, a second `EnsureCreated` changes nothing, and **a
  fresh database and a migrated database give the same schema dump**. Start-up data fixes leave the
  outbox empty.
* **Orphan fixes** (Stage 1a): per entity, a delete leaves no row that points to the deleted ID
  (hand-written in 1a, catalogue-driven once 1b lands); deletes are atomic.

### 16.3 Server tests (`Olympus.SyncService.Tests`)

In-process with `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory`), row store in a temp
folder (the package must be restored on the user's computer; the cloud has no NuGet access). A theory:
every access level × every catalogue table × push / pull / file download, including **a client token
can't pull or download another site's records or files** (with file content unique to that site,
because blobs are shared by hash) and **can't push**. Also: sign-in and tokens (expiry, revocation,
*password change required*); the resolver table driven through the HTTP API; duplicate detection;
idempotent batch replay; ≥ 4 parallel pushers with no gap in the pull sequence; a restore always gets a
new `Seq` even with an unchanged payload hash; restore with an ancestor in another delete group (chain
only); restore that collides with a natural key (`rejected {duplicate}`, nothing restored); group C seed
conflict (first copy wins); scope reset after reassignment; an `AccessLog` row per request; no patient values in server logs.

### 16.4 Two-installation simulation

* **`SyncHarness`:** one in-process server; two or three installations, each with its own data folder.
  A test-only `GlobalConfig.UseDataFolder(path)` re-points `appFolder`, `assetsRoot`, every
  `assetPath_*` and **`dbLocation_test`** (the one database since WP-13, D144) and
  restores everything on dispose, calling `SqliteConnection.ClearAllPools()` before it deletes folders
  (Windows file locks). This touches every user of `GlobalConfig.assetPath_*`: 2–3 days in Stage 3a.
* **Cooperative, one thread.** `harness.As(installation, account, () => manager call)` swaps `GlobalConfig`
  for a manager call; `harness.Sync(installation)` runs the real engine (with that installation's
  `SyncContext`) against the in-process `HttpClient` and awaits it. There is no scheduler and the hasher
  runs inline, so nothing runs while the statics are swapped. The engine itself never reads
  `GlobalConfig` (§11.1), so a harness run cannot pass by accident.
* **Time control:** the server and the engine use `TimeProvider`; trigger times are set with
  `harness.SetChangedAt`. Clock skew is simulated that way, never with a custom SQLite clock.
* **Scenarios** (each a test; ★ = needed before Stage 3a is accepted):
  * *Conflicts:* offline edits of different units on A and B; the same unit (last write wins + conflict
    row); ★ pull while pending, then the push loses → local equals the winner; ★ an edit made during a
    push that loses → the newer edit survives, is pushed on the winner's `Seq`, and the pushed payload is
    in `SyncConflicts` (§6.2); signed on A while draft
    edited on B; ★ both sign the same draft offline; two amendments of one signed session; delete on A,
    edit on B (both orders); ★ delete rejected → the record, its group and its files come back to the
    deleter; then a later real delete is not blocked by the marker; unit delete with a session added
    elsewhere (group rejected); ★ child root edited while its parent unit is deleted elsewhere (the group
    is restored everywhere); ★ a pulled delete over a local unpushed signed session keeps the session;
    a pulled delete over a `Blocked` descendant keeps the root and the conflict row names the
    descendant; a pulled delete over a descendant with only a pending delete marker deletes the root;
    an aggregate last-write-wins that drops a child (B adds a result, A edits session notes — the
    expected outcome is asserted); natural key changed by an edit to an existing value; saving an
    unchanged record → no outbox entry, no conflict; *Use this version* pushes the loser and it wins;
    the editor-open residual (§8.6) as a baseline; duplicate serial number (*Rename*; *Use the existing
    record* in 3c).
  * *Links, inbox and batches:* ★ child arrives before its parent across a pull-batch boundary (exactly
    500 / `more`); a parent that never arrives (out of scope) → the inbox stays bounded; push > 200
    changes with parents and children split across batches → `retry` resolves; a delete group larger
    than 200 is sent in one batch; optional link unresolved, then resolved; embedded link
    `TestIssues.TestID` and `FloorplanData` JSON paths translated both ways; follow-up opened on both
    (deterministic Uid, one record).
  * *Joining, restore, lifecycle:* ★ join from empty with seeding suppressed, and later seeding on two
    installations (Stage A suites, `TestIntervals`, `Admin`) converges by deterministic Uid, **including
    two databases seeded before Stage 1b with different seed dates** (first copy wins, outboxes empty);
    a joined database with a renamed `Admin` never seeds `Admin`; founding
    upload interrupted and retried; restore of a backup; restore older than the join → refused;
    ★ cancellation by sign-out, restore and a change of data folder during a run → no partial batch, and
    the next run completes; echo check: after a full sync a second run pushes 0 and pulls 0; an older
    catalogue version, then an upgrade → the new table pulled from `after=0`; an older app pushing an
    aggregate whose child columns changed → `upgrade required`, nothing erased; below the minimum
    version → refused, local work goes on.
  * *Accounts and access (engine side):* ★ a client device applies pulled data (no manager guard runs);
    a client pushes only its own `Users` row; switching to a narrower account → refused; a password
    change revokes other devices mid-run; *password change required* → no token; drafts never reach a
    client, draft → complete then appears, an amended version replaces it; a unit moved to a site
    outside the client's scope → removed with its files; a scope-reset flag on a physicist installation
    → ignored; client account loses a reassigned site after scope reset.
  * *Data:* ★ PHI option A: B edits a dose report → A's local patient fields survive the push and the
    pull, the server never stores them, `AccessLog` records it; `Users.LastLoggedIn` is never overwritten
    by a pull; derived unit status is recomputed after a pull; calendar attachment > 10 MB refused, BLOB
    round trip exact; a file pending upload holds back its row; a download hash mismatch → `Missing`, no
    crash; a pulled delete keeps a file still referenced by another row; file added on A appears on B
    with the same hash; same file name, different content; image series folder by local unit row ID;
    ★ demonstration data present → sync refused.
* **Fault injection:** a wrapping `HttpMessageHandler` that drops the connection after N requests or
  before the response (idempotent replay, no duplicates, no loss); server restart between push and pull
  (a new factory on the same folder, after `ClearAllPools`).
* **Convergence test** — random operations on 3 installations, synced in random order. The oracle has
  three parts:
  1. **Projection:** a canonical dump made from `SyncSchema`: synced columns only, links as Uids, paths
     as SHA-256, children sorted by the catalogue's child sort key. Local-only and derived columns,
     local row IDs and local paths are left out. The same dump tool is used in the pilot (§16.5).
  2. **Quiescence:** within 5 rounds of sync, every outbox is empty except rows listed in
     `SyncConflicts` (blocked duplicates), and one more pull returns nothing. Otherwise the test fails and
     prints the seed.
  3. **No silent loss:** the generator logs every write; each logged write is either the current server
     version or present in `RowHistory`, the server `Conflicts`, or the writer's `SyncConflicts` (a
     blocked duplicate and a rejected stale delete are recorded only on the installation).

  The generator draws from a weighted list of operations built from the catalogue (edit, add, delete,
  sign, amend per table group) and runs each as an account that may do it, so access rules don't refuse
  it. Default: 3 fixed seeds × 60 operations. `OLYMPUS_SYNC_FUZZ=seeds,ops` sets a long run, marked
  `[Trait("Category", "Slow")]`, run before each stage closes (≥ 1,000 operations × 20 seeds for 3a).
  Default seeds are fixed, never random, so results repeat. A failure always prints its seed.

### 16.5 Pilot acceptance (Stage 6)

Mohammed writes the manual plan: two physicists' laptops and a test server for a week, including a
day offline at a client site. Evidence: the server's `Conflicts` and `AccessLog` exports, an offline day
with an end-of-day sync, a canonical-dump comparison of both laptops and the server, zero `[ERROR]` lines
in either laptop's log.

### 16.6 Fixtures and suite cost

* **Fixtures:** text SQL dumps, not `.db` files, made once per migration by a script
  (`tools/make-fixture.ps1 <commit>`: checks the old commit out into a temporary worktree, creates a fresh
  database with demonstration data, writes `sqlite3 .dump`). Frozen after they are made — never
  regenerated. `Tests/**/Fixtures/*.sql` is `-text` in `.gitattributes` so CRLF conversion can't change
  string data. One **hand-written** fixture adds what demonstration data doesn't make: orphans (F4),
  `Units.SiteID` stored as text, NULLs in older columns, a renamed `Admin`, legacy rows from the oldest
  migrations. The 50 k-row audit log is generated in the test.
* **Suite cost:** every `TestDatabase.Create()` now also creates the `Sync*` tables and about 120
  triggers. Stage 1c measures `TestDatabase.Create` before and after and counts it inside the 30 s; if it
  is large, a template database is copied per test.

### 16.7 Evidence per stage

Each stage closes with a `--no-incremental` build with 0 errors and 0 warnings, the full suite green with
the count reported, and the time added to the suite. In addition:

| Stage | Pass/fail evidence |
|---|---|
| **1a** | Per entity (site, unit, session, verification, user, design, reference model, instrument, calendar task): a delete test asserting no row points to the deleted ID; atomic delete tests; `DeleteUnit` refused (nothing deleted) while a signed session or signed verification exists, drafts deleted with the unit (D-6); one audit test per newly audited action; no new audit text with local row IDs; the cascade-or-refuse decision recorded per entity. |
| **1b** | Coverage test classifies every column of all 39 tables. Migration fixture tests green for `640dd9b` and the post-OLY-17 schema (§16.2 list). 50 k audit-log migration time reported. Fresh and migrated schema dumps equal. |
| **1c** | An artifact record, its annotations and files make no pending change and no `SyncAttachments` row; no update changes `ImageSeries.Kind` (§4.2, D-7); catalogue-driven trigger test; aggregate tests; `SyncApplying` suppression and start-up cleanup; no-op save of a root and of an aggregate → nothing to push (`AcceptedHash`); unchanged annotation slice re-saved → nothing to push; Uid fill → one outbox row; delete in both orders → no NULL `ParentUid`; `last_insert_rowid()` test; lock stress test; `TestDatabase.Create` cost measured. |
| **2** | The §16.3 access theory; idempotent replay; ≥ 4 parallel pushers without pull gaps, with ≥ 100 concurrent pulling clients (D-4); a delete group with a signed member → `rejected {signed delete}`, nothing deleted (D-6); insert-only changes: a known Uid (live or deleted) → `skipped {already present}`, nothing changed or restored, no new `Seq`; a new record under a deleted parent → `skipped {parent deleted}`; the resolver table through the HTTP API; restore rules (new `Seq`, chain-only ancestors, natural-key collision); group C seed conflict; `AccessLog` per request; no patient values in logs. |
| **3a** | Every ★ scenario and the rest of §16.4 (including edit during a losing push, `Blocked` and marker-only descendants on a pulled delete, pre-1b seeds converging); fault injection; convergence with the three-part oracle (default seeds plus one long run with its log attached); the `GlobalConfig` isolation test (§11.1). Checkpoint (§17) first. |
| **3b** | `PageOpeningTests` entry for the new Admin section; view-model tests for the conflicts list (*Keep*, *Use this version*, *Rename*), status indicator states, editor banner on `RecordsChanged`; user guide page; one screen check of the running app. |
| **3c** | *Use the existing record*: after re-pointing, no link column, embedded ID or folder holds the duplicate's local row ID (catalogue-driven); convergence still green. |
| **3d** | Import from a frozen fixture database into a joined installation: every syncable record arrives once on a second installation; duplicates by natural key land in the conflicts list with their children blocked; seeded rows not doubled; a second import of the same file adds nothing, for a file with Uids and for an older-schema file without Uids (same import Uids both times); an older-schema file is migrated in a temporary copy and the source file is unchanged; a backup of a joined database taken before an edit and a delete on the server → no server record changed, nothing restored, those records counted *already present*; signed records are never overwritten; artifact records not imported while the §4.2 filter applies. |
| **4** | File scenarios: hash identity across installations, same name with different content, staging folder empty after a run, interrupted download restarts, image series downloaded only when opened (D-5) and shown as *Not downloaded yet*, not "missing", until then, 10 MB limit, unreferenced-blob pruning with a fake 90-day clock. |
| **5** | Abuse tests (Mohammed): expired, revoked or forged token → 401; a client pushing another account or site → rejected and logged; a client pulling or downloading outside its scope → nothing; replay of another device's `batchId` → no effect; oversized payloads → refused; TLS-only check on the deployed server; the human HIPAA sign-off recorded on the issue. |
| **6** | §16.5. |

---

## 17. Stages

Corrects the plan's Stage 1–6 table: Stage 1 is split into slices that ship separately and are useful
without sync; triggers replace the delete-marker rewrite, so Stage 1 has no query changes; the UI is
its own slice and *Use the existing record* follows it. Sizes are Baboogash's estimates (one engineer,
working days); draft 1's are in brackets.

| Stage | What | Owner | Review / tests | Size | Depends on |
|---|---|---|---|---|---|
| **0. Design** | This document, reviewed. | Daedalus | Baboogash, Mohammed | — | — |
| **0b. Decisions** | §20 user decisions (D-1 to D-7). Answered 8 Nov 2026, except D-2 (before the pilot). | User | Atticus prepares | — | 0 |
| **1a. Orphans, audit, atomic deletes** | Fix F4/§12 orphan cases (cascade or refuse, recorded per entity); `DeleteUnit`, `DeleteSite`, `DeleteUser` in one transaction (F5); audit sites, unit and account creation, account deletion, reference models, resources, shielding designs, instruments, calendar tasks; audit text without local row IDs. | Baboogash | §16.7 1a | 5–6 d (3–4) | 0 |
| **1b. Uid and catalogue** | `Olympus.Sync.Contracts` with `SyncSchema` (every column classified) and `PasswordHasher`; `Uid` on 22 tables; deterministic seeds with fixed seed payloads; `Admin` seeded only into an empty, unjoined `Users`; `AuditLog.EntityUid`; artifact-record row filter (local-only until D-2, §4.2); deterministic `LinkUnitsToReferenceModels`; `CalendarTaskRepository.EnsureTables` into `EnsureCreated`; pre-upgrade backup; fixtures and fixture script; coverage test. | Baboogash | §16.7 1b | 5–6 d (3–4) | 0 (after OLY-17's tables land) |
| **1c. Change tracking** | Trigger generator, `SyncOutbox`, `SyncDeleteMarkers`, `SyncRowState`, `SyncApplying`, `SyncAttachments` + background hasher; `Db.BeginWrite`, `Db.Open(string)`, managers that read before they write moved to `BeginWrite`; `UpdateUnitStatus` internal; annotation Uids kept by the viewer (F17) and `SaveAnnotations` keeps `CreatedAt` / `CreatedBy` for an existing Uid; `ParentUid` from `OLD` foreign keys; `AcceptedHash`; CODEBASE §14.3 note. | Baboogash | §16.7 1c | 6–8 d (3–4) | 1b |
| **2. Sync service** | Project, row store, accounts and devices, tokens, push/pull, lock, delete-group (including `signed delete`) and access rules, insert-only changes, blob store, access log. | Second engineer or Baboogash | §16.7 2 | 3 weeks (2) | 1b (catalogue), 0b (hosting only for deploy) |
| **3a. Sync engine + harness** | Push, pull, applier, ID / embedded-ID / path translation, inbox, unresolved links, delete handling (§8.4), scope reset, founding upload, joining, scheduler, cancellation, `UseDataFolder` and harness, convergence test. **Checkpoint:** two installations converge on sites and units only; then aggregates, files and deletes. | Baboogash | §16.7 3a | 4–5 weeks (2–2.5) | 1c, 2 |
| **3b. Sync UI** | Admin section, status indicator, conflicts list with *Keep*, *Use this version* and *Rename*, editor banners for four editors, user guide. | Baboogash | §16.7 3b | 1.5–2 weeks (1) | 3a |
| **3c. *Use the existing record*** | Re-pointing links, embedded IDs, folders and audit entries; blocked children. After pilot feedback. | Baboogash | §16.7 3c | 1–1.5 weeks (in 3b) | 3b |
| **3d. Import from another database** | Admin action that pushes another Olympus database's records (read-only source, older schema migrated in a temporary copy, deterministic import Uids, insert-only push: never overwrites or restores), files after; duplicates resolved through §8.5 and the conflicts list; summary counts; idempotent (§14.3). Added by the board's D-3 answer. | Baboogash | §16.7 3d | 1–1.5 weeks (new) | 3a, 3b (3c for *Use the existing record*) |
| **4. File sync** | Upload/download by hash, staging, image series policy, calendar BLOB limit. | Second engineer or Baboogash | §16.7 4 | 1–1.5 weeks (1) | 2, 3a |
| **5. Security and compliance** | TLS, token expiry and revocation, abuse tests, PHI handling as decided, server backups, keychain decision, human HIPAA review. | Daedalus (review), human | Mohammed (abuse tests) | 1 week (3–5 d) | 2–4 |
| **6. Pilot** | Test server, two laptops, one week, rollout guide. | Atticus, Clio | Mohammed | 1–2 weeks | 5 |

**Estimate:** about **17–20.5 weeks with one engineer; 12–14.5 weeks with a second engineer on stages 2
and 4**, including Stage 3d (draft 3 without 3d: 16–19 and 11–13; draft 1: 9–11 and 6–7). There is no
real data yet (D-3), so Stage 3d is not on the pilot's path and can ship before or after the pilot. Stages 1a–1c (about 4 weeks) are useful without sync and can ship
between roadmap features. Stage 3c can ship after the pilot. Stage 3a is the schedule risk; its
checkpoint is the first point to re-estimate.

---

## 18. Risks

| Risk | Likelihood / impact | Mitigation |
|---|---|---|
| Patient data on a server | medium / high | D-1 = A: dose-report patient fields stay local. D-7: artifact image series are patient data, so they stay local-only or the server has a BAA (§13; decided with D-2 before the pilot); human review; access log. |
| Data loss from delete handling on either side | medium / high | Atomic deletes (1a); delete groups never split; restore by re-stamp and push response; the applier never cascades over pending descendants (§8.4); ★ scenarios and the no-silent-loss oracle. |
| Local lock errors (`SQLITE_BUSY_SNAPSHOT`) after the engine starts | medium / medium | `Db.BeginWrite` immediate transactions; apply batches ≤ 100 changes / 1 s; stress test (§11.1). |
| Trigger approach misses a write or echoes pulled changes | medium / high | Generated from one catalogue; catalogue-driven trigger test; every column classified; `SyncApplying` rules and start-up check. |
| A saved editor overwrites a change pulled while it was open (§8.6) | medium / medium | Editor banners for the main editors; superseded versions kept on the server; baseline test. |
| *Use the existing record* is wrong | medium / high | Own Stage 3c after pilot feedback; *Rename* covers the pilot; catalogue-driven; convergence test; backup before. |
| Unit delete removes signed records everywhere (F5) | low / high | D-6 answer: `DeleteUnit` refuses while signed records exist (Stage 1a, §8.4); the server rejects a delete group with a signed member; tests in §16.7 1a and 2. |
| An older app version erases new data | low / high | Partial root payloads; minimum catalogue per aggregate for pushes (§6.6). |
| Sequence-number gaps lose changes | low if serialised / high | Serialised pushes; parallel-pusher test. |
| Migration on real databases | low / high | Additive, idempotent, pre-upgrade backup, frozen fixtures, fresh-vs-migrated schema test. |
| OLY-17 schema changes during Stage 1 | high / low | Stage 1b starts after Stage A's tables are on `master`; coverage test catches the rest. |
| Stage 3a takes longer than planned | high / schedule | Checkpoint after sites and units converge; re-estimate there. |
| Import from another database makes duplicates, overwrites newer data or restores deleted records (Stage 3d) | medium / medium | Insert-only push: a known Uid is skipped, never upserted or restored (§6.2, §14.3); deterministic import Uids, so a second run adds nothing; duplicates go through §8.5, never merged silently; source opened read-only; backup before; §16.7 3d tests. |
| Engineer bottleneck | high / schedule | As Atticus's §5: second engineer on the server after 0b. |

---

## 19. Documentation changes (made with the code, not now)

**`architecture.md` decision rows** (next free numbers when built): multi-user sync model (offline-first,
generic row store, aggregates, triggers + marker tables, last write wins with kept versions, signed
beats draft, edit beats delete with group restore); `Uid` on conflict units only (narrows D28's "every
table has a Uid"); new projects `Olympus.Sync.Contracts` and `Olympus.SyncService` (amends D1); triggers
are dropped and recreated on catalogue change (exception to §5.3's "nothing is dropped"); the engine
never reads `GlobalConfig` and calls only listed app methods; server-side access rules (extends D5/D18).
Update §1 (no longer "no server"), §5.3, §6.1, §6.8, §12 (remove the orphan and audit-coverage rows when
1a lands). **CODEBASE §14.3:** re-run `SyncTriggers.Install` after a table rebuild or `RENAME COLUMN`;
use `Db.BeginWrite` for a transaction that reads before it writes.

**Glossary rows to add** (section "Data and operations" unless noted):

| Term | Definition | On screen | Code / database | Avoid |
|---|---|---|---|---|
| Multi-user sync | Exchange of changes between installations through the sync service. | Multi-user sync | `Services/Sync/`, `SyncEngine` | sync (alone), replication |
| Installation | One copy of Olympus with its own database and data folder. | This computer | `SyncState.DeviceUid`; server `Devices` | client (means client account), device (in UI text) |
| Sync service | The server program that holds the master database. | Server | `Olympus.SyncService` | cloud, backend (in UI) |
| Master database | The sync service's store of every record. | | row store `Rows` | central database |
| Record Uid | The 32-hex identifier of a record, the same on every installation. | | `<Table>.Uid` | GUID, global ID; not a DICOM UID |
| Local row ID | A record's integer `ID` in one database; differs between installations. | | `<Table>.ID` | local ID (means `Units.LocalID`) |
| Pending change | A local change not yet accepted by the sync service. | Changes waiting | `SyncOutbox` | outbox (in UI) |
| Blocked change | A pending change held back until the user acts (duplicate, parent duplicate, update required). | Needs attention | `SyncOutbox.State = Blocked` | |
| Delete marker | The record that a record was deleted, kept for multi-user sync. | | `SyncDeleteMarkers` | tombstone, soft delete |
| Delete group | A deleted record with the descendants deleted with it, accepted or restored as one. | | `SyncDeleteMarkers.ParentUid`, server `Rows.DeleteGroup` | cascade (alone) |
| Aggregate | A record with the child rows saved with it, synced and conflicted as one. | | `SyncSchema` aggregate root | |
| Sequence number | The server's increasing number for each accepted change. | | `Seq`, `LastPulledSeq` | version (means amendment version) |
| Sync conflict | Two installations changed or deleted the same record; one version won and the other is kept. | Sync conflicts | `Conflicts`, `SyncConflicts` | merge conflict |
| Import from another database (Stage 3d) | An Admin action that pushes another Olympus database's records into the master database, insert-only. | Import from another database | Stage 3d import service | import (alone), merge |
| Not downloaded | An image series file that syncs but is fetched only when the series is opened. | Not downloaded yet | `SyncAttachments.State = NotDownloaded` | missing (means a failed or lost file) |
| Founding upload / join | The first installation uploading its database; another installation starting from the master database. | Upload this database / Join | `SyncEngine.FoundAsync`, `JoinAsync` | |

**Overloaded words:** add "sync" (multi-user sync · pane synchronisation · `SyncLinkedSources`), "UID"
(record Uid · DICOM UID), "local ID" (`Units.LocalID` · local row ID) and "import" (meter file import ·
imported drawing · imported series · "Imported protocols" · import from another database). **Known drift:** audit text with
local row IDs (`TestManager.cs:247,261`) until 1a.

---

## 20. Decisions and open questions

### 20.1 Decisions for the user (Stage 0b)

Each decision says what you need to know and what each choice does. The board answered on 8 Nov 2026
(OLY-16); each answer is under its decision.

* **D-1. Patient data in dose reports.** Patient names, record numbers and birth dates are in dose
  reports. Choose A, B or C in §12.
  * A: Patient details stay on the computer that made the report. The server gets no names. Client
    accounts see dose results but no patient names. This is the lowest risk.
  * B: Patient details go to the server. The server must meet HIPAA. You need a BAA and a human
    compliance check.
  * C: Patient details go to the server encrypted. This needs more work. Do this later, if at all.
  * **Answer (8 Nov 2026):** **A**, patient fields stay local (§12 option A).
* **D-2. Hosting.** Choose where the server runs (§13): an office computer, a cloud computer with a BAA,
  or managed cloud hosting. If you choose A in D-1, plain hosting is possible.
  * **Answer (27 Nov 2026, U4):** **option 2**, a cloud VM with a HIPAA BAA (§13 "Chosen").
  * **Answer (8 Nov 2026):** **decide before the pilot** (Stage 6). Input: with D-1 = A and D-7 = patient data, plain
    hosting without a BAA (§13 option 4) is possible only if artifact image series stay local-only;
    otherwise option 1, 2 or 3 with a BAA (§13). Until D-2 is decided, artifact records stay local-only
    (§4.2).
* **D-3. Existing databases.** Tell us how many computers have real data now. One computer uploads its
  data first. The other computers start from the server copy. Data that exists only on another
  computer must be entered again, or we build an import tool later.
  * **Answer (8 Nov 2026):** no real data yet; test data is on one computer only, so one founding upload covers
    the launch. The board also asked for an import tool: it is in scope as **Stage 3d, *Import from
    another database*** (§14.3, §17; 1–1.5 weeks).
* **D-4. Number of users at launch.** Tell us how many physicists and client accounts will sync. This
  sets the server size and the pilot.
  * **Answer (8 Nov 2026):** **4 physicists and 100 client accounts** at launch. Q-B3 (SQLite first behind `IRowStore`)
    is unchanged; one small server is enough; Stage 2 tests ≥ 100 pulling clients (§10.1, §13).
* **D-5. Image series download.** Choose "download when opened" or "download all". "Download when
  opened" saves disk space. "Download all" makes images available offline.
  * **Answer (8 Nov 2026):** **download when opened** (§9 step 4).
* **D-6. Deleting a unit that has signed records.** Today this deletes the signed tests and surveys.
  With multi-user sync it deletes them on all computers. Choose "keep as today" or "refuse the delete
  while signed records exist".
  * **Answer (8 Nov 2026):** **refuse the delete while signed records exist** (§8.2, §8.4, F5, §18; Stage 1a).
* **D-7. Image series from patient scans.** Artifact records keep scan dates. Choose "remove or shift
  the dates before sync" or "treat them as patient data" (D-1 option B rules).
  * **Answer (8 Nov 2026):** **treat artifact image series as patient data**. With D-1 = A, this means plain hosting
    without a BAA (§13 option 4) is possible only if artifact image series stay local-only; if they sync,
    the server needs a BAA (§13 option 1, 2 or 3). **Input to D-2** (§12, §13). Default until D-2:
    artifact records are local-only from Stage 1b (§4.2).

**Decisions of 27 Nov 2026** (the user; `multi-user-sync-plan.md` rev. 2 §2; architecture.md D143). Where
they differ from this design, they win.

* **U1. Client access:** desktop sync now (the client installations of this design, scoped pulls, Client
  Report Viewer); a read-only web portal after the pilot (rev. 2 Stage 7). The non-goal "web front end"
  becomes "not before the pilot".
* **U2. Conflict granularity:** whole-record last write wins (§8.1), as designed; field-level merge for
  `Sites`/`Units` reconsidered after the pilot.
* **U3. Patient data:** D-1 = A kept.
* **U4. Hosting:** D-2 answered, option 2 (§13).
* **U5. Laptop encryption:** SQLCipher on every installation (rev. 2 Stage 1d, with one device secret store
  for the database key and the refresh token, Q-B4) before a second installation holds data; the service
  refuses `connect` from an unencrypted installation.

**Decisions of 1 Dec 2026** (the user, sync Stage 2-finish; architecture.md D147):

* **Stage order:** 2-finish before rev. 2 Stage 1d. `POST /auth/login` (where a device is registered; there is no
  separate `connect`) refuses an installation that does not send `databaseEncrypted: true`
  (`Sync:RequireEncryptedInstallations`, on by default).
* **Accounts from Users records (§10.3):** a pushed `Users` record keeps its account in step (username, access
  level; a deleted record disables it and revokes its devices). The bootstrap administrator is matched by username
  on the founding upload. A new account has no usable password until an administrator sets a temporary one
  (`POST /admin/accounts/{userUid}/password`), which must be changed at the next sign-in.
* **Shielding designs (§8.2, §8.4, D145):** deleting an Approved design is allowed (only signed test sessions and
  signed verifications refuse a delete group, `TableDef.RefuseLockedDelete`); amending an Approved design is
  accepted like a test session amendment.
* **From the independent review:** Archived designs are locked too (`Status IN ('Approved', 'Archived')`); a change
  of only a locked row's lifecycle columns (retire a published version or release, archive a design, take it back to
  Draft) is judged as an ordinary edit (`TableDef.LifecycleColumns`); published suite versions, template versions and
  releases are append-only through the group C lock predicate `State <> 'Draft'`, drafts follow group B.
* **Client row filters (§10.2):** copied from the Client Report Viewer: complete test sessions (signed or not),
  Approved designs, image series with no session or a complete one, report deliveries and annotations that follow
  their session or series; no shielding verifications (the viewer shows none). A record that leaves the filter is
  pulled as a delete.

The total time also changed: about 16–19 weeks with one engineer, or 11–13 weeks with two (§17). With
Stage 3d (D-3 answer) it is about 17–20.5 weeks with one engineer, or 12–14.5 weeks with two.

### 20.2 Answers from the reviews (closed questions)

| Question | Answer | Where applied |
|---|---|---|
| Q-B1 triggers and `Db` | Safe with every manager once the insert trigger is one ordered trigger (F16). | §5.1 |
| Q-B2 per-column merge | Keep record-level last write wins; revisit after the pilot. | §8.1 |
| Q-B3 server engine | SQLite first behind `IRowStore`, ANSI-simple SQL. | §10.1 |
| Q-B4 token storage | DPAPI on Windows; mode 0600 file on macOS/Linux for the pilot; keychain in Stage 5. | §10.3 |
| Q-B5 default release and pins | `DefaultReleaseID` syncs as a practice setting by release Uid; `SuiteSeed*` local; `UserReleasePins` child of `Users`. | §4.2, §7 |
| Q-B6 annotations | Own group B rows (see §21 deviation 2). | §4.2 |
| Q-B7 `PasswordHasher` | Move in 1b; keep `Iterations` public and the format unchanged. | §10.1 |
| Q20 (code review 2026-11-20, M09-3) password hashes | Do not sync them at all (option c, owner, 28 Nov 2026): `Users.Password` local only, the server keeps its own hashes; signing in on a new installation needs the server. | §4.2, §10.2, §10.3 |
| Q-B8 site status | None: `CurrentTestStatus` is user-entered and syncs normally. | F9, §5.3 |
| Q-M1 fixtures | Frozen text SQL dumps by script, plus one hand-written fixture. | §16.6 |
| Q-M2 scenarios | Mohammed's list added, with ★ items for 3a. | §16.4 |
| Q-M3 budget | 30 s ceiling including trigger cost; 3 × 60 default fuzz, long runs by environment variable. | §16, §16.4 |

### 20.3 Remaining open questions (for Stage 1)

* Q-1a. Cascade or refuse, per entity (site, user, unit, session): decided and recorded in Stage 1a
  (§8.4).
* Q-1b. The `Resources` natural key: confirm from `ReferenceDataManager` in 1b (F7).
* Q-1c. Which managers read before they write and move to `Db.BeginWrite`: listed in 1c.

---

## 21. Review findings and where they are answered

**Baboogash (OLY-20):** 1 ordered insert trigger → §5.1 · 2 rejected deletes never re-sent → §6.2, §8.4
(response payload + re-stamp) · 3 pull cascade over unpushed descendants → §6.3, §8.4 · 4
`CurrentTestStatus` not derived → F9, §4.2, §5.3 · 5 `DeleteUnit` not atomic, batch splitting → F5, §6.2,
§8.4, §17 1a · 6 marker rules → §5.1 M1, M2 · 7 `BUSY_SNAPSHOT` → F15, §11.1 · 8 schema order and start-up
fixes → F14, §4.4 · 9 old apps erase child columns → §6.6 · 10 *Use the existing record* → §8.5, §17 3c ·
11 fact corrections → F2, F3, F5, F7, F9 · 12 `NOT NULL` local-only columns → §4.2 · 13 Uid on children →
§4.1 · 14 clock → §8.1 · 15 scope reset → §6.5 · 16 access gaps → §10.2 · 17 harness cost → §16.4 · 18 path
order → §7 · other: payload-hash dedupe → §6.2; `Db.Open(string)` → §11.1; estimates → §17.

**Mohammed (OLY-21):** 1 `lost` follow-up → §6.2 · 2 marker versus restore → §8.4 · 3 adoption versus
duplicate → §4.5 (adoption removed), §8.5 · 4 convergence oracle → §16.4 · 5 `GlobalConfig` in the engine →
§11.1 (rule a) · 6 Prod-only and the test database → §16.4, §11.2 · 7 group A cases and lock predicate →
§4.2, §8.2 · 8 restore with a deleted parent → §8.4 · 9 last-write-wins details → §8.1 · 10 `LocalVersion`
→ §4.3, §6.2 · 11 trigger time and no-op updates → §5.1 · 12 catalogue-driven trigger test → §16.2 · 13
classify every column → §4.2, §16.2 · 14 `CurrentTestStatus`, `Make`/`Model` → F9, §4.2 · 15 notifier →
§11.3 · 16 `TestIssues` Uid over the translated form → §4.5 · 17 "local ID" → Words, §19 · 18 suite cost →
§16.6 · 19 server test details → §10.1, §16.3. Missing scenarios and evidence per stage → §16.4, §16.7.

**Confirmation passes on draft 2 (OLY-25 Baboogash, OLY-26 Mohammed), answered in draft 3.** Both found
no new data-loss issue; neither asks for another round once these are in.

* Baboogash 1 Uid fill → one outbox row, `Uid` never in the update column list → §16.2 · 2 a restore
  always gets a new `Seq` → §6.2, §16.3 · 3 `Blocked` descendant keeps the root; a descendant's delete
  marker does not → §6.3, §16.4 · 4 `ParentUid` from `OLD.<FkColumn>` (cascade deletes the parent first),
  NULL `ParentUid` is a bug, both delete orders tested → §4.3, §5.1, §16.2 · 6 `SaveAnnotations` keeps
  `CreatedAt` / `CreatedBy`, unchanged slice re-save test → §16.2, §17 1c · 7 ancestor in another group:
  chain only; restore against natural keys → `rejected {duplicate}` → §8.4, §16.3 · extra: delete group
  limit 2,000 markers, larger deletes refused up front → §6.2.
* Mohammed 1 `lost` / `rejected` while `LocalVersion` moved → keep pending on the winner's `Seq` → §6.2,
  §16.4 ★ · 3a group C seeds: fixed seed payloads **and** `rejected {seed conflict}` (first copy wins),
  because databases seeded before Stage 1b keep real dates; a no-`BaseSeq` insert over an existing Uid is
  judged as `BaseSeq = 0` → §4.5, §6.2, §8.3 · 3b `Admin` seeded only into an empty, unjoined `Users`
  → §4.5, §16.2 · 4 oracle part 3 includes the writer's `SyncConflicts` → §16.4 · 6 no-op aggregate
  saves dropped by `SyncRowState.AcceptedHash` → §4.3, §5.1, §6.2, §16.2.

**Docs PR review (OLY-44, Mohammed), on the Stage 0b answers.** 1 import overwrites or restores →
insert-only push, `skipped {already present | parent deleted}` → §6.2, §14.3, §16.7 3d, §18 · 2 import
not idempotent without Uids → deterministic import Uids → §14.3, §16.7 3d · 3 artifact records' default
before D-2 → local-only row filter → §4.2, §12, §13, §17 1b, §20 D-2/D-7 · 4 signed member in the delete
group rule → `rejected {signed delete}` → §6.2, §8.4 · 5 `Missing` versus not yet opened → `NotDownloaded`
→ §4.3, §9, §16.7 4 · 6 header list, glossary "import" rows → header, §19.

**Where draft 2 differs from a reviewer's suggestion:**

1. **Uid scope (Baboogash 13).** Baboogash accepted either choice. Draft 2 removes `Uid` from aggregate
   children: about 45 fewer triggers, a shorter migration, and no test needs child Uids (the oracle sorts
   children by a catalogue key).
2. **Annotations (Q-B6).** Baboogash suggested a deterministic Uid per (series Uid, slice index). A slice
   holds several annotation rows and has no row of its own, so it can't be an aggregate root. Draft 2
   makes each annotation row a group B record with the Uid it already has, and Stage 1c makes the viewer
   keep that Uid (F17). Two people annotating the same slice offline then keep both sets of annotations
   instead of losing one.
