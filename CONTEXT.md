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

On this PC that is `D:\Olympus\Olympus_2`. Writing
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
- 2026-12-03 · Claude (Cowork, sync 4) · claude/sync-4 — Sync Stage 4 done (2.23.0, D200–D203, catalogue 14; D193–D199 were taken by Sim Rad meanwhile, so Stage 4 was renumbered three times and older notes may say D193–D196, D197–D200 or D199–D202). Traps: a new table with files needs a catalogue file rule *and* to go through `SyncAttachments` (a record waits in the outbox until `UploadedSha256 = Sha256`); a new big-file kind that should download on open follows `SyncFiles.IsSeriesFile` (state `NotDownloaded`, which the hasher must keep); a child row's own Uid now travels, so a new child table needs a `Uid` column; resolve asset paths in engine code with `SyncFiles.Resolve`, never `GlobalConfig`. Next: Stage 5 (security and compliance).
- 2026-12-03 · Claude (Cowork, sync 3b) · claude/sync-3b — Sync Stage 3b done (2.22.0, D189–D192). Traps: `SyncConflicts.Account` is the run's account, so a new place that records a conflict must stamp `context.Account`; the outbox trigger clears only a `duplicate` hold on edit; the server address is the installation's and only an administrator sets or clears it (a physicist's Connect uses the saved one); a new editor of a synced record gets `RecordChangedBannerViewModel` (architecture §13); the worktree app can run on a throwaway folder with `OLYMPUS_DATA_DIR`, but computer use can't grant a dev build, so the sync screens are checked headless: set `OLYMPUS_UI_SHOTS` and run `SyncScreensScreenshotTests` (a real two-installation sync; the harness never sets `SyncState.Joined`, so the test does). Each outbox row and delete marker names the account signed in when it changed (`SyncSession`, set by `UserAuthentication`; D192) and a run packs only its own account's and unnamed rows, so a new sign-in path must call `SyncStore.SetSessionAccount`, and a test that edits then syncs as another account sees nothing pushed. Next: Stage 4.
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-stroke - Sim Med MR shows the patient's ischaemic stroke (`ComplicationKind.IschaemicStroke` → `MrLesions.WithLeftMcaInfarct` + `HyperacuteInfarct`: ADC 0.62 of normal on BrainWeb, DWI 1.41x, FLAIR and T2 unchanged; explicit `AnatomicalMrPhysicsTests`). The infarct is an ellipsoid, not an atlas territory; the post-lytic brain bleed is not on MR yet (its shape and place should come from the real-anatomy session's ICH model so CT and MR agree). DX without a GPU runs 300k scatter histories (`SimRadDx.CpuScatterHistories`); quiet-machine CPU times cxr 29 s, cxr-pa-lat 50 s, pelvis-xr 15 s.
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-dx-mr-seam - Sim Rad DX and MR are on the seam (2.21.11, D183): `SimRadImaging.ForApp()` lists CT, DX, MR. DX writes one sub-folder per view (`1-ChestPa`, `2-ChestLateral`), each holding presentation (`0001.dcm`), processing and dose SR; the viewer shows the first series with the most frames, so the Sim Med imaging session's viewer should prefer DX for presentation and offer both views. MR needs BrainWeb subject 04 in `<data folder>/RealAnatomy/brain` (fetched from BrainWeb on the first MR order; that order gets no images). Traps: on a CPU-only computer the PA and lateral takes ~160 s of the 3 min DX wait; the DX chest DRL check on the real-CT grid still waits on the real-anatomy session's labelled grid.
- 2026-12-03 · Claude (Cowork, Sim Rad real anatomy) · claude/sim-rad-voxel-head — Sim Rad CT heads image the voxel head (2.21.9, D178-D180, D182): `SimRadVoxelPhantoms` finds `<data folder>/RealAnatomy/phantoms/cq500-ct-98-head-6.ovox` (@6: holder stripped D179, source noise removed above the sulcal band D180-D182) or downloads it in the background (the order meanwhile uses the mesh head). Traps: the download URL is a GitHub release asset (`releases/download/phantoms/...`) that must be uploaded by hand, and a private repo answers 404 to the app, so until then copy the file into the data folder; a new phantom version means a new `SimRadPhantomFile` (file SHA-256, not the volume's content hash); `SliceProfileInBasis` is for Sim Med speed only, validation runs keep it off. Explicit checks: `SimRadCtEndToEndTests.A_ct_head_on_the_real_head…` (timing) and `SimRadHeadMontageTests` (real vs sim PNGs, `OLYMPUS_MONTAGE_DIR`).
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-dx-gpu — For the `Services/SimRad` owner: construct the DX pipeline as `new RadiographPipeline(materials, operators.PhotonTransport)` (the job's `OperatorSet`) so its scatter Monte Carlo runs on the GPU (D181, 2.5–3.5× the CPU); without it DX scatter stays on the CPU. The dose run is CPU either way.
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-dx-mr — Sim Rad DX and MR engines, merged in 2.21.5 (D173–D176; plan: project doc `claude/sim-rad-dx-mr-plan.md`, its own decisions D1–D27). For the session that owns `Services/SimRad/*` and Sim Med (D17): order `cxr` → `RadiographPipeline.Run` view `ChestApPortable`, `pelvis-xr` → `PelvisAp`, the new `cxr-pa-lat` → `ChestPa` + `ChestLateral`, each written by `DicomDxWriter` (presentation, processing, dose SR); `mri-stroke` → `MrStudyPipeline.Run` with `MrProtocols.Stroke1p5T` (+ `Swi3T`), written by `DicomMrWriter`; the user wants per-modality waits (DX 3, CT 5, MR 10 min) and the order → DICOM Viewer link. Anatomy: mesh `AnatomicalPhantom`, or `VoxelAnatomy` / `MrHeadModel` for the real-CT + BrainWeb base (D27). Traps: the tissue library is now @2 (D26), so stages keyed on @1 rebuild; `TransportGpu.MaxMaterials` is 64; BrainWeb raw files are 16-bit little-endian (crisp labels ×16, fuzzy maps 0–4095) in RAS.
- 2026-12-03 · Claude (Cowork, sync lead) · claude/sync-3b — Sync 3a merged into master (2.21.1). Its decisions were renumbered D161–D166 → D164–D169 (master already had D161–D163: Sim Rad and the trainee level); the claude/sync-3a branch and older project docs still say the old numbers. The service now reads the trainee level (3) from a pushed `Users` row (`AccessLevel.FromPayload`; before, a trainee's account row was refused). Trap: a new app access level needs its number in `FromPayload` too.
- 2026-12-03 · Claude (Cowork, Sim Rad) · claude/sim-rad-phantom — Sim Rad provider for Sim Med (2.20.5, D162): `Services/SimRad/` (`SimRadImaging` wired into `SimMedViewModel`; one `ISimRadModality` per DICOM modality code; `SimRadCt`). For the DX/MR session (its D17): add `SimRadDx`/`SimRadMr` classes implementing `ISimRadModality` and list them in `SimRadImaging.ForApp()` (one line each); Sim Med now waits per modality via `SimImagingContract.TimeoutFor` (DX 3, CT 5, MR 10 min; the provider cancels the job's token then); a finished order shows Sim Rad's findings and an Open images button (read-only `DicomViewerWindow.OpenSimulatedAsync` on the reference folder). Traps: the CT projector traces meshes by their outline per detector row (`IAxialSectionable`), valid only for rays in that plane, so a cone-beam or radiograph tracer must use `MeshSolid.Intersect`, not sections; Sim Med image folders under `SimulationCache/SimMedImages` are never swept yet.
- 2026-12-03 · Claude (Cowork, sync lead) · claude/sync-3a — Sync Stage 3a done (2.20.2, D164–D169, catalogue v13). Traps: a new seeder must do nothing while `SyncStore.IsJoinPending` and a new seed marker goes in the AppSettings synced keys (CODEBASE §14.3); paths travel as tails under the folder each installation builds (`SyncPaths`), so a new path column needs a folder rule whose leading segments are plain or `{Column}`; `SyncTranslator` takes the asset root; the harness runs the file hasher before each sync; `SyncHarness.AddAsync(join: true | suites: true)`, `AddClientAsync`, `RestartService` and `Interceptor.Faults` exist for scenarios. Open: the delete-group decision (architecture §12). Next stage: 3b.
- 2026-12-03 · Claude (Cowork, sync lead) · claude/sync-3a — Sync Stage 3a up to its checkpoint (2.19.5, D154): the engine (`Services/Sync/`) and the two-installation harness (`Tests/Olympus.Sync.Tests/Harness`); sites and units converge. Traps: the engine must never read `GlobalConfig` (the harness points it at an empty folder to catch that); the harness clock follows real time because the outbox is stamped by SQLite's clock (a frozen clock makes every change "later than the server", which clamps it); file paths, deletes by group, the year transform and `AppSettings.DefaultReleaseID` are not translated yet (left out of payloads). Next: Stage 3a after the checkpoint (multi-user-sync-plan.md §8).
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 5 (2.20.0, D153): pop-out panel windows (Run, Treat, Assess, Plan, ABCDE rail, Resus bay, score) for a touchscreen per station; remembered per installation in `display-settings.json` (`SimMedPanels`). Traps: the windows share the page's view model, so a panel's view must not assume it is inside `SimMedView`; a test that pops out panels restores `UiScaleService.Settings.SimMedPanels`; Sim Med decisions are D150–D153 (master took D149). Next: phase 6 (ESP32 serial, bedside remote, voice, Sim Rad phantoms).
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 6 (2.20.0, D155–D158): the Sim Rad contract (`SimImagingRequest`, async provider, patient stays on the table until it answers); rigs on two Meadow F7v2 boards over Wi-Fi TCP 5150 (`Firmware/SimMedRig.Meadow`, outside the solution; board watchdog stops everything after 3 s of silence); the bedside remote (LAN page on 5160, 6-digit pairing, private addresses only); voice orders (offline Whisper, push-to-talk, fills the order bar, never runs an order; model downloaded on request, SHA-1 checked). Traps: rig and remote tests use loopback sockets; voice tests use fake recorder and recogniser, so the real mic and Whisper were not run here; the remote refuses chunked bodies, so tests post with a Content-Length; the sim-rad-phantom branch also claims D150, so whichever merges second renumbers. Next: real-hardware check of the boards and the mic, then Sim Rad implements `ISimImagingProvider`.
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phase 4 (2.20.0, D152, catalogue v12): storage of scenarios, saved drugs and comorbidities and sim runs (`SimMedStore`, synced, owner rules in `SimMedAccess`; client accounts open Sim Med and push their own rows), run recording and Plan › Runs, the Prepare scenario editor and library, Review of a saved run with PDF debrief and CSV, scenario files. Traps: view models may not use SQLite types or add `catch (Exception` (DebtRatchetTests): the store has `…IfAny` reads for a page without a database; saved drug and comorbidity keys start `custom-` and scenarios refer to them by key; `SimDrugs.Custom`/`Comorbidities.Custom` are static (tests reset them with `UseCustom([])`); a scenario starting begins a new run. Next: phase 5, pop-out panel windows.
- 2026-12-02 · Claude (Cowork) · claude/sim-med-patient — Sim Med phases 2–3 (2.20.0): the monitor steps the engine and draws every rhythm (lead V1 optional); the console drives the engine through five workspaces (Prepare, Run, Treat, Assess, Plan), the phase bar, ABCDE rail and score strip (all collapse), the Resus bay sheet and the order bar (`SimOrderParser`). Traps: rows holding inputs are refreshed in place (a rebuilt row steals focus mid-typing); new console text goes through the glossary names; headless screenshots of the console: set `OLYMPUS_UI_SHOTS` to a folder outside the repo and run `SimMedWorkspaceTests.Screenshots_of_the_console`. Next: phase 4, scenarios and runs in database tables (ask the schema questions first).
