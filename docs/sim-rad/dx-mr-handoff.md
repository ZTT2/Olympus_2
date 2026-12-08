# Sim Rad DX and MR: handoff

For the next agent on Sim Rad's DX or MR work. It replaces the project doc `claude/sim-rad-dx-mediastinal-shift-handoff.md`, which lived
outside the repository and is gone (2026-12-06). The plan and its status are in `docs/sim-rad/dx-mr-plan.md`. Keep both up to date as you
merge.

## State (2026-12-06)

Everything in the plan's "What is built" table is merged to master; the last merge is D275 (app 2.38.1). Nothing is half-done.

## How to work

- New work in a new worktree under `.claude/worktrees/`; claim it in `.agent-claims.md` in the main checkout; drop the claim when merged.
- Merge yourself (the user's standing rule): final check green, then detach `origin/master`, `merge --no-ff`, `push HEAD:master`.
- Take the next free D number and version from `origin/master` right before committing. Other threads (the scanner room above all) take
  numbers fast: on a rebase, renumber yours and keep both sides' rows in `architecture.md` and `CONTEXT.md`.
- `Olympus.Sync.Tests` `CheckpointTests` is timing-sensitive under full-suite load and passes alone: rerun it before calling a
  final check red. (`SimMedInternalInjuryTests.Sim_Rad_accepts_a_v4_request_and_refuses_a_newer_one` now waits for Sim Rad's
  task itself, 2.56.2.)
- Tissue library changes: edit `tools/TissueLibraryGen/research/mr.json` (cited values; a proxy says so), copy the current library to
  `tools/TissueLibraryGen/released/tissue-library@N.json`, bump `VERSION` in `assemble.py`, run it, update `TissueLibraryTests`.
- The IT'IS tissue tables (water content, relaxation times) render with JavaScript: read them in the built-in browser, not a plain fetch.

## Explicit image tests (need the phantoms on the data drive)

| Test | What it makes | Settings |
|---|---|---|
| `SimRadDxPersonEndToEndTests` | A woman's films at 55/80/120 kg, with timings | `OLYMPUS_DX_STUDIES`, `OLYMPUS_DX_OUT` |
| `SimRadDxTubesEndToEndTests` | Chest films with devices and lesions | `OLYMPUS_DX_INTERVENTIONS`, `OLYMPUS_DX_COMPLICATIONS`, `OLYMPUS_DX_TUBES=0` |
| `SimRadMrBodyEndToEndTests` | One body MR study | `OLYMPUS_MR_STUDY` (`mri-abdomen`, `mri-chest`), `OLYMPUS_MR_LIVER=3,600`, `OLYMPUS_MR_GCS=6`, `OLYMPUS_MR_COMPLICATIONS=TensionPneumothorax,Haemothorax`, `OLYMPUS_PERSON_SEX=male`, `OLYMPUS_PERSON_DIR`, `OLYMPUS_MR_OUT` |

Run one with the test exe: `Tests\Olympus_2.Tests\bin\Debug\net10.0\Olympus_2.Tests.exe -class '*SimRadMrBodyEndToEndTests' -explicit only`.
Output goes under `D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\`. A newer phantom version may sit in `_work_female` before it is
published to `RealAnatomy\phantoms`: point `OLYMPUS_PERSON_DIR` there.

## Traps

- Devices are given in the anatomy's own LPS frame; the pipeline moves them (`Prepared.AnatomyToWorld`). Never pre-shift them.
- A metal layer thinner than a pixel draws as a solid line edge-on (rays are point-sampled): pads are gel + PVC with a copper connector.
- Chest lesions change CT numbers only, never labels; apply them after `VoxelBodySize.Fit` (it can pad the grid).
- Body MR paints the liver injury on the sized body (a blood map painted before sizing would not line up).
- `MrBodyModel`'s lung rule reads CT numbers (air, airless lung, haemothorax at exactly `BodyLesions.HaematomaHu` with `chestLesions`).
- A trunk's MR field map must stay coarse (`FieldMapMm` 3): the padded Fourier grid at 1 mm does not fit in memory.
- `MrTissue.FromLibrary` throws on any missing value: a new body label class needs a `MrBodyModel.TissueOf` rule and complete values;
  `MrBodyModelTests` checks every body tissue at 1.5 and 3 T.
