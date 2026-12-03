# Multi-user Olympus — plan (rev. 2, re-evaluated against the codebase)

**27 Nov 2026.** Replaces the 7 Nov plan. **Planning only; nothing has been built by this plan.**

The plan of record for the sync mechanics is the repo's **OLY-19 design**, `docs/superpowers/plans/2026-11-08-multi-user-sync-design.md` (draft 3, accepted 8 Nov 2026). It was written the day after this plan's first version, without knowing about it, and it is more thorough. This document now does four things: it records what is built, it records the user's 27 Nov decisions where the two plans disagreed, it adds what OLY-19 lacks (SQLCipher, hosting, the later portal, fixes for drift since 8 Nov), and it gives one kick-off message per stage.

Repo state checked: `master` at `49ca7c3`, version 2.12.3, 56 tables. Re-checked 1 Dec 2026 at `e6c6bdd` (2.18.1, 57 tables, catalogue v9) before Stage P; see §1.1.

## 1. What is built (27 Nov 2026)

| OLY-19 stage | State | Evidence |
|---|---|---|
| 0 / 0b Design and decisions | Done; D-2 answered here (§2) | OLY-19 §20 |
| 1a Orphans, audit, atomic deletes, refuse deleting signed records | Done | architecture.md D42; WP-03d |
| 1b `Olympus.Sync.Contracts`, `Uid` on record tables, `SyncSchema` catalogue, deterministic seed Uids, artifact row filter | Done; catalogue v6, covers all 56 tables | D41; `Data/SyncStore.cs`, `SyncSchema.cs` |
| 1c Change tracking | **Not started** | no `SyncOutbox`, `SyncTriggers` or `Db.BeginWrite` in the code |
| 2 Sync service | **Built** (1 Dec 2026, D147): row store, push and pull, conflict resolver, delete groups and restores, client scopes and row filters, accounts from Users records; 171 service tests, 102 sync tests | D43; `Olympus.SyncService/` |
| 3a–3d, 4, 5, 6 | Not started | — |

Since 8 Nov the only sync work has been keeping the catalogue in step with new tables.

### 1.1 Re-check, 1 Dec 2026 (`master` `e6c6bdd`, 2.18.1)

- Catalogue **v9, 57 tables** (40 roots and stand-alone, 17 children): every app table is catalogued; v7–v9 added `QcChecks.WorkingDays`, `TestSessions.FormulaRules` and the new table `ReleaseItemTemplates`. Stage P takes it to v10.
- 1c still not started (no `SyncOutbox`, `SyncDeleteMarkers`, `BeginWrite`); push and pull still 501.
- P6 counts now: **151** `BeginTransaction` sites, **3** raw `last_insert_rowid` uses (WP-62 moved the rest into the `Db` helpers).
- **P1** was half done by code-review WP-13 (`70206b3`): the Prod branch is gone, one database file. What was left was which file syncs: decided in D144 (§4.1).
- **P8** is met: code-review Phase 2 (WP-20 to WP-27) is merged or closed; 1c can start.
- **P9** is done: WP-12 merged as `765ca77`; 2-finish no longer carries it.

Stage order unchanged.

## 2. Decisions (user, 27 Nov 2026)

| # | Question | Decision | Effect on OLY-19 |
|---|---|---|---|
| U1 | Client access | **Desktop sync now, web portal later.** The pilot uses OLY-19's client installations (scoped pulls, Client Report Viewer). A read-only web portal follows as Stage 7. | OLY-19 non-goal "web front end" becomes "not before the pilot". |
| U2 | Conflict granularity | **Whole-record last-write-wins** as OLY-19 §8.1: the loser is kept in `RowHistory`, listed in the conflicts list. Field-level merge for `Sites`/`Units` reconsidered after the pilot. | Unchanged. Supersedes the 7 Nov field-level choice. |
| U3 | Patient data | **Keep D-1 = A**: dose-report patient names, MRNs, birth dates, notes and exact exam dates stay on the installation that made the report. | Unchanged. Supersedes the 7 Nov assumption of PHI on the server. |
| U4 | Hosting (OLY-19 D-2) | **Cloud VM with a HIPAA BAA** (Azure or AWS, US region; OLY-19 §13 option 2): one Linux VM, Docker Compose with Caddy (TLS) and the sync service, Litestream to encrypted object storage plus the nightly `VACUUM INTO`, provider disk encryption. About $25–40/month. | D-2 answered. Artifact image series *may* sync once the BAA is signed (a catalogue version change removes the row filter); until then they stay local-only. |
| U5 | Laptop encryption (7 Nov, unchanged) | **SQLCipher in v1**, before any second installation holds data. | New Stage 1d (§4). |

## 3. Where OLY-19 replaces the 7 Nov plan

Adopted from OLY-19, because they are better:

- **Uids only on record tables** (26), with ID translation at sync time, instead of a Uid column beside every foreign key. This is already built.
- **Triggers and marker tables** for changes and deletes (`SyncOutbox`, `SyncDeleteMarkers`, `SyncRowState`). Local deletes stay hard deletes and no query changes. The 7 Nov plan's `Deleted = 0` rule would have touched about 219 `Db.Open` call sites.
- **Aggregates** for the child tables that are deleted and re-inserted on every save (`TestResults`, verification children, `DoseReportUnits`, …). The 7 Nov plan would have churned them row by row.
- **A generic row store** on the server (table, Uid, JSON payload, sequence), so old and new app versions sync together and the server needs no migrations. The 7 Nov plan's "same schema on the server" would have forced everyone to upgrade at once.

Kept from the 7 Nov plan: SQLCipher (U5), the hosting stack (U4) and the portal (U1, later).

## 4. Additions and corrections to OLY-19

### 4.1 Drift found in the code since 8 Nov (fix in Stage P, §5)

| # | Finding | Fix |
|---|---|---|
| P1 | Every installation opens `Olympus2_Test.db`: `GlobalConfig.appState` is never set to `"Prod"` outside tests (architecture.md §12, review A01-01). OLY-19 says only the Prod database syncs. | **Done.** WP-13 removed the Prod branch; Stage P decided the one database syncs and a design copy is a separate data folder (D144, OLY-19 §11.2). No file renamed. |
| P2 | `ShieldingDesigns` is catalogue group B (editable), but D127 locks Approved designs. | **Done** (D145, catalogue v10): group A, `Status = 'Approved'`, `ShieldingDesigns.Version` (stays 1). Resolver tests move to 2-finish (there is no resolver yet). |
| P3 | Verification floor-plan snapshot files (D127, `Verifications/<id>/floorplan-<n>/`) and the new site/unit photo names (`…_{8 hex}.png`, WP-04) are not in the catalogue's path rules (architecture.md §12). | **Done** (D145): column kind `JsonPaths` (`Col&rule`, `SyncJsonPath`) for `FloorplanData` and `FloorplanSnapshot`; photo rules `[_{hex8}]`. |
| P4 | `LocalOnlyRows` (simulation studies and reconstructions, D90) is declared but nothing reads it, and their `AuditLog` rows carry study names. | **Done in 1c** (D146): the triggers skip local-only rows and their audit entries (`LocalOnlyTrackingTests`). |
| P5 | The shared input pages draft rule (OLY-19 §8.7, highest revision wins) has no acceptance test yet (architecture.md §12). | Write the test in 3a. |
| P6 | Stage 1c is bigger than estimated: 57 tables to trigger, 151 `BeginTransaction` call sites (1 Dec) to sort into read-before-write or not, 47 `last_insert_rowid` uses (OLY-19 F16 said 29; 3 raw uses on 1 Dec after WP-62; still safe, re-verify). | Re-estimate 1c at its start; Explore agent inventory first. |
| P7 | **Done in 1c**: `Tests/Olympus.Sync.Tests`. The app test project now takes about 13 minutes (7,356 tests), not 40 s. | Two-installation harness, convergence fuzz and SQLCipher stress tests live in `Olympus.SyncService.Tests` or a new `Olympus.Sync.Tests`; the app project gets only its own unit tests. Sync work iterates with `--filter` and finishes on the full suite. |
| P8 | Code-review Phase 2 (speed) is running on `master`, and 1c touches every manager transaction. | **Met** (1 Dec): Phase 2 is merged or closed. |
| P9 | Code-review WP-12 (sync service sign-in back-off; backup job survives a file error) is not started. | **Done**: WP-12 merged as `765ca77`. |

### 4.2 Stage 1d — SQLCipher (new)

- Replace the plain SQLite bundle with `SQLitePCLRaw.bundle_e_sqlcipher`. Key every connection in `Db.Open()` and `Db.Open(string)` (1c's overload), and remove the remaining direct `SqliteConnection` opens (e.g. `AdminViewModel`, architecture.md §12). Pin `cipher_compatibility`.
- **One device secret store** (`IDeviceSecrets`, in Contracts or `Data/`) for both the database key and OLY-19's refresh token (Q-B4): DPAPI on Windows; Keychain on macOS; libsecret with a 0600-file fallback on Linux. This brings OLY-19's Stage 5 keychain work forward.
- **Device key**: random 256-bit, made at first run, not derived from any password (several accounts share one database). **Recovery key** shown once, with "Save to file". A lost key costs only unsynced changes: re-join and pull.
- **Upgrade in place**: `sqlcipher_export` into a new file, `cipher_integrity_check`, swap, keep the plaintext original as a dated backup for 7 days, then delete it.
- **Backups** (`BackupService`, the asset backup and the restore dialog): encrypted with the device key; restoring a backup from another computer asks for that computer's recovery key.
- **Tests**: `TestDatabase` uses a fixed test key. Measure the suite time before and after; if it grows more than 10 %, run the app suite unencrypted and keep one encrypted test class per path (open, wrong key, upgrade, backup, restore).
- **Server**: `rows.db` holds no patient identifiers under U3; artifact series (patient data per D-7) arrive only after the BAA. Provider disk encryption plus encrypted object storage covers it; no SQLCipher on the server.
- Must be committed before any installation other than the user's own holds a copy of the data. The service refuses `connect` from an installation whose database is not encrypted.
- **As built (1 Dec 2026, D148):** SQLite3 Multiple Ciphers (`SQLite3MC.PCLRaw.bundle`) writing the SQLCipher 4 format, not `bundle_e_sqlcipher` (deprecated with SQLitePCLRaw 3.0). The upgrade copies the file and runs `PRAGMA rekey` on the copy (`sqlcipher_export` does not exist; the backup API refuses plain to encrypted); `cipher_integrity_check` is replaced by the integrity check plus row counts per table. The plain original is kept in `Backups/Before encryption/`. The user's answers of 1 Dec: asset files stay plain (architecture §12 row), an administrator may show the recovery key again after their password, the plain backups already in `Backups/` are encrypted once.

### 4.3 Stage 7 — Web portal (after the pilot, U1)

- **Read copy on the server**: a headless installation inside the service host runs the same sync applier into an ordinary Olympus-schema SQLite database (one database, every site), pulling from the row store like a client installation. The portal reads that copy, never the row store's JSON.
- **Prerequisite — a Core split**: Models, Data and the non-Avalonia Services move out of the Avalonia app project into `Olympus.Core`, so the applier, the Client Report Viewer's queries and the PDF renderers run headless on Linux. Start with a spike: Core compiles without Avalonia, and the floor-plan and report PDFs render headless.
- **Portal**: Blazor Server inside `Olympus.SyncService` at `/portal`. Read-only parity with the Client Report Viewer (sites, units, completed sessions, performance, reference comparisons, dose results without patient fields, signed verifications, Approved designs, site contacts), plus change-my-password. The queries move into a shared `ClientReportQueries` so the desktop viewer and the portal can't drift. Visibility comes from the same catalogue scope rules as client pulls; there's an audit entry per report viewed or downloaded; sign-in is rate-limited.
- Once the portal is at parity, client installations can be retired or kept. Decide after the pilot.

## 5. Stages (revised order)

| Stage | Work | Source | Size (one engineer) | Status |
|---|---|---|---|---|
| P | Prep: P1–P4 from §4.1; record U1–U5 in OLY-19 §20 and as architecture.md decision rows | this plan | 2–3 d | **Built** on `claude/sync-p` (2.18.2; D143–D145); P4 stays in 1c |
| 1c | Change tracking (OLY-19 §5, §11.1) incl. P4 | OLY-19 | 8–10 d (was 6–8) | **Built** on `claude/sync-1c` (2.18.3; D146) |
| 2-finish | Row store, push/pull, lock / delete-group / access rules, conflicts, `RowHistory`, ≥ 100 pulling clients, the resolver tests for `ShieldingDesigns` (P2) | OLY-19 §6, §8, §10 | ~2 weeks | **Built** on `claude/sync-2` (2.18.4; D147); runs before 1d (user, 1 Dec) |
| 1d | SQLCipher + device secret store (§4.2) | this plan | 4–6 d | **Built** on `claude/sync-1d` (2.19.0; D148); SQLite3 Multiple Ciphers in the SQLCipher 4 format |
| 3a | Sync engine + two-installation harness; **checkpoint: sites and units converge**, then aggregates, files, deletes; P5 test | OLY-19 §6–§8, §16.4 | 4–5 weeks (3–4 after the checkpoint) | **Built** on `claude/sync-3a` (2.20.2; D154, D164–D169); one decision open (delete groups by required link, architecture §12) |
| 3b | Sync UI: Admin › Multi-user sync, status indicator, conflicts list, editor banners, user guide | OLY-19 §15 | 1.5–2 weeks | **Built** on `claude/sync-3b` (2.22.0; D189–D192); delete groups by required link (1A), online sign-in (2A), join replaces the database (3A); physicists connect from Settings; each account's changes wait for its own run (D192) |
| 4 | File sync (download-when-opened, D-5) | OLY-19 §9 | 1–1.5 weeks | **Built** on `claude/sync-4` (2.23.0; D199–D202, catalogue 14); upload before push, staged and hash-checked download, series on first open, resumable downloads, 10 MB in-row cap, 90-day blob clean-up |
| 5 | Security and compliance: abuse tests, BAA in place, deploy files (Docker Compose, Caddy, Litestream, `.env.example`), runbook, human HIPAA review | OLY-19 + U4 | 1–1.5 weeks | |
| 6 | Pilot: test server, two laptops and one client installation, one week, rollout guide | OLY-19 | 1–2 weeks | |
| 7 | Core split spike, Core split, server read copy, portal (§4.3) | this plan | 3–4 weeks | |
| 3c / 3d | *Use the existing record*; import from another database | OLY-19 | 2–3 weeks | after pilot |

About 14–16 engineer-weeks to the pilot and 17–20 including the portal. 3a is the schedule risk: re-estimate at its checkpoint.

## 6. Risks added to OLY-19 §18

| Risk | Mitigation |
|---|---|
| A lost device key strands unsynced work | Recovery key shown once and saved to a file; loss limited to the last sync. |
| SQLCipher native binaries misbehave on macOS or Ubuntu | 1d proves open, key and round-trip on Windows and lists what still needs checking on the other two; `CROSS_PLATFORM.md`. |
| 1c and code-review Phase 2 edit the same transactions | P8: sequence them. |
| Test gate grows past usefulness | P7: sync tests in their own project; filters while iterating. |
| The Core split stalls the portal | Spike first; the portal is after the pilot, so it never blocks sync. |
| Prod/Test selector change loses or duplicates the user's database | P1 migrates with a pre-change backup and a test against a copy of the real file. |

## 7. Kick-off messages

One chat per stage. Use an **Opus-class lead** with both folders connected (`D:\Olympus\Olympus_2` and `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2`). Paste the **common preamble**, then the stage brief.

### Common preamble

> You are the lead software architect for the Olympus_2 repo. Read `CLAUDE.md`, `AGENTS.md`, `CODEBASE.md`, `architecture.md`, `glossary.md` and `CONTEXT.md`, then the sync design `docs/superpowers/plans/2026-11-08-multi-user-sync-design.md` (OLY-19, the plan of record) and `multi-user-sync-plan.md` at the repo root (rev. 2: decisions U1–U5, additions, stage order and status). Where they differ, rev. 2's decisions win; say where you find a conflict. If you need to check the running app, ask me for the dev sign-in.
>
> Before coding, post a short plan in chat (files, tests, risks, what goes to sub-agents) and wait for my go-ahead. Give a status update at least every 5 minutes while working.
>
> Token discipline: you own the design, integration, builds and commits. Use a read-only **Explore** agent for repo-wide inventories (report tables, not file dumps). Use a **cheap model** for mechanical edits with a tight brief: goal, exact files, an exemplar you wrote first, what not to touch, and a three-line report. Use an **Opus-class** sub-agent only for an isolated hard problem or an independent review. Run independent briefs in parallel. Sub-agents never build or commit.
>
> Build and test only on the command line through Desktop Commander from the repo root: `dotnet build Olympus_2.sln -nologo -v q`, then `dotnet test Olympus_2.sln --no-build -nologo`. Use `--filter` while iterating and finish with the full suite and a `--no-incremental` build. Gate: 0 warnings, every test passing. Close Olympus before building. Work on a branch `claude/sync-<stage>` and commit after each green build (CRLF); I merge. Stage only your own files; another session may be committing to master.
>
> Use OLY-19's glossary terms; update `glossary.md`, `architecture.md` (decision row, §12 debt rows) and `SyncSchema.Version` in the same commits as the code. Finish by updating rev. 2's stage status table and Progress section in `multi-user-sync-plan.md`, then report: what changed, test counts before and after, commit hashes, anything in the plans that turned out wrong, and the exact prompt to continue in a fresh session.

### Stage P — Prep

> **Stage P of rev. 2.** (1) P1: replace `GlobalConfig.appState`'s unreachable Prod branch with one explicit database selector (propose the rule first). Migrate the existing database with a backup and test it against a copy of my real file. (2) P2: `ShieldingDesigns` → group A, lock predicate on Approved, version column, catalogue version bump, resolver and coverage tests. (3) P3: catalogue path rules for verification floor-plan snapshots and the new photo names. (4) Record U1–U5 in OLY-19 §20.1 and §13, and add architecture.md decision rows. Clear the §12 rows you fix. (5) Commit `multi-user-sync-plan.md` (repo root) on this branch. Explore agent: every reader of `appState`, `currentDBPath` and `dbLocation_*`. Do the rest yourself; it's small and coupled.

### Stage 1c — Change tracking

> **Stage 1c of OLY-19** (§5, §11.1, §16.7 1c) plus rev. 2 P4 and P6. Code-review Phase 2 merged before 1 Dec (P8 met); check Stage P (`claude/sync-p`) is merged first. Deliver: the trigger generator from `SyncSchema` (one ordered insert trigger per table; `LocalOnlyRows` honoured for rows and their audit entries); `SyncOutbox`, `SyncDeleteMarkers`, `SyncRowState`, `SyncApplying`, `SyncAttachments` plus the background hasher; `Db.Open(string)` and `Db.BeginWrite`; read-before-write managers moved to `BeginWrite`; `UpdateUnitStatus` internal; annotation Uids kept by the viewer (F17); `ParentUid` from `OLD` keys; the CODEBASE §14.3 note. Explore agent first: classify all ~145 `BeginTransaction` sites (reads before writing: yes/no) and re-verify the `last_insert_rowid` uses against F16. Then use cheap-model briefs per manager group from your exemplar. You write the generator, the `Db` changes and the catalogue-driven trigger tests. Put heavy tests outside the app test project (P7).

### Stage 1d — SQLCipher

> **Stage 1d of rev. 2** (§4.2). SQLCipher bundle; key in both `Db.Open` overloads and remove direct `SqliteConnection` opens; `IDeviceSecrets` (DPAPI, Keychain, libsecret + 0600 fallback) for the device key and the sync refresh token; first-run key, recovery-key screen with Save to file (check CODEBASE §14.3 pitfalls and the UI style rules); in-place upgrade with `cipher_integrity_check` and a 7-day plaintext backup; encrypted backups and asset backup; restore with a recovery key; a fixed `TestDatabase` key; suite time measured before and after (the >10 % rule in §4.2); `CROSS_PLATFORM.md`. Cheap model: the macOS and Linux `IDeviceSecrets` from your Windows one. Prove the round-trip on Windows; list what still needs checking on macOS and Ubuntu. The sync service (D147) already refuses `/auth/login` without `databaseEncrypted: true`: the sync client sends it once the database is encrypted.

### Stage 2-finish — Sync service

> **Finish Stage 2 of OLY-19** (§6, §8, §10, §16.3, §16.7 2) on top of the existing service (accounts, tokens, devices, blobs and hello are built). Deliver: `Rows`, `RowHistory`, `Conflicts`, `Batches`, `ServerState` behind `IRowStore`; `/sync/push` (serialised writer, batch idempotency, lock, delete-group and signed-delete rules, insert-only groups, per-level pushable columns from the catalogue) and `/sync/pull` (site scope, client filters copied from `ClientReportViewerViewModel` and `ImageSeriesManager` with a test comparing them, random pull offset); the pure conflict resolver in Contracts with table tests; the access-level × table test matrix; ≥ 100 concurrent pullers against one pusher; refusal of an unencrypted installation at connect (1d); the §8.2 resolver cases for `ShieldingDesigns` (P2, D145). WP-12 is already merged. An Opus-class sub-agent independently reviews the resolver against OLY-19 §8 before you write its tests.

### Stage 3a — Sync engine

> **Stage 3a of OLY-19** (§6, §7, §8.4, §11, §14.1–14.2, §16.4). The engine on the thread pool with an immutable `SyncContext` (never `GlobalConfig`); push, pull, applier, ID / embedded-ID / path translation, inbox, unresolved links, delete handling, scope reset, founding upload, joining, scheduler, cancellation, `UseDataFolder` and the two-installation harness against the real service in-process; the convergence fuzz; rev. 2 P5's input-pages acceptance test. **Stop at the checkpoint** when two installations converge on sites and units, report and re-estimate, then continue with aggregates, files and deletes. You write the engine and the translator. Cheap model for scenario tests from your first two. Opus-class sub-agent for an independent review of delete handling (§8.4) before merge.

### Stage 3b — Sync UI

> **Stage 3b of OLY-19** (§15). Admin › Multi-user sync (connect, status, devices, founding upload, join), the header status indicator, the conflicts list (*Keep*, *Use this version*, *Rename*), editor banners for the four editors, user guide pages. Follow the current design system and the style rules (ui-styles); check CODEBASE §14.3. Add every new page to `PageOpeningTests`. Cheap model for the user guide and the banner variants once you've built one.

### Stage 4 — File sync

> **Stage 4 of OLY-19** (§9). Upload and download by SHA-256, staging, download-when-opened for image series (D-5) with the *Not downloaded yet* state, the calendar attachment size cap, and resumable transfers. Artifact series stay local-only until I confirm the BAA is signed.

### Stage 5 — Security and deployment

> **Stage 5 of OLY-19 plus rev. 2 U4.** Abuse tests (token replay, revoked device, client pushing, scope escape, oversized blobs); deploy files (`deploy/docker-compose.yml` with Caddy and the service, Litestream config, `.env.example`, health check); `deploy/README.md` runbook (VM, DNS, TLS, secrets, restore drill, upgrade, revoke a device, lost recovery key); a checklist for the human HIPAA review. Don't create cloud resources; I will. Cheap model drafts the compose and Litestream files from your spec.

### Stage 6 — Pilot

> **Stage 6 of OLY-19.** Prepare the pilot: a test-server setup on the VM I provide, a founding upload from a Design copy without dose reports, two physicist laptops and one client installation, a one-week checklist and a rollout guide. Run what you can from here; list what I must do by hand.

### Stage 7 — Web portal

> **Stage 7 of rev. 2** (§4.3). Spike first: `Olympus.Core` (Models, Data, non-Avalonia Services) compiles without Avalonia, and the floor-plan and report PDFs render headless on Linux. Report back before the full split. Then do the Core split, the server read copy (the applier into an Olympus-schema database, refreshed by pulling), `ClientReportQueries` shared by the desktop viewer and the portal, and the Blazor Server portal at `/portal` with read-only parity, rate-limited sign-in and an audit entry per report view. Explore agent: every query the Client Report Viewer runs. Cheap model: Razor pages after your first. An Opus-class sub-agent may own the chart renderer to your spec. Test that a client never sees another site's data, on every page.

## 8. Progress

- 2026-11-07: first version (superseded).
- 2026-11-27: re-evaluated against `master` `49ca7c3`. OLY-19 adopted as the plan of record; decisions U1–U5; Stage P, 1d and 7 added; kick-off messages rewritten. Nothing built by this plan.
- 2026-12-01: copied to the repo root (`multi-user-sync-plan.md`, not committed) so another Claude account can read it; kick-off preamble points there. Master at 2.18.1; no sync stage started.
- 2026-12-01: §1 re-checked (§1.1). Stage P built on `claude/sync-p` (version 2.18.2): D143 (U1–U5 recorded, also in OLY-19 §20.1 and §13), D144 (the one database syncs; OLY-19 §11.2 rewritten), D145 (`ShieldingDesigns` group A with a `Version` column; `JsonPaths` columns for the floorplan JSON; photo rules with `[_{hex8}]`; catalogue v10). Plan corrections: P1 was mostly done by WP-13; the P2 resolver tests wait for 2-finish; P8 and P9 are met. Next: 1c after the merge.
- 2026-12-01: Stage 1c built on `claude/sync-1c` (version 2.18.3, D146): `SyncTriggers` from the catalogue (P4 included), the 1c tables, `Db.BeginWrite` on all 147 write transactions (4 read-only ones kept, pinned by a test) with the deciding reads inside, `Db.Open(string)`, `SyncAttachmentHasher` (JSON paths too), F17, `UpdateUnitStatus` internal, `Tests/Olympus.Sync.Tests` (P7). Plan corrections: about 45 managers read before their transaction (inventory), so 1c also moved the deciding reads inside (option B: locks, uniqueness, last administrator, next numbers; audit-only reads stay); the `AcceptedHash` no-op-push evidence moves to 3a with the packer; `TestDatabase.Create` copies a template database, so the triggers add nothing per test. Next: 2-finish.
- 2026-12-01: Stage 2-finish built on `claude/sync-2` (version 2.18.4, D147, catalogue v11). Decisions (the user): 2-finish before 1d, `/auth/login` refuses an installation that does not say its database is encrypted; accounts follow synced `Users` records with an administrator's temporary password; only signed sessions and verifications refuse a delete; an Approved design may be amended like a session. Built: `Rows`/`RowHistory`/`Conflicts`/`Batches`/`RowFiles` behind `IRowStore`, `/sync/push` (one writer, savepoint per change, batch replay, delete groups, restores with the ancestor chain, insert-only, natural keys, no local-only columns accepted), `/sync/pull` (client scope, row filters, deletes for rows leaving them), the pure `ConflictResolver` and `RowPredicate` in Contracts, `hello` with assigned sites, scope reset and pull offset; the three 1c "Later" reads moved inside the write transaction. Plan corrections: the independent review found that retiring a published suite or template version or release, archiving an Approved design and taking it back to Draft would never sync (fixed with `LifecycleColumns`, and Archived counts as locked); the pull endpoint is `/sync/pull`, not OLY-19's `/sync/changes`; client accounts see complete test sessions whether signed or not, as the viewer does; the Reference Comparisons tab reads other sites' results (architecture §12 row, for 3a or 7). Next: 1d.
- 2026-12-01: Stage 1d built on `claude/sync-1d` (version 2.19.0, D148). Decisions (the user): SQLite3 Multiple Ciphers instead of the deprecated `bundle_e_sqlcipher`; asset files stay plain (§12 row); an administrator may show the recovery key again after their password; the plain backups in `Backups/` are encrypted once. Built: the device key and recovery key, `IDeviceSecrets` (DPAPI; Keychain and libsecret with the 0600 fallback written but not yet run on a Mac or Ubuntu, `CROSS_PLATFORM.md`), `Db.ConnectionStringFor` (a `file:` URI with the SQLCipher 4 parameters and the raw key), `DatabaseEncryption.Prepare` before the first database open (new, one-time upgrade with a 7-day before-encryption copy, locked), the Unlock Database page, the recovery key dialog (first administrator, and Administration › Backups › Show Recovery Key…), encrypted backups and export copy, restores of plain, own and other computers' backups (Recovery Key Needed). Tested on a copy of the user's backup of 1 Dec 20:02 (63 tables, 11,636 rows, 12 MB: encrypted in 0.3 s, every row count equal). App suite 18 m 38 s → 19 m 12 s (+3 %), so it stays encrypted. Plan corrections: `sqlcipher_export` and `cipher_integrity_check` don't exist in this library (copy + `PRAGMA rekey`, then the integrity check plus row counts); the `AdminViewModel` direct open was already gone; the suite is 9,149 tests and about 19 minutes (P7 said 7,356 and 13). The independent security review asked for a fail-closed start-up, a `.bak` of the state file and a swept restore temp file (done); its other findings are in the stage report. `UiStyleServiceTests.No_style_moves_a_control_on_any_page` does not hang on 1 Dec (3 m 20 s alone, silent). Next: 3a.
- 2026-12-03: Stage 3a checkpoint on `claude/sync-3a` (version 2.19.5, D154): `SyncEngine`, `SyncContext`, `SyncClient` (sends `databaseEncrypted` from the context, which the app fills from `DatabaseEncryption.IsEncrypted`), `SyncPacker`, `SyncApplier`, `SyncTranslator`; `SyncStore` schema 3 (`SyncInbox`, `SyncUnresolvedLinks`, `SyncConflicts`); `GlobalConfig.UseDataFolder`; the harness with the real service in-process. 11 checkpoint tests: sites and units converge, offline edits, last write wins both ways with the loser kept, pull while pending, an edit during a losing push, a child before its parent across pages (inbox), the echo check, the `GlobalConfig` isolation test, demonstration data refused, a plain installation refused at sign-in, and the applier contention test. Architecture §12 "applier starves manager saves" closed with option A (a 30 ms pause between apply transactions; measured 2–5 saves without it, 54–277 with it while 1,200 changes were applied). Plan corrections: `UseDataFolder` was about a day, not 2–3 (only `TestProtocolService.Folder` keeps a copied path); `AuditLog.EntityID` and `TestIssues.TestID` (embedded links) were needed before the checkpoint, since every site and unit carries audit entries; the harness clock must follow real time (the service clamps change times later than its clock, §8.1). Not yet: records with children beyond the generic replace, file and JSON paths, the year transform, keyed settings rows, deletes by group (§8.4), scope reset, founding upload and joining, scheduler and cancellation, P5, fault injection, the convergence fuzz, a client account on the service. Re-estimate: 3a 3–4 weeks in all (was 4–5), the rest about 2.5–3. Next: 3a after the checkpoint.
- 2026-12-03: Stage 3a built on `claude/sync-3a` (version 2.20.2, D164–D169, catalogue v13). Built after the checkpoint: records with child rows and group A signatures (D164); the year transform `SyncTransform`, shared with the service's column check; file and JSON paths as tails under each installation's own folder with the file's hash, unsafe tails refused, keyed settings rows (D165); deletes by group with restores from the answer and pulled deletes that keep a chain with an unsent change; client installations and scope reset; the founding upload and joining from empty, with seeding held until the first full pull and the seed markers synced (D166); `SyncScheduler` and `AppSync` (idle until 3b; D167); rev. 2 P5, shared input pages merged on the client (D168); a newer catalogue pulls from 0, an older app is held back per aggregate, fault injection and a service restart, and the convergence fuzz: 3 seeds × 60 in the suite, 20 seeds × 1,000 passed in 13 minutes (D169). Tests: `Olympus.Sync.Tests` 115 → 159 (+1 long-run test, skipped unless `OLYMPUS_SYNC_FUZZ` is set); the full run 10,339 passed in 152 s. Plan corrections: the service refused every `Users` record a real installation pushed, because the app stores `AccessLevel` as 0/1/2 and the service took only names (fixed in the service, D164); a joining database's seeders would push copies over the service's records, so seeding waits for the first full pull and the seed markers now sync (D166); scope reset, the catalogue-upgrade pull and the delete answers were not handled by the checkpoint engine at all; files: bytes still move in Stage 4, so a pulled or restored file is registered `Missing` with its hash. The independent delete review (Opus-class) found 9 issues; 8 are fixed with regression tests (D166). The ninth needs a decision from the user: a delete group follows only the parent link, so a shielding design's verifications go as separate groups (architecture §12; options: refuse a delete while live rows point at it through a required link, or make every required link a group edge). Still open from earlier: the Reference Comparisons tab on a client installation (§12, left for Stage 7). Re-estimate: 3a done; 3b next (1.5–2 weeks).
- 2026-12-03: Stage 3b built on `claude/sync-3b` (version 2.22.0, D189–D192). The user's choices: 1A (a delete is refused while a live record outside its group points at it, `rejected, still linked`), 2A (online sign-in, then a local hash), 3A (joining replaces the database in place with a "before joining" backup), conflicts belong to the run's account (`SyncConflicts.Account`), physicists connect from Settings. Built: Admin › Multi-user Sync (connect, set up server, founding upload, join, status, Sync Now, devices and revoke, disconnect) and the same cards in a physicist's Settings; the sidebar's sync status indicator (*Synced 10:42* / *Syncing…* / *Offline* / *Sync problem*, conflict count, flyout); the Sync Conflicts card (every kind; *Keep*, *Use This Version*, *Rename* for duplicate sites and units); the "Changed on another computer by …. Reload" banner in the site, unit, test and shielding design editors; the user guide page. Plan corrections: only administrators open Administration, so without Settings a physicist's computer could never sync; most records name no author a conflict could be filed under, so the run's account is recorded; OLY-19 §8.5 says editing a duplicate sends it again, but the outbox trigger kept the hold, now cleared for `duplicate` only. Later (outside 3b): an in-app change for a *password change required* account; §10.3 "narrower scope refused on account switch" not enforced; *Rename* for duplicates other than sites and units goes through each record's own editor. Security review of the 3b changes: a physicist could save the installation's server address (every account's token and online sign-in would go there), fixed (only an administrator sets it); its HIGH finding, the outbox not being per account (A's changes were pushed and judged as B's during B's run), is fixed by D192: each change is stamped with the signed-in account and waits for that account's run, so Settings › Multi-user Sync now opens to trainees and clients too; of the lower ones, an administrator's Disconnect now forgets every account's token here and *Use This Version* writes an audit entry and is refused on a signed record; the service identity not being pinned at join (needs a service-side id) and the "still linked" answer revealing that a referrer exists stay Later. Final check (after D192): Release `-warnaserror` clean, 10,525 tests passed, 0 failed (27 skipped). Next: Stage 4 (file sync).
- 2026-12-03: Stage 4 built on `claude/sync-4` (version 2.23.0, D199–D202, catalogue 14). The user's choices: go ahead with the plan as posted, downloads resume (uploads start again), client accounts' image series download when opened. Built: every run hashes, checks and uploads files before pushing, and a record waits in the outbox until its files are on the service (`SyncAttachments.UploadedSha256`); after the pull, files come down through `Assets/.sync-staging` with a SHA-256 check (a wrong hash leaves them *Missing*); image series are *Not downloaded yet* until opened in the DICOM viewer, which downloads them with progress (*Not available offline* without a connection); a pulled delete removes a local file only when nothing else here names it; downloads resume with HTTP ranges; calendar attachments over 10 MB wait as *too large*; the service removes a stored file after 90 days with no live record naming it (`BlobCleanupJob`, `Sync:UnreferencedFileDays`). Plan correction: a child row's own Uid was never sent, so image series (and their files) failed to apply on every receiver since 3a ("NOT NULL constraint failed: ImageSeriesFiles.Uid"); catalogue 14 sends it. Decision numbers D193–D198 were taken on master by Sim Rad while this branch was open, so Stage 4 uses D199–D202 (merged into master on 3 Dec). Next: Stage 5 (security and compliance).
