# Sim Rad DX and MR: plan and status

This is the working plan for Sim Rad's planar X-ray (DX) and MR engines. It replaces the project doc `claude/sim-rad-dx-mr-plan.md`,
which lived outside the repository and is gone (2026-12-06). The full reasons for each decision are in `architecture.md` (the D rows
below). The plan's own early numbers (D1–D46: engine design, sources, protocols) were not recovered; the architecture rows cover the same
decisions.

Rules for this work: every physics number is cited (or marked as a proxy or unsourced in the code); data goes only in
`D:\Olympus\Olympus2_DataResources`; `SimImagingContract.cs` and the Sim Med views are hands-off unless the user says otherwise; every
option is an option, never a default (the user, 2026-12-05).

## What is built

| Area | What it does | Architecture |
|---|---|---|
| Engines | DX: primary traced, scatter and dose by Monte Carlo (GPU), a study is three series. MR: Bloch signals per voxel, Cartesian k-space with per-line timing. | D173, D174, D181 |
| Sim Med orders | `SimRadDx`, `SimRadMr` on the Sim Rad seam; DX wait 5 min. | D183, D243 |
| Head MR | BrainWeb subject 04; stroke protocol; every brain bleed CT paints, with oedema and mass effect. | D183, D196–D216, D225 |
| DX anatomy | Mesh phantom; real CT (RATIC); the whole-body phantoms, sized to the patient (water-equivalent diameter). | D220, D226, D232, D233 |
| DX lesions | Tension pneumothorax (with mediastinal shift) and haemothorax, on the mesh and on the CT. | D223, D224, D246 |
| DX devices | ETT, chest drain, needle decompression, cricothyroidotomy, central line, defibrillation pads, ECG electrodes; each only when done. | D237, D247 |
| DX tube | Anode heel effect and focal-spot blur. | D250 |
| Tissue library | v3 fills the MR gaps of the body classes (PD from water content); v4 corrects muscle PD and 1.5 T venous T2. | D175, D253, D255 |
| Body MR | Voxel body → MR model; 1.5 T abdomen protocol (T2 FS FSE, T1 in/opposed phase, DWI); Sim Med `mri-abdomen`. | D253 |
| Body MR, more | Patient pose; liver injury; flow voids; breathing ghosts (GCS ≤ 8); chest protocol (`mri-chest`) with the spin-echo EPI decay fix; tension pneumothorax and haemothorax on chest MR. | D257, D264, D266, D267, D268, D275 |

## Open items

- Coronal chest MR: needs single-shot (half-Fourier) fast spin echo and steady-state gradient echo in the engine.
- Other injuries on body MR (spleen, kidneys): CT paints only the liver today; CT first.
- Inflow brightening on gradient echoes (flow voids are spin echo only).
- Through-plane breathing motion; breathing for single-shot DWI averages.
- IV and IO lines on films: outside every film's field today.
- DX pose (prone, decubitus) only matters once gravity (fluid levels) is modelled.
- An intersex patient's DX and body MR still use the mesh or have no images.

## Where things are

- Code: `Olympus.Simulation/Physics/Radiography`, `Olympus.Simulation/Physics/Mr`, `Olympus.Simulation/Pipeline/RadiographPipeline*.cs`,
  `Olympus.Simulation/Pipeline/MrStudyPipeline.cs`, `Services/SimRad/SimRadDx.cs`, `Services/SimRad/SimRadMr.cs`.
- Tissue values: `tools/TissueLibraryGen/research/mr.json` (cited working table), built into `Olympus.Simulation/Resources/tissues/`.
- Member reference: `docs/architecture/07-simulation-library.md`.
- How to run the explicit image tests: `docs/sim-rad/dx-mr-handoff.md`.
