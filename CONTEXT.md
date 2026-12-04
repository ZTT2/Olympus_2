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

- 2026-12-04 · Claude (Cowork, sync lead) · master — Sync Stage 5 and the restore marker are merged (2.23.8, D211–D213). Next sync work is pre-pilot hardening (idle lock, access-log retention, service identity pin), decided by the user and specified in `docs/sync-6-prep-handoff.md`; build it on `claude/sync-6-prep`.
- Add notes in the same commit as the change they describe. One line each, newest at
  the top, format `YYYY-MM-DD · agent · branch — note`.
- Keep the 15 newest; delete older lines (git history keeps them).
- Architecture decisions go in the architecture.md decision record, not here. Bugs and
  wanted changes go in docs/backlog.md.
- On a merge conflict in this section, keep both sides' lines.

<!-- Handoff notes: newest first -->
- 2026-12-04 · Claude (Cowork, Sim Rad phase wiring) · claude/sim-rad-phase-wiring — Every body CT order is imaged in its study phase (2.23.14, D219): the one table is `SimRadContrastPhases.Table` (add a row with each new CT study); `ct-abdomen-nc` is new and images the real body with its contrast taken out. Traps: every body order now loads (and downloads) the organ labels; without them only a portal-venous order uses the body (unpainted) and a non-contrast one stays on the mesh. Paint first, then phase (`SimRadCt.PhasedBody`): the blush is rebuilt per phase from `PaintedBody.Blush`, so a new painted iodine source must list its voxels the same way or it will be scaled as the organ it sits in. Portal-venous findings text is unchanged word for word; the images moved by up to +10 HU in enhanced organs (iodine as iodine, D217). Montage and numbers: `D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\phase-wiring`.
- 2026-12-04 · Claude (Cowork, Sim Rad voxel scatter) · claude/sim-rad-voxel-scatter - Voxel phantoms can run scatter + correction and give organ doses (2.23.13, D218); Sim Rad's body still runs scatter off (decision and numbers in D218). **To switch the body on** (one change in `SimRadCt`): `VoxelBodyRecipe` with `Scatter = ScatterModel.MonteCarlo` (and Realistic-like `ScatterOptions`), and the body request `with { VoxelLabels = labels, VoxelIodine = phase.Iodine }` - without the labels enhanced organs above 100 HU are transported as a little bone, so load them for every body order, not only for injuries; do it only with the GPU twin (CPU: 253 s vs 73 s off) and a disk kernel cache (`ComputeOptions.ScatterKernels = new DirectoryScatterKernelCache(...)`, else ~90 s of tables once per process). Traps: the Kernel model with the kernel correction removes itself (no image change at all), so it is not a cheap stand-in; a cheaper MC (12 views × 10⁵) draws blotchy rings. Organ dose: `VoxelOrganDose.Run(body, labels, placement, beam, CtdiDose.TotalCollimationMm(unit), mAs, z0, z1, ctdiw)` with `CtdiDose.Measure(...).CtdiwMGyPerMas` (~1 s each); harness `VoxelBodyScatterHarnessTests` (explicit, `OLYMPUS_SCATTER_PARTS=spr,full,lite,dose`).
- 2026-12-04 · Claude (Cowork, Sim Rad contrast phases) · claude/sim-rad-contrast-phases — Iodine is a voxel material and the body has contrast phases (2.23.12, D217), not wired into `SimRadCt` yet. **Wiring** (body orders, after painting injuries into the source): `var p = ContrastPhases.At(paintedBody, labels, phase, SimRadCt.VoxelBodyAnchorWaterMm)` then `VoxelBodyAcquisition(p.Volume, id) with { VoxelIodine = p.Iodine }` — `ContrastPhase.PortalVenous` for today's contrast orders (sim − real now +2 to +3 HU on enhanced organs instead of −7.5 / +5.5; this changes their pixels and cache keys, so re-run `SimRadBodyMontageTests` and the body end-to-end timing), `NonContrast` unlocks the non-contrast body orders that keep the mesh (D208), `Arterial` for a CTA. Decompose ~1 s, the last 2 phase phantoms cached (each ~0.7 GB: HU + iodine). **For scatter / organ dose** (per-voxel materials): a voxel's iodine is `p.Iodine.At(i, j, k)` mg/mL (or `Sample(volume, p)`); its tissue is `p.Volume.Hu − p.Iodine.SourceHuPerMgPerMl · c` through the anchors; iodine's attenuation per mm per mg/mL is `VoxelIodine.MuPerMmPerMgPerMl(keV)` (mass fractions `VoxelIodine.MassFractions`, Z 53). Traps: the phase volume's CT numbers are on the reference beam (iodine restated by `IodineReading`), so read them with the map, never alone; a source at another kV or habitus may need its own `IodineReading` (measure with `ContrastPhaseMontageTests.Iodine_reading_in_the_simulated_body`).
- 2026-12-04 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-plasma-pe - MR has no unsourced parameters left (D216): T1 SE phase A>>P (the user's call), SWI R>>L (from its FOV), oedema fluid T1 = plasma (Hales 2016). Trap: the 3 T SWI's 150 mm phase FOV is narrower than BrainWeb's head (181 mm across, scalp included), so a 3 T SWI on BrainWeb folds the scalp over; the app's 1.5 T protocol has no SWI. Merge in your own worktree (detached at origin/master), not the shared checkout: a merge there was swallowed by another agent's commit (see the coordination log).
- 2026-12-04 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-iph-ct-painter - MR's intraparenchymal clot is now CT's (D214): `MrLesions.WithParenchymal` runs `CtLesions.PaintParenchymal` on the stand-in CT for both brain kinds, so any change to CT's parenchymal painter changes MR too (`MrParenchymalTests` checks volume and centre parity). `WithOedema` is gone: the oedema lies where CT's painter's oedema weight says. Open MR items need outside input: a cited plasma-like fluid T1 for the oedema's FLAIR (CSF stands in, so FLAIR is understated), the T1 SE/SWI phase-encode direction.
- 2026-12-04 · Claude (Cowork, Sim Rad liver wiring) · claude/sim-rad-liver-wiring - Sim Med's liver injuries are painted into the body CT (2.23.10, D215) on `ratic-12358-body@2` (liver +48 HU, user's choice). Traps: copy `ratic-12358-body-2.ovox` and both `ratic-12358-body-1.labels15.*` files into `<data folder>/RealAnatomy/phantoms` by hand until they are on `ZTT2/olympus-data` (without the labels an injured order says "still being downloaded" and shows no injury); `BodyLesions` caches its liver fields and peritoneal cavity per (body, labels) object, so a test that edits a body's `Hu` array in place must make a new `CtVoxelVolume`; a busy machine pushes a trauma CT with an injury to 140-170 s (inside the 5-minute CT wait).
- 2026-12-04 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-contusion - MR draws every bleed kind CT paints (D210: contusions via `CtLesions.PaintParenchymal` on the stand-in CT, with its oedema weights). A new `BleedKind` needs an MR painter too: `SimRadMrTests` checks `MrLesions.Draws` for every kind. MR's intraparenchymal clot is still its own smooth ellipsoid (D199), not CT's lobulated one; switching it to `PaintParenchymal` like contusions would make it exact.
- 2026-12-04 · Claude (Cowork, Sim Rad liver) · claude/sim-rad-liver-laceration — Liver laceration + haemoperitoneum painting (2.23.6, D209), not wired yet. For the coordinator: load `BodyLabels.Load(<phantoms>/ratic-12358-body-1.labels15.nii.gz)` (reads the sibling `.classes.json`) and call `BodyLesions.Paint(body, labels, BodyLesions.LiverInjury(injury.Grade, injury.BloodLostMl, injury.ActivelyBleeding, seed))` per contract-v4 liver injury before the CT scan (several injuries: concatenate the lists; the first laceration is the free blood's source). The labels file must ship with the phantom (download it with the .ovox). Traps: the RATIC body's liver is fatty (52 HU), so injuries are lower-contrast than in the RATIC references; no mass effect (perihepatic blood replaces up to 5 mm of abutting diaphragm/wall); paint takes 4–15 s on the full body.
- 2026-12-03 · Claude (Cowork, Sim Rad voxel body) · claude/sim-rad-voxel-body — Contrast abdomen-and-pelvis and trauma CTs image RATIC 12358's real body (2.23.5, D208). Traps: `ratic-12358-body-1.ovox` (111 MB) is not on `ZTT2/olympus-data` yet (TODO in `SimRadVoxelPhantoms.Body`); copy it into `<data folder>/RealAnatomy/phantoms` by hand until it is, else body orders use the mesh. A trauma CT on the real body writes two series in sub-folders (`1-HeadNeckChest` mesh, `2-Body`), so count files recursively. Paint body injuries into the volume passed to `SimRadCt.VoxelBodyAcquisition` (it keeps `VoxelAnchorHardeningWaterMm` = 175 mm; without it the body's CT numbers come out ~8 % closer to water). Explicit checks: `SimRadBodyMontageTests` (real vs sim, output `D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\body-sim`), `SimRadCtEndToEndTests.Ct_body_orders_on_the_real_body…` (trauma 88 s of the 90 s budget under load).
- 2026-12-03 · Claude (Cowork, Sim Med liver injury) · claude/sim-med-liver-injury — Imaging contract v4 (2.23.4, D207): `SimImagingRequest.Injuries` (null on v1-v3) lists `SimImagingInjury` (Kind `InternalInjuryKind.LiverLaceration`, Organ `SimOrgan.Liver`, Side null, Grade 1-5 = AAST I-V, SecondsSinceOnset, BloodLostMl = the haemoperitoneum, ActivelyBleeding = flow ≥ 2 mL/min). For the coordinator wiring it into CT: size the laceration from `Grade`, the free blood from `BloodLostMl`, a contrast blush only when `ActivelyBleeding`; the liver's bleed also appears in `Bleeds` as `BleedSite.Liver` (control `Laparotomy`/`Embolisation` when stopped), so don't paint it twice. Nothing in `Services/SimRad` changed. Spleen/kidney: add a kind, organ, bleed site and an `InternalInjuries.All` row.
- 2026-12-04 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-csf-bleeds - MR shows subarachnoid and intraventricular blood (D206): CT's placement via `CtLesions.CsfBleedPaint` on the stand-in CT, as bloody CSF (CSF + blood in fast exchange). **Change CT's CSF-bleed placement in `CsfBleedPaint`, not `PaintCsf`**, or MR stops matching. A thin SAH (< half blood) is FLAIR-bright against CSF but not against cortex, as Noguchi 2000 found in vitro; don't "fix" that. Contusion is the one CT kind MR does not draw.
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-oedema - MR shows the oedema round a bleed into the brain (D205): CT's rim (`OedemaRimMm`, `OedemaAge`) with brain + plasma-derived water values (Butcher 2004's ADC, checked against Blystad 2017). The fluid is CSF from the library (stand-in), so FLAIR is understated (+3 % on BrainWeb at 12 h); a cited plasma or protein-rich fluid T1 would fix it.
- 2026-12-03 · Claude (Cowork, Sim Rad DX/MR) · claude/sim-rad-mr-mass-effect - MR pushes the brain aside as CT does (D204) by running CT's own push on a stand-in CT of the MR head. **If you change CT's mass effect, keep it in `CtLesions.DisplacementMaps` / `CtLesions.ParenchymalPush`** (not in `Displace` / `PushFromParenchymal`, which only resample HU), or MR stops matching. Trap: the stand-in needs marrow as bone (BrainWeb's diploë) or CT's table finder fails.
- 2026-12-03 · Claude (Cowork, sync 5) · claude/sync-5 — Sync Stage 5 done (2.23.1, D211–D212). Traps: a new push-sized payload must stay under `PushRequest.MaxBatchBytes` (20 MB) and the service's `Sync:MaxPushBytes` (32 MB); a new way to refuse a change for permission reasons should use `ChangeReason.Forbidden` so `AccessLog.Refused` counts it; `deploy/**` is LF on every computer (`.gitattributes`) and its scripts run on Linux; Docker fills a new volume from whichever container is *created* first, so keep `volume-init` in front of anything that mounts `sync-data`; MinIO images are gone from Docker Hub, the rehearsal's bucket is `rclone serve s3` (plain HTTP needs `AWS_REQUEST_CHECKSUM_CALCULATION=when_required`). Rehearsal: `cd deploy`, compose up with `rehearsal/compose.rehearsal.yml` and `rehearsal/rehearsal.env`, then `bash rehearsal/drill.sh` (Git Bash works). Next: Stage 6 (pilot) once the VM, DNS and bucket under a BAA exist.
- 2026-12-03 · Claude (Cowork, sync 4) · claude/sync-4 — Sync Stage 4 done (2.23.0, D200–D203, catalogue 14; D193–D199 were taken by Sim Rad meanwhile, so Stage 4 was renumbered three times and older notes may say D193–D196, D197–D200 or D199–D202). Traps: a new table with files needs a catalogue file rule *and* to go through `SyncAttachments` (a record waits in the outbox until `UploadedSha256 = Sha256`); a new big-file kind that should download on open follows `SyncFiles.IsSeriesFile` (state `NotDownloaded`, which the hasher must keep); a child row's own Uid now travels, so a new child table needs a `Uid` column; resolve asset paths in engine code with `SyncFiles.Resolve`, never `GlobalConfig`. Next: Stage 5 (security and compliance).
