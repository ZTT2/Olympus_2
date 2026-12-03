# Olympus_2 — shared context for AI agents

Every AI agent that works in this repository reads this file at the start of a task:
Claude Code, Codex, Gemini, GitHub Copilot, Cursor and others.

- **Rules** (how to build, test, commit, name things): [AGENTS.md](AGENTS.md).
  [CLAUDE.md](CLAUDE.md) and GEMINI.md point to it. The rules win over this file.
- **This file:** what the project is, how agents avoid working on the same files at the
  same time, and short handoff notes between agents.

## 1. Project in one page

Olympus is a desktop application for a medical physics practice. It tracks client sites
and their imaging equipment (units), and supports the physicist's work on that
equipment: performance testing against protocols, NCRP 147 shielding design, reference
data and documents, a read-only client report viewer, and a dashboard.

| | |
|---|---|
| Stack | .NET 10, C#, Avalonia 12 + ShadUI, CommunityToolkit.Mvvm, SQLite (hand-written SQL), QuestPDF, xUnit v3 + Avalonia.Headless |
| Solution | `Olympus_2.sln`: app `Olympus_2.csproj`, `Olympus.SyncService`, `Olympus.Sync.Contracts`, tests in `Tests/Olympus_2.Tests` |
| Version | `<Version>` in `Olympus_2.csproj` (rules: AGENTS.md §0b) |
| CI | None: the local final check (AGENTS.md §0a) is the gate. `ci.yml` is manual-only |
| Code layout | `Models/` domain + SQLite managers · `Data/` schema and config · `Services/` cross-cutting · `ViewModels/` + `Views/` one per page or dialog · `Controls/` custom controls |
| Status | The practice suites (`PracticeSuites/`) are built in and are the practice default release "Practice defaults" (D140); the old sample protocols stay as version 1. Accreditation layouts (roadmap item 11) wait on the ACR/MQSA forms. |

**Read more, by section only** (the files are large; `grep -n "^##"` first):

| File | What it holds | Start with |
|---|---|---|
| [CODEBASE.md](CODEBASE.md) | Classes, data, pages, tests, pitfalls | §0 Quick reference, §14 Conventions |
| [glossary.md](glossary.md) | One name per concept (code, database, on-screen label) | The feature-area section + "Overloaded words" |
| [architecture.md](architecture.md) | Layers, access, audit, decision record, known debt | §13 "Where new code goes" |
| [docs/backlog.md](docs/backlog.md) | The user's list of bugs and wanted changes | Its "How to use this file" block |
| [docs/desktop-app-checks.md](docs/desktop-app-checks.md) | Running the app, test accounts, demo data | Only when you must run the app |

## 2. Claim your work before you start

Several agents can work at the same time, each in its own worktree or clone. A claim
tells the other agents which files you are changing.

### 2.1 Where claims live

All agents run on the user's PC (Claude Code, Codex, Cowork, Gemini, Cursor …). Claims go
in `.agent-claims.md` in the **root of the main checkout** — one file for all worktrees
on this PC. Git ignores it.

Find the main checkout from any worktree:

```powershell
Split-Path (git rev-parse --path-format=absolute --git-common-dir)
```

On this PC that is `C:\Users\ztth2\Documents\Projects\Developer\Olympus_2`. Writing
`.agent-claims.md` there is the one allowed exception to "never work in the main
checkout" (AGENTS.md §0a). Create the file with the header below if it does not exist.

### 2.2 Claim format

```markdown
| Agent | Branch | Task | Files / area | Started (UTC) |
|---|---|---|---|---|
| Claude Code (session name) | claude/foo-1a2b3c | BUG-012: grid scroll resets | ViewModels/EquipmentManager*, Views/EquipmentManager* | 2026-11-10 14:05 |
```

### 2.3 Steps

1. **Start:** read `.agent-claims.md`. If a claim covers files you must change, stop and
   tell the user. Else add one line for your task.
2. **Scope grows:** update the "Files / area" cell of your line.
3. **End** (committed, or task stopped): remove your line. Add a handoff note (§3) if the
   next agent needs to know something.
4. **Stale claims:** a line older than 24 hours whose branch has no new commits in that
   time may be removed. Say so to the user when you remove one.

## 3. Handoff notes

Short notes that the next agent needs and that git history, the docs or the code do not
already show: work left half done, a trap you found, a decision the user made in chat.

- Add notes in the same commit as the change they describe. One line each, newest at
  the top, format `YYYY-MM-DD · agent · branch — note`.
- Keep the 15 newest; delete older lines (git history keeps them).
- Architecture decisions go in the architecture.md decision record, not here. Bugs and
  wanted changes go in docs/backlog.md.
- On a merge conflict in this section, keep both sides' lines.

<!-- Handoff notes: newest first -->
- 2026-12-03 · Claude (Cowork, sync lead) · claude/sync-3a — Sync Stage 3a done (2.20.2, D161–D166, catalogue v13). Traps: a new seeder must do nothing while `SyncStore.IsJoinPending` and a new seed marker goes in the AppSettings synced keys (CODEBASE §14.3); paths travel as tails under the folder each installation builds (`SyncPaths`), so a new path column needs a folder rule whose leading segments are plain or `{Column}`; `SyncTranslator` takes the asset root; the harness runs the file hasher before each sync; `SyncHarness.AddAsync(join: true | suites: true)`, `AddClientAsync`, `RestartService` and `Interceptor.Faults` exist for scenarios. Open: the delete-group decision (architecture §12). Next stage: 3b.
- 2026-12-03 · Claude (Cowork, sync lead) · claude/sync-3a — Sync Stage 3a up to its checkpoint (2.19.5, D154): the engine (`Services/Sync/`) and the two-installation harness (`Tests/Olympus.Sync.Tests/Harness`); sites and units converge. Traps: the engine must never read `GlobalConfig` (the harness points it at an empty folder to catch that); the harness clock follows real time because the outbox is stamped by SQLite's clock (a frozen clock makes every change "later than the server", which clamps it); file paths, deletes by group, the year transform and `AppSettings.DefaultReleaseID` are not translated yet (left out of payloads). Next: Stage 3a after the checkpoint (multi-user-sync-plan.md §8).
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 5 (2.20.0, D153): pop-out panel windows (Run, Treat, Assess, Plan, ABCDE rail, Resus bay, score) for a touchscreen per station; remembered per installation in `display-settings.json` (`SimMedPanels`). Traps: the windows share the page's view model, so a panel's view must not assume it is inside `SimMedView`; a test that pops out panels restores `UiScaleService.Settings.SimMedPanels`; Sim Med decisions are D150–D153 (master took D149). Next: phase 6 (ESP32 serial, bedside remote, voice, Sim Rad phantoms).
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 6 (2.20.0, D155–D158): the Sim Rad contract (`SimImagingRequest`, async provider, patient stays on the table until it answers); rigs on two Meadow F7v2 boards over Wi-Fi TCP 5150 (`Firmware/SimMedRig.Meadow`, outside the solution; board watchdog stops everything after 3 s of silence); the bedside remote (LAN page on 5160, 6-digit pairing, private addresses only); voice orders (offline Whisper, push-to-talk, fills the order bar, never runs an order; model downloaded on request, SHA-1 checked). Traps: rig and remote tests use loopback sockets; voice tests use fake recorder and recogniser, so the real mic and Whisper were not run here; the remote refuses chunked bodies, so tests post with a Content-Length; the sim-rad-phantom branch also claims D150, so whichever merges second renumbers. Next: real-hardware check of the boards and the mic, then Sim Rad implements `ISimImagingProvider`.
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 4 (2.20.0, D152, catalogue v12): storage of scenarios, saved drugs and comorbidities and sim runs (`SimMedStore`, synced, owner rules in `SimMedAccess`; client accounts open Sim Med and push their own rows), run recording and Plan › Runs, the Prepare scenario editor and library, Review of a saved run with PDF debrief and CSV, scenario files. Traps: view models may not use SQLite types or add `catch (Exception` (DebtRatchetTests): the store has `…IfAny` reads for a page without a database; saved drug and comorbidity keys start `custom-` and scenarios refer to them by key; `SimDrugs.Custom`/`Comorbidities.Custom` are static (tests reset them with `UseCustom([])`); a scenario starting begins a new run. Next: phase 5, pop-out panel windows.
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phases 2–3 (2.20.0): the monitor steps the engine and draws every rhythm (lead V1 optional); the console drives the engine through five workspaces (Prepare, Run, Treat, Assess, Plan), the phase bar, ABCDE rail and score strip (all collapse), the Resus bay sheet and the order bar (`SimOrderParser`). Traps: rows holding inputs are refreshed in place (a rebuilt row steals focus mid-typing); new console text goes through the glossary names; headless screenshots of the console: set `OLYMPUS_UI_SHOTS` to a folder outside the repo and run `SimMedWorkspaceTests.Screenshots_of_the_console`. Next: phase 4, scenarios and runs in database tables (ask the schema questions first).
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 1 (2.20.0, D150–D151): the Sim Med engine `PatientPhysiology` and its catalogues in `Models/SimMed/`, not yet wired into the console or monitor (phase 2). Plan and all decisions: project doc `claude/sim-med-plan.md`; chosen layout: `docs/design/sim-med/console-final-shortlist.html` option 5. Traps: glossary names avoid overloaded words (complication not condition, scenario phase not stage, assessed not check); `Step` must return the instructor's vitals unchanged when nothing is given (the monitor's tests rely on it); storage of scenarios and runs is to be database tables (user's choice), not done yet.
- 2026-12-02 · Claude (Cowork) · claude/test-speed — The final check's test step is now `tools/Run-Tests.ps1` on a Release build (AGENTS.md §0a; ~2 min instead of ~16). Trap: the app tests now share one headless Avalonia `App` per process (`AvaloniaTestIsolation(PerAssembly)`), so a test that builds anything holding an Avalonia object (a view model with a `TreeDataGrid` selection) must be `[AvaloniaFact]`/`[AvaloniaTheory]`, not `[Fact]`; and a test that changes the theme, style or density puts it back. Use `HeadlessSettle.Window` instead of fixed sleeps to wait for a page (CODEBASE.md §13.2).
- 2026-12-01 · Claude (Cowork, sync lead) · claude/sync-1d — Sync Stage 1d (2.19.0, D148): the database is encrypted (SQLite3 Multiple Ciphers, SQLCipher 4 format). Traps: build every connection string with `Db.ConnectionStringFor` (a hand-made builder reads the file as "not a database"); tests that open a file by path use `TestEnvironment.ConnectionStringFor`; the backup API refuses plain → encrypted (`DatabaseEncryption.EncryptCopy`); the first run of this build on a real data folder encrypts it once and keeps the plain original in `Backups/Before encryption/` for 7 days. The sync client (3a) sends `databaseEncrypted` from `DatabaseEncryption.IsEncrypted`. Next stage: 3a.
- 2026-12-01 · Claude (Cowork, sync lead) · claude/sync-2 — Sync Stage 2-finish (2.18.4, D147, catalogue v11): push and pull are real. Traps: a new catalogue column kind or table that a client account should see needs a `ClientRows` filter (else clients never get it; `ScopeAndAccountTests` lists the client tables); a status change of a locked row (retire, archive, reopen) must touch only its `LifecycleColumns` or the service refuses it; the service refuses local-only and local-key columns in a push (patient fields). `/auth/login` needs `databaseEncrypted: true` unless `Sync:RequireEncryptedInstallations` is off. Next stage: 1d.
- 2026-12-01 · Claude (Cowork, sync lead) · claude/sync-1c — Sync Stage 1c (2.18.3, D146): change-tracking triggers are always on. Traps: write transactions must use `Db.BeginWrite` (`WriteTransactionGuardTests` fails otherwise); a start-up data fix that each installation computes runs in `SyncStore.Untracked`; a raw-SQL test that inserts rows now also fills `SyncOutbox`; sync tests go in `Tests/Olympus.Sync.Tests`. Next stage: 2-finish.
- 2026-12-01 · Claude (Cowork, sync lead) · claude/sync-p — Sync Stage P (2.18.2, not merged): D143–D145, catalogue v10; `ShieldingDesigns.Version` is new (stays 1). Traps: other open branches may also have used D143+, so renumber on merge if they clash; a new `&` (JSON paths) catalogue column needs its `jsonPaths` entry or `SyncSchema` throws at load. Next stage: 1c (`multi-user-sync-plan.md` §7).
- 2026-11-30 · Claude (Cowork) · claude/shot-table — X-ray shot table (D142; not merged, version not bumped): `technique.shots` replaces the four station tables (`PracticeSuites/xray/shots.mjs` holds the shared formulas). Traps: formulas over 2000 characters are F101 (`build-suites.mjs` checks); the fit is written out because `linfit` can't take picked rows; an existing database needs the third `PracticeDefaults` step (`PracticeShotTableCompleted`), so a later edit of a `PracticeSuites` file needs another marker or an import.
- 2026-11-30 · Claude (Cowork) · claude/make-templates — Make templates (2.17.0, D141, merged 2026-11-30): table `ReleaseItemTemplates`, the template is chosen by the unit's brand when the session is created (stamped), so report code never resolves one. A 2.16.0 database gets "Practice defaults 2" once (marker `PracticeMakeTemplatesCompleted`; published releases are never edited). Trap: a new release field must be added to `ReleaseManager.InsertItem`/`GetItems`, `ReleaseBundle` (reader key list too) and `PracticeDefaults.Key`.
- 2026-11-30 · Claude (Cowork) · claude/demo-data — Demonstration Data is now five facilities and 206 units with drawn photos, tested on the practice suites from the golden readings (merged 2026-11-30 in 2.17.0). Traps: the test run adds only the original 17 units (`DemoDataService.FullFleet` off; `DemoDataFleetTests` turn it and the practice defaults on); a change to a practice suite or golden fixture may need `python3 DemoData/build-readings.py` (and a spec's case list in `DemoDataService.Fleet.cs`); photos are redrawn by `DemoData/make-photos.py`. Unit photos load in the background, so a layout test comparing two renders must warm the photo cache first (UiStyleServiceTests).
- 2026-11-30 · Claude (Cowork) · claude/practice-defaults — The practice suites are built in (2.16.0, D140, merged 2026-11-30). Trap: `PracticeDefaults.Run` runs once per database (marker `PracticeDefaultsCompleted`), so a later edit of a `PracticeSuites` file reaches only new databases; existing ones need an import (or a new marker and step). The step is off in the test run (`PracticeDefaults.Enabled`); `PracticeDefaultsTests` import the real 20 MB of files, a few seconds each.
- 2026-11-26 · Claude (Cowork) · claude/phantom-analysis — ADD-015 Phases 1–3 built (not merged; the user merges): `Olympus.PhantomQa` + the DICOM Viewer's QA tab for the ACR CT phantom (D122; plan: project doc `claude/dicom-viewer-phantom-analysis-plan.md`). Next is Phase 4, the ACR MRI large phantom. Real data: `Olympus2_DataResources/IA PALMER MRI SOLA 2026` (1.5 T: sagittal localizer, ACR T1 TE 20, ACR T2 TE 80 single echo, site T1/T2; 11 slices, slice 1 at the lowest z) and the VIDA folders (3 T). Trap: these are enhanced multi-frame files; the app's reader ignores per-frame functional groups, so read per-frame geometry in `PhantomQaSeries` (and in the QA tab's ROI drawing), not in the viewer core. Limits only from `LargePhantomGuidance 2005.pdf` (pages 7, 10, 12, 14, 16, 18, 20); its extracted text cuts some numbers, so read those pages as images. The docs/architecture file reference for the new files is not written yet (rule D120).
- 2026-11-26 · Claude (Cowork) · claude/phantom-analysis-mri — ADD-015 Phase 4 built: the ACR MRI large phantom in the QA tab (D123), criteria `acr-mri-2005` (below 3 T / 3 T), enhanced multi-frame geometry (`EnhancedGeometry`). Opt-in real-scan check: `AcrMriRealDataTests` with OLYMPUS_ACR_MR_DIR. Known on the IA PALMER data: slice thickness reads about 6 mm at 1.5 T (fails 4.3–5.7; check by hand), and the 3 T localizer length reads 145 mm because the far end is dim. Still open: the D120 file reference for the new files.
- 2026-11-24 · Claude (Cowork) · claude/ui-styles — Style, Density and the Reading Room colours (version 2.10.0, architecture D121) are built on this branch and not merged; the user merges. Plans: project docs `claude/ui-styles-plan.md` and `claude/ui-styles-implementation-plan.md`. Traps: (1) a style in `Controls.axaml` beats every ShadUI variant class and template setter, so the material setters for `Button.Outline` / `Button.Primary` leave out the later variants (Ghost, Icon, …) and the text-box ones leave out `#PART_TextBox`; (2) `Border.Panel` clips its own outside shadow, so Soft and Bold unclip it in `Styles/StyleSheets/`; (3) a recipe that fails contrast in some colour family is pulled back by `Legibility.Guard`, not tuned by hand. Not seen in the running app: every style was checked in headless screenshots (pages and the shell), not on screen; hover and pressed states are ShadUI's own.
- 2026-11-20 · Claude (Cowork) · master — Whole-repository code review (notes only, no code changed): `docs/code-review-2026-11-20/README.md`. Two P1 bugs to fix first: custom preshielding credited as lead (`ShieldingConstants.cs:524-531`, A14-21) and Back up database deleting the live database when it is the chosen file (`BackupService.BackupTo`, A14-01). File and function reference added in `docs/architecture/` (architecture §14, D120): update a file's subsection when you add, remove or rename a file or a public member.
- 2026-11-20 · Claude (Cowork) · master — Per-component tests (2.9.0, architecture D119). {test.x.result} of a for-each test is refused (S427); report chart blocks pool its instances (mean). The ComputeSetupTests and ReferenceModelSeederTests failures seen before this change are pre-existing.
- 2026-11-17 · Claude (Cowork) · claude/simulation-2.6.1 — CHG-010 (version 2.6.1) built on this branch, not merged; the user merges. Decisions: architecture D113–D114. Trap: carrying integer block indices across face crossings in transport.wgsl sent every photon out of the grid on D3D12 (cause not found); the shipped fix is a boundary tolerance in `cell`. Statistical parity (`TransportGpuTests.Gpu_scatter_map_matches_the_CPU_statistically`) is what catches a broken transport shader; the guard-event count alone does not. Left for the user: Mac (Metal) parity and the published osx-arm64 `.app` GPU study.
